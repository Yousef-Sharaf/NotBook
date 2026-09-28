using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using NotBook.APIs.ErrorHandling;
using NotBook.APIs.Hubs;
using NotBook.APIs.Setup;
using NotBook.Application.Auth;
using NotBook.Infrastructure.Data;
using Scalar.AspNetCore;
using Serilog;

namespace NotBook.APIs
{
    public class Program
    {
        public static async Task<int> Main(string[] args)
        {
            // Container HEALTHCHECK: the runtime image has no curl, so the app probes itself.
            //   dotnet NotBook.APIs.dll --healthcheck [url]
            if (args.Length > 0 && args[0] == "--healthcheck")
                return await ProbeHealthAsync(args.ElementAtOrDefault(1) ?? "http://localhost:8080/health/live");

            await RunAsync(args);
            return 0;
        }

        private static async Task<int> ProbeHealthAsync(string url)
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                return (await http.GetAsync(url)).IsSuccessStatusCode ? 0 : 1;
            }
            catch
            {
                return 1;
            }
        }

        private static async Task RunAsync(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            var config = builder.Configuration;

            // --- Logging: structured (JSON in production, readable text in Development) ---
            builder.Services.AddSerilog((services, logger) => logger
                .ReadFrom.Configuration(config)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Application", "NotBook"));

            // --- MVC + consistent error shape ---
            builder.Services.AddControllers()
                .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

            // Every error response — thrown exception, failed [ApiController] model
            // validation, a bare 401/403/404 — becomes RFC 7807 problem details carrying a
            // stable `code` and the `traceId` that appears in the logs for that request.
            builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
            {
                var extensions = ctx.ProblemDetails.Extensions;
                extensions.TryAdd("traceId", Activity.Current?.Id ?? ctx.HttpContext.TraceIdentifier);

                if (ctx.ProblemDetails is ValidationProblemDetails)
                    extensions["code"] = "validation_failed";
                else
                    extensions.TryAdd("code", ctx.ProblemDetails.Status switch
                    {
                        401 => "unauthorized",
                        403 => "forbidden",
                        404 => "not_found",
                        405 => "method_not_allowed",
                        _ => "error"
                    });
            });
            builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

            builder.Services.AddNotBookOpenApi();

            builder.Services.AddSingleton<HubExceptionFilter>();
            builder.Services.AddSignalR(options =>
            {
                options.EnableDetailedErrors = builder.Environment.IsDevelopment();
                options.AddFilter<HubExceptionFilter>();
                options.MaximumReceiveMessageSize = 32 * 1024; // hub messages are tiny; cap abuse
            }).AddJsonProtocol(options =>
            {
                options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            });

            builder.Services.AddNotBookServices(config);
            builder.Services.AddNotBookAuthentication(config, builder.Environment);
            builder.Services.AddNotBookRateLimiting(config);

            // Only for clients on a different origin (the SPA is same-origin in both dev,
            // via the proxy, and production, served by this app). Empty by default.
            builder.Services.AddCors(options =>
            {
                options.AddPolicy("Configured", policy =>
                {
                    var origins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
                    if (origins.Length > 0)
                        policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
                });
            });

            builder.Services.AddHealthChecks()
                .AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

            // Behind a TLS-terminating reverse proxy (Fly, Caddy, nginx...), trust its
            // X-Forwarded-For/Proto so the real client IP reaches rate limiting/logs and
            // HTTPS is detected. Off by default: with no proxy in front, these headers
            // would be attacker-controlled.
            var trustForwardedHeaders = config.GetValue("ForwardedHeaders:Enabled", false);
            if (trustForwardedHeaders)
            {
                builder.Services.Configure<ForwardedHeadersOptions>(o =>
                {
                    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                    o.KnownIPNetworks.Clear();
                    o.KnownProxies.Clear();
                });
            }

            var app = builder.Build();

            await InitializeDatabaseAsync(app);

            // --- Pipeline ---
            if (trustForwardedHeaders)
                app.UseForwardedHeaders();

            app.UseExceptionHandler();
            app.UseStatusCodePages();

            if (!app.Environment.IsDevelopment())
                app.UseHsts();

            app.UseMiddleware<SecurityHeadersMiddleware>();

            // Health probes arrive over plain HTTP inside the container network; never
            // redirect them. Everything else goes to HTTPS outside Development.
            if (!app.Environment.IsDevelopment() && config.GetValue("Https:Redirect", true))
                app.UseWhen(ctx => !ctx.Request.Path.StartsWithSegments("/health"), b => b.UseHttpsRedirection());

            app.UseSerilogRequestLogging(o =>
            {
                o.GetLevel = (ctx, _, ex) =>
                    ex != null || ctx.Response.StatusCode >= 500 ? Serilog.Events.LogEventLevel.Error
                    : ctx.Request.Path.StartsWithSegments("/health") ? Serilog.Events.LogEventLevel.Verbose
                    : Serilog.Events.LogEventLevel.Information;
            });

            // The built Angular app (copied to wwwroot by the Dockerfile), same origin as the API.
            var spaFiles = new StaticFileOptions { OnPrepareResponse = SetSpaCacheHeaders };
            app.UseDefaultFiles();
            app.UseStaticFiles(spaFiles);

            app.UseCors("Configured");
            app.UseAuthentication();
            app.UseRateLimiter();
            app.UseAuthorization();

            if (app.Environment.IsDevelopment() || config.GetValue("OpenApi:Enabled", false))
            {
                app.MapOpenApi();
                app.MapScalarApiReference(o => o
                    .WithTitle("NotBook API")
                    .AddPreferredSecuritySchemes("Bearer"));
            }

            app.MapControllers();
            app.MapHub<SessionHub>("/hubs/session");
            app.MapHub<PresenceHub>("/hubs/presence");

            app.MapHealthChecks("/health/live", new HealthCheckOptions
            {
                Predicate = _ => false, // process is up and serving requests
                ResponseWriter = WriteHealthResponse
            });
            app.MapHealthChecks("/health/ready", new HealthCheckOptions
            {
                Predicate = check => check.Tags.Contains("ready"), // can actually do work (DB reachable)
                ResponseWriter = WriteHealthResponse
            });

            // Unknown /api routes get a JSON 404, never the SPA's index.html.
            app.MapFallback("/api/{**path}", () => Results.Problem(
                statusCode: StatusCodes.Status404NotFound, title: "Not found",
                extensions: new Dictionary<string, object?> { ["code"] = "not_found" }));

            // Client-side routes (/session/ABC123, /login...) all serve the SPA shell.
            // (Routing runs first, so "/" and deep links are served here, not by UseStaticFiles —
            // hence the same cache options.)
            if (app.Environment.WebRootFileProvider.GetFileInfo("index.html").Exists)
                app.MapFallbackToFile("index.html", spaFiles);

            await app.RunAsync();
        }

        private static async Task InitializeDatabaseAsync(WebApplication app)
        {
            if (!app.Configuration.GetValue("Database:MigrateOnStartup", true))
                return;

            using var scope = app.Services.CreateScope();
            var services = scope.ServiceProvider;
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("NotBook.Database");
            var db = services.GetRequiredService<AppDbContext>();

            // SQLite won't create the directory for its file (e.g. /data on a volume).
            var dataSource = new SqliteConnectionStringBuilder(db.Database.GetConnectionString()).DataSource;
            var isFilePath = !string.IsNullOrEmpty(dataSource)
                && !dataSource.StartsWith("file:", StringComparison.Ordinal)
                && dataSource != ":memory:";
            if (isFilePath && Path.GetDirectoryName(Path.GetFullPath(dataSource)) is { Length: > 0 } directory)
                Directory.CreateDirectory(directory);

            // Single instance by design (see README), so applying migrations at startup is
            // safe. EF also refuses to start if the model has drifted from the migrations.
            await db.Database.MigrateAsync();

            await DbSeeder.SeedAsync(
                db,
                services.GetRequiredService<IPasswordService>(),
                services.GetRequiredService<IOptions<SeedOptions>>().Value,
                app.Environment.IsDevelopment(),
                logger);
        }

        private static Task WriteHealthResponse(HttpContext context, HealthReport report)
        {
            context.Response.ContentType = "application/json";
            return context.Response.WriteAsync(JsonSerializer.Serialize(new
            {
                status = report.Status.ToString(),
                checks = report.Entries.Select(e => new { name = e.Key, status = e.Value.Status.ToString() })
            }));
        }

        // Angular's hashed bundles (main-AB12CD34.js) never change content: cache forever.
        // Everything else (index.html, theme-init.js, favicon) keeps its name across
        // deploys, so it must be revalidated to pick up a new release immediately.
        private static readonly Regex HashedAsset = new(@"-[A-Za-z0-9_-]{8}\.(js|css)$", RegexOptions.Compiled);

        private static void SetSpaCacheHeaders(StaticFileResponseContext ctx)
        {
            ctx.Context.Response.Headers.CacheControl = HashedAsset.IsMatch(ctx.File.Name)
                ? "public, max-age=31536000, immutable"
                : "no-cache";
        }
    }
}

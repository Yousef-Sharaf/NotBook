using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;

namespace NotBook.APIs.Setup
{
    public static class OpenApiSetup
    {
        private const string BearerScheme = "Bearer";

        public static IServiceCollection AddNotBookOpenApi(this IServiceCollection services)
        {
            services.AddOpenApi(options =>
            {
                options.AddDocumentTransformer((document, context, ct) =>
                {
                    document.Info = new OpenApiInfo
                    {
                        Title = "NotBook API",
                        Version = "v1",
                        Description =
                            "Shared Pomodoro sessions. Authenticate with POST /api/auth/login (or /guest), then send " +
                            "the returned `token` as `Authorization: Bearer <token>`. Access tokens last 15 minutes; " +
                            "POST /api/auth/refresh renews them using the HttpOnly refresh cookie. Errors are RFC 7807 " +
                            "problem details with a stable `code` and a `traceId`. Real-time features use SignalR hubs " +
                            "at /hubs/session (authenticated) and /hubs/presence (anonymous), not documented here."
                    };

                    document.Components ??= new OpenApiComponents();
                    document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                    document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.Http,
                        Scheme = "bearer",
                        BearerFormat = "JWT",
                        Description = "Access token from /api/auth/login, /register, /guest or /refresh."
                    };
                    return Task.CompletedTask;
                });

                // Mark only the operations that actually require a token, so the docs
                // (and the "Try it" UI) show which endpoints need auth.
                options.AddOperationTransformer((operation, context, ct) =>
                {
                    var metadata = context.Description.ActionDescriptor.EndpointMetadata;
                    var requiresAuth = metadata.OfType<IAuthorizeData>().Any() && !metadata.OfType<IAllowAnonymous>().Any();

                    if (requiresAuth)
                    {
                        operation.Security ??= [];
                        operation.Security.Add(new OpenApiSecurityRequirement
                        {
                            [new OpenApiSecuritySchemeReference(BearerScheme, context.Document)] = []
                        });
                    }
                    return Task.CompletedTask;
                });
            });

            return services;
        }
    }
}

# syntax=docker/dockerfile:1.7
# -----------------------------------------------------------------------------
# NotBook: one image serving the API, the SignalR hubs and the Angular SPA from a
# single origin (no CORS, SameSite=Strict refresh cookie just works).
#   docker build -t notbook .
# -----------------------------------------------------------------------------

# --- 1. Build the Angular client ---------------------------------------------
FROM --platform=$BUILDPLATFORM node:24-alpine AS client
WORKDIR /src/client
# Dependencies first: this layer is cached until package*.json changes.
COPY client/package.json client/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY client/ ./
RUN npx ng build --configuration production

# --- 2. Build and publish the .NET API ---------------------------------------
# Framework-dependent + UseAppHost=false output is plain IL (SQLite native libs for
# every OS/arch are included), so it builds natively and runs on amd64 and arm64.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
# Project files first so `dotnet restore` is cached until dependencies change.
COPY NotBook.Solution/NotBook.Domain/NotBook.Domain.csproj NotBook.Domain/
COPY NotBook.Solution/NotBook.Application/NotBook.Application.csproj NotBook.Application/
COPY NotBook.Solution/NotBook.Infrastructure/NotBook.Infrastructure.csproj NotBook.Infrastructure/
COPY NotBook.Solution/NotBook.APIs/NotBook.APIs.csproj NotBook.APIs/
RUN dotnet restore NotBook.APIs/NotBook.APIs.csproj
COPY NotBook.Solution/NotBook.Domain/ NotBook.Domain/
COPY NotBook.Solution/NotBook.Application/ NotBook.Application/
COPY NotBook.Solution/NotBook.Infrastructure/ NotBook.Infrastructure/
COPY NotBook.Solution/NotBook.APIs/ NotBook.APIs/
RUN dotnet publish NotBook.APIs/NotBook.APIs.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# --- 3. Runtime ---------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    ConnectionStrings__DefaultConnection="Data Source=/data/notbook.db" \
    DOTNET_gcServer=0

# SQLite lives on a volume; the image's built-in non-root user (APP_UID) owns it.
RUN mkdir -p /data && chown "$APP_UID" /data

COPY --from=api /app ./
COPY --from=client /src/client/dist/client/browser ./wwwroot/

USER $APP_UID
VOLUME ["/data"]
EXPOSE 8080

# The runtime image has no curl; the app has a built-in probe mode.
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
    CMD ["dotnet", "NotBook.APIs.dll", "--healthcheck"]

ENTRYPOINT ["dotnet", "NotBook.APIs.dll"]

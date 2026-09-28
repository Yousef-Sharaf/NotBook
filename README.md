# NotBook

[![CI Pipeline](https://github.com/Yousef-Sharaf/NotBook/actions/workflows/ci.yml/badge.svg)](https://github.com/Yousef-Sharaf/NotBook/actions/workflows/ci.yml)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Angular](https://img.shields.io/badge/Angular-22-DD0031?logo=angular)](https://angular.dev/)
[![Docker](https://img.shields.io/badge/Docker-Multi--Arch-2496ED?logo=docker)](https://www.docker.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

Shared, real-time Pomodoro study and work rooms. Create a room, share its join code, and everyone works and rests on the same live, server-synchronized Work/Break timer.

- **Accounts & Identity:** Email + password authentication (with email verification and password reset flows) or one-tap Google Sign-In. Full guest session support with zero-loss upgrade to registered accounts.
- **Real-Time Collaboration:** Synchronized sessions for up to 20 participants over WebSockets (SignalR). Host controls for pause, skip, reset, duration adjustments, and participant management, with automatic host failover on disconnect.
- **Analytics & History:** Personal focus statistics, daily breakdown, and paginated/filterable session history.
- **Administration:** User search, account lock/unlock, role management, and global session revocation.
- **Modern UI/UX:** Responsive green design system with light/dark modes, full keyboard navigation, and screen-reader accessibility.

---

## Architecture

### System Topology

```
                     ┌────────────────────────────────────────────────────────┐
                     │                   Public Internet                      │
                     └──────────────────────────┬─────────────────────────────┘
                                                │ HTTPS (443/TCP) / HTTP/3 (443/UDP)
                                                ▼
                     ┌────────────────────────────────────────────────────────┐
                     │              TLS Reverse Proxy (Caddy / Fly.io)        │
                     │  - Automatic Let's Encrypt TLS renewal                 │
                     │  - WebSocket connection upgrade                        │
                     │  - Passes X-Forwarded-For & X-Forwarded-Proto          │
                     └──────────────────────────┬─────────────────────────────┘
                                                │ HTTP (8080) / Internal Network
                                                ▼
┌─────────────────────────────────────────────────────────────────────────────────────────┐
│ Container: NotBook (`notbook:latest`) — Runs as non-root (APP_UID 1654)                 │
│                                                                                         │
│  ┌─────────────────────────┐    ┌──────────────────────────┐    ┌────────────────────┐  │
│  │   Embedded SPA Shell    │    │      REST API & Auth     │    │   SignalR Hubs     │  │
│  │   (Angular 22 /wwwroot) │    │  (/api/auth, /api/stats) │    │ (/hubs/session,    │  │
│  │   Immutable CDN Cache   │    │  JWT + HttpOnly Cookie   │    │  /hubs/presence)   │  │
│  └─────────────────────────┘    └─────────────┬────────────┘    └─────────┬──────────┘  │
│                                               │                           │             │
│                                               ▼                           ▼             │
│                                ┌──────────────────────────────────────────────┐         │
│                                │   In-Memory LiveSessionRegistry & HubState   │         │
│                                └──────────────────────┬───────────────────────┘         │
│                                                       │ EF Core                         │
│                                                       ▼                                 │
│                                ┌──────────────────────────────────────────────┐         │
│                                │   SQLite Database with WAL Mode Enabled      │         │
│                                └──────────────────────┬───────────────────────┘         │
└───────────────────────────────────────────────────────┼─────────────────────────────────┘
                                                        │ Mount: /data
                                                        ▼
                                ┌──────────────────────────────────────────────┐
                                │    Persistent Volume (`notbook_data`)        │
                                │    `notbook.db`, `-wal`, and `-shm`          │
                                └──────────────────────────────────────────────┘
```

### Directory Structure

```
client/                     Angular 22 SPA (Standalone components, Signals, Material 3)
NotBook.Solution/
  NotBook.Domain/           Core entities and business rules (SessionTimer, SessionDurations)
  NotBook.Application/      Application services, DTOs, auth logic, in-memory live registry
  NotBook.Infrastructure/   EF Core (SQLite), repositories, JWT handlers, Google OAuth, SMTP
  NotBook.APIs/             Controllers, SignalR hubs, middleware pipeline, Program.cs
  NotBook.UnitTests/        xUnit test suite with fake time providers
  NotBook.IntegrationTests/ WebApplicationFactory with live SignalR hub clients
Dockerfile                  Multi-stage build: single hardened container (API + SPA on 1 origin)
docker-compose.yml          Local containerized preview (HTTP on port 8080)
docker-compose.prod.yml     Production deployment (Caddy reverse proxy + HTTPS)
deploy/                     Caddyfile (Let's Encrypt proxy) and fly.toml (Fly.io configuration)
.github/workflows/ci.yml    Continuous integration, multi-arch container build, and deployments
```

### Single-Origin & Auth Design

In production, Kestrel serves the compiled Angular SPA directly from `wwwroot`. This single-origin architecture eliminates cross-origin resource sharing (CORS) overhead and ensures `SameSite=Strict` cookies function reliably.

- **Access Token:** Short-lived 15-minute JWT, held strictly in-memory (never persisted to `localStorage` or `sessionStorage` to mitigate XSS exposure).
- **Refresh Token:** Stored in an `HttpOnly`, `Secure`, `SameSite=Strict` cookie scoped exclusively to `/api/auth`.
  - 14-day validity window.
  - Rotated on every renewal; token reuse automatically revokes the entire token lineage.
  - Stored at rest as cryptographic SHA-256 hashes.
- **Instant Revocation:** Each user record includes a security stamp verified against an in-memory cache (30s TTL). Security stamp modification immediately terminates sessions across all devices.

---

## Quick Start

### Option A: Local Native Development (Recommended for Coding)

**Prerequisites:** [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Node.js](https://nodejs.org/) (v22.22+ or v24.15+).

```bash
# 1. Start the API (http://localhost:5055)
cd NotBook.Solution
dotnet run --project NotBook.APIs --launch-profile http

# 2. In a separate terminal, start the Angular SPA (http://localhost:4200)
cd client
npm install
npm start
```

*The Angular dev server proxies `/api` and `/hubs` directly to port 5055 via `proxy.conf.json`.*

### Option B: Local Docker Preview (Production-Like)

Run the full production build locally in a container with a single command:

```bash
cp .env.example .env
docker compose up --build
```
Navigate to **http://localhost:8080**.

---

## Configuration & Environment Variables

Configuration precedence follows standard ASP.NET Core conventions:
1. `appsettings.json` (Production base defaults, zero secrets)
2. `appsettings.Development.json` (Local developer overrides)
3. Environment variables (`Section__Key` maps directly to `Section:Key`)

A fully documented template is maintained in [`.env.example`](.env.example).

| Environment Variable | Required | Default | Purpose & Guidance |
|---|---|---|---|
| `Jwt__SigningKey` | **Yes (Prod)** | *Generated in Dev* | Cryptographic signing key (≥ 32 bytes). Generate via `openssl rand -base64 48`. |
| `App__PublicUrl` | **Yes (Prod)** | `http://localhost:5055` | Canonical base URL used in email validation and password reset links. |
| `ConnectionStrings__DefaultConnection` | No | `Data Source=/data/notbook.db` | SQLite connection string. Points to container volume mount in production. |
| `Email__Host` | Recommended | *Empty (stdout log)* | SMTP server host (e.g., `smtp-relay.brevo.com`). If empty, emails print to console. |
| `Email__Port` | No | `587` | SMTP port (typically 587 for STARTTLS). |
| `Email__Username` / `Email__Password` | Recommended | *Empty* | SMTP authentication credentials. |
| `Email__FromAddress` | Recommended | `no-reply@notbook.example.com` | Verified sender address matching your SPF/DKIM records. |
| `Authentication__Google__ClientId` | No | *Empty* | Google OAuth 2.0 Web Client ID. Activates Google Sign-In button when set. |
| `Seed__AdminEmail` / `Seed__AdminPassword` | First Run | *Empty* | Provisions/promotes initial admin account. Remove password variable after setup. |
| `ForwardedHeaders__Enabled` | **Behind Proxy** | `false` | Must be `true` behind Caddy/Fly/Nginx to extract client IP and HTTPS scheme. |
| `Https__Redirect` | No | `true` | Enforces HTTPS redirection (`/health/*` probes are automatically exempt). |
| `RateLimiting__AuthPerMinute` | No | `10` | IP rate limit window for sensitive authentication endpoints. |
| `RateLimiting__RefreshPerMinute` | No | `30` | IP rate limit window for token refresh requests. |
| `RateLimiting__GlobalPerMinute` | No | `300` | Global per-IP rate limit across all general endpoints. |
| `OpenApi__Enabled` | No | `false` | Enables Scalar documentation UI (`/scalar`) and spec (`/openapi/v1.json`) in prod. |
| `Cors__AllowedOrigins__0` | No | *Empty* | Required only when hosting frontend assets on an external domain. |

> [!TIP]
> The Angular client requires zero build-time environment injection. It queries `GET /api/auth/config` at runtime to determine Google Client ID and environment flags dynamically.

---

## Docker & Containerization

The project uses a hardened, multi-stage [`Dockerfile`](Dockerfile) producing an immutable, minimal image:

1. **Stage 1 (Client):** Builds the Angular SPA with Node 24 Alpine.
2. **Stage 2 (API):** Compiles and publishes the .NET 10 Web API.
3. **Stage 3 (Runtime):** Copies compiled assets onto `mcr.microsoft.com/dotnet/aspnet:10.0`.
   - **Least Privilege:** Executes under the unprivileged `APP_UID` (UID 1654) user.
   - **Internal Healthcheck:** Employs a built-in zero-dependency probe (`dotnet NotBook.APIs.dll --healthcheck`) avoiding curl/wget attack surface in production.
   - **Stateless Root Filesystem:** Only `/data` is writable and mounted as a persistent volume.
   - **Multi-Architecture:** Natively builds and runs on `linux/amd64` and `linux/arm64`.

```bash
# Build multi-arch image locally with Buildx
docker buildx build -t notbook:latest --platform linux/amd64,linux/arm64 .
```

---

## CI/CD Pipeline

The GitHub Actions workflow [`.github/workflows/ci.yml`](.github/workflows/ci.yml) enforces quality gates and automates container publishing:

| Job | Trigger | Execution Steps |
|---|---|---|
| **backend** | Push / Pull Request | NuGet cache restore → `dotnet build -warnaserror` → `dotnet test` with TRX export → `dotnet ef migrations has-pending-model-changes` validation. |
| **frontend** | Push / Pull Request | `npm ci` → `npx ng build --configuration production` (enforces bundle budgets) → `npx ng test --watch=false`. |
| **image** | Push to `main` | Multi-arch build (`linux/amd64`, `linux/arm64`) pushed to GitHub Container Registry (`ghcr.io/<owner>/notbook:latest` and `:sha-<hash>`) with GitHub Actions cache. |
| **deploy-fly** | Push to `main` | Runs if repo variable `FLY_APP` is defined. Executes `flyctl deploy` using secret `FLY_API_TOKEN`. |
| **deploy-vps** | Push to `main` | Runs if repo variable `DEPLOY_HOST` is defined. Executes SSH deploy updating `docker-compose.prod.yml` and running image prune. |

---

## Production Deployment & Hosting

Because live sessions and SignalR presence registries are currently held in-memory, NotBook must be deployed as **exactly one container instance** attached to persistent storage.

### Option 1: Managed Cloud — Fly.io (Zero Ops)

Fly.io provides automated SSL, persistent volume management, and zero OS maintenance.

1. **Install CLI & Authenticate:**
   ```bash
   fly auth login
   ```
2. **Provision App & Storage Volume:**
   ```bash
   fly apps create notbook-prod
   fly volumes create notbook_data --size 1 --region fra --app notbook-prod
   ```
3. **Configure Secrets & Environment:**
   ```bash
   fly secrets set --app notbook-prod \
     Jwt__SigningKey="$(openssl rand -base64 48)" \
     App__PublicUrl="https://notbook-prod.fly.dev" \
     Seed__AdminEmail="admin@example.com" \
     Seed__AdminPassword="TemporaryInitialAdminPassword123!" \
     Email__Host="smtp-relay.brevo.com" \
     Email__Port="587" \
     Email__Username="your-smtp-user" \
     Email__Password="your-smtp-password" \
     Email__FromAddress="no-reply@yourdomain.com"
   ```
4. **Deploy Application:**
   Update `app = "notbook-prod"` in `deploy/fly.toml`, then execute:
   ```bash
   fly deploy -c deploy/fly.toml --dockerfile Dockerfile
   ```
5. **Post-Deployment Hygiene:** Sign in with the seeded admin account, then clear the seed password secret:
   ```bash
   fly secrets unset Seed__AdminPassword --app notbook-prod
   ```

---

### Option 2: Self-Hosted VPS — Docker Compose + Caddy

Ideal for any Linux VPS (Ubuntu/Debian on Hetzner, DigitalOcean, Oracle Cloud Always Free ARM/x86).

#### 1. Server Firewall & Host Preparation
```bash
# Install Docker and Compose plugin
curl -fsSL https://get.docker.com | sh
sudo usermod -aG docker $USER

# Allow required ports (including UDP 443 for HTTP/3 QUIC)
sudo ufw allow 22/tcp
sudo ufw allow 80/tcp
sudo ufw allow 443/tcp
sudo ufw allow 443/udp
sudo ufw enable
```

#### 2. Configure Directory & Environment
Create a deployment folder on the server (e.g. `~/notbook`):
```bash
mkdir -p ~/notbook/deploy
cd ~/notbook
```
Copy `docker-compose.prod.yml`, `deploy/Caddyfile`, and create your `.env`:

```bash
# Restrict file permissions to the current user
touch .env && chmod 600 .env
```

Populate `.env` with production values:
```ini
DOMAIN=notbook.yourdomain.com
NOTBOOK_IMAGE=ghcr.io/your-github-username/notbook:latest
Jwt__SigningKey=<generate with: openssl rand -base64 48>
App__PublicUrl=https://notbook.yourdomain.com
Seed__AdminEmail=admin@yourdomain.com
Seed__AdminPassword=<secure-temporary-password>
Email__Host=smtp.resend.com
Email__Port=587
Email__Username=resend
Email__Password=re_xxxxxxxxxxxx
Email__FromAddress=no-reply@yourdomain.com
```

#### 3. Launch Services
```bash
docker compose -f docker-compose.prod.yml pull
docker compose -f docker-compose.prod.yml up -d
```
*Caddy automatically requests, verifies, and installs Let's Encrypt TLS certificates upon receiving the first request.*

---

## Production Operations & Maintenance

### Health Probes & Monitoring

The application exposes two distinct health endpoints for container orchestrators and reverse proxies:

| Endpoint | Probe Type | Behavior | Usage |
|---|---|---|---|
| `GET /health/live` | **Liveness** | Returns HTTP 200 immediately if Kestrel process is serving requests. | Orchestrator restart check (detects process deadlocks). |
| `GET /health/ready` | **Readiness** | Executes a lightweight SQLite query (`SELECT 1`). Returns HTTP 200 if DB is healthy. | Load balancer traffic routing check. |

Probes return structured JSON:
```json
{
  "status": "Healthy",
  "checks": [
    { "name": "database", "status": "Healthy" }
  ]
}
```

### Logging & Diagnostics

- **Format:** Structured JSON on `stdout` in production (via Serilog). Human-readable ANSI text in development.
- **Trace Correlation:** Every error response returns an RFC 7807 ProblemDetails payload containing a `traceId`. Search the container logs for this `traceId` to view the full request lifecycle and associated exception details.
- **Log Rotation:** In standalone Docker VPS environments, prevent disk exhaustion by defining Docker logging options in `docker-compose.prod.yml` or `/etc/docker/daemon.json`:
  ```yaml
  logging:
    driver: "json-file"
    options:
      max-size: "10m"
      max-file: "3"
  ```

### Database Backups & Disaster Recovery

All state resides in `/data/notbook.db` along with `-wal` and `-shm` write-ahead logs.

#### Safe Online Backup (Zero Downtime)
SQLite supports safe online backups without stopping the running container:

```bash
# Execute safe VACUUM INTO inside the running container
docker compose -f docker-compose.prod.yml exec notbook \
  sqlite3 /data/notbook.db "VACUUM INTO '/data/backup-$(date +%F).db';"

# Copy the consistent snapshot out of the container volume
docker cp $(docker compose -f docker-compose.prod.yml ps -q notbook):/data/backup-$(date +%F).db ./notbook-backup-$(date +%F).db

# Remove the temporary backup file from the volume
docker compose -f docker-compose.prod.yml exec notbook rm /data/backup-$(date +%F).db
```

#### Cold Volume Archive
```bash
docker compose -f docker-compose.prod.yml stop notbook
docker run --rm -v notbook_notbook-data:/data -v "$PWD":/backup alpine \
  tar czf /backup/notbook-$(date +%F).tgz -C /data .
docker compose -f docker-compose.prod.yml start notbook
```

#### Disaster Recovery / Restore Procedure
To restore from a backup archive:
```bash
# 1. Stop the application container
docker compose -f docker-compose.prod.yml stop notbook

# 2. Extract backup contents back into the volume
docker run --rm -v notbook_notbook-data:/data -v "$PWD":/backup alpine \
  sh -c "rm -rf /data/* && tar xzf /backup/notbook-YYYY-MM-DD.tgz -C /data && chown -R 1654:1654 /data"

# 3. Start the application container
docker compose -f docker-compose.prod.yml start notbook
```

---

## Infrastructure Troubleshooting Runbook

### 1. `attempt to write a readonly database` / Permission Denied on `/data`
- **Cause:** The Docker container runs as non-root user `APP_UID` (UID `1654`). If the host directory or volume was created by `root`, the container cannot create or lock `notbook.db`.
- **Resolution:**
  ```bash
  docker compose -f docker-compose.prod.yml exec --user root notbook chown -R 1654:1654 /data
  ```

### 2. SignalR / WebSocket Connection Drops Behind Reverse Proxy
- **Symptoms:** Live timer freezes; console logs `Error: WebSocket closed with status code 1006`.
- **Checks:**
  - Verify Caddyfile proxies the WebSocket upgrade properly (Caddy does this automatically via `reverse_proxy`).
  - If using Nginx instead of Caddy, ensure `Upgrade $http_upgrade` and `Connection "upgrade"` headers are explicitly configured.
  - Verify firewall permits bidirectional long-lived TCP sessions without aggressive idle-timeout kills (keep-alive ping is set to 15s in SignalR).

### 3. Caddy Fails to Obtain Let's Encrypt Certificate
- **Symptoms:** Browser reports `ERR_CONNECTION_REFUSED` or untrusted self-signed certificate.
- **Diagnostics:**
  ```bash
  docker compose -f docker-compose.prod.yml logs caddy
  ```
- **Checks:**
  - Verify public DNS `A` and `AAAA` records resolve directly to the server's public IP.
  - Confirm port `80` is open and reachable from the internet (Let's Encrypt ACME HTTP-01 challenge requires port 80).

### 4. Database Lock During Migrations
- **Cause:** Multiple processes attempting migrations or an unclean container termination while holding an exclusive lock.
- **Resolution:** The single-instance design ensures migrations execute sequentially on container startup. Verify no zombie instances or debug tools are holding file handles on `notbook.db`.

---

## Testing

```bash
# Run backend test suite (111 unit tests + 40 integration tests)
cd NotBook.Solution
dotnet test

# Run frontend Vitest suite (headless mode)
cd client
npx ng test --watch=false

# Validate frontend production build and asset size budgets
npx ng build --configuration production
```

- **Unit Tests:** Utilize `Microsoft.Extensions.Time.Testing.FakeTimeProvider` for zero-latency testing of timer state transitions, host handover logic, token expiration, and grace period calculations.
- **Integration Tests:** Leverage `Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory` paired with real SignalR hub clients to validate the complete HTTP pipeline, refresh-cookie rotation, rate limiting, and ProblemDetails responses.

---

## Security Specifications

- **Password Storage:** ASP.NET Core Identity PBKDF2 with HMAC-SHA512. Automatically upgrades hash iterations as framework defaults advance. Password policy: 8–128 characters, requiring at least one letter and one number.
- **Brute-Force Protection:** 5 consecutive failed sign-in attempts trigger an automatic 15-minute account lockout, combined with per-IP rate limiting (`RateLimiting__AuthPerMinute`). Response timing is constant to prevent email enumeration attacks.
- **Single-Use Tokens:** Email confirmation (24h validity) and password reset (1h validity) tokens are stored strictly as SHA-256 hashes. Executing a password reset immediately revokes all active refresh tokens and rotates the security stamp.
- **Hardened HTTP Response Headers:**
  - Content Security Policy (`default-src 'self' ...`, disallows inline script execution).
  - `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`.
  - `Referrer-Policy: strict-origin-when-cross-origin`.
  - HTTP Strict Transport Security (`HSTS`) with `max-age=31536000` outside Development.
- **Zero Secrets in Repository:** Codebase contains zero hardcoded keys or credentials. All development setups generate volatile keys or leverage dotnet user-secrets.

---

## Architectural Decisions & Constraints

- **Single-Instance Deployment by Design:** Live session timers, participant presence, and background email dispatchers are managed in-process for microsecond latency and zero external infrastructure dependencies. Scaling horizontally would necessitate an external Redis SignalR backplane, distributed lock managers, and a distributed message queue.
- **SQLite Engine:** Delivers optimal performance for single-instance applications with zero database administration overhead. Migration to PostgreSQL or SQL Server requires only modifying the EF Core DbContext provider configuration and creating a baseline migration.
- **Participant State Lifecycle:** Active room participation is maintained ephemerally in `LiveSessionRegistry`. Completed focus intervals are persisted permanently as `FocusRecords`.

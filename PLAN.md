# NotBook: Implementation Plan (Phase 5, M1 to M8)

**Repo root:** `E:\Projects\GitHup\NotBook`. Paths below are relative to it: `NotBook.Solution/...` is the .NET solution and `client/` is the new Angular app.
**Inputs:** `C:\Users\Sharaf\.claude\plans\i-want-to-plan-crispy-eich.md` (Phases 1–4, decisions D1–D6, Bucket-1 cleanup already applied).

---

## 0. Ground rules for the implementing agent

1. **No git commits.** The user commits manually. Leave `.github/workflows/` empty; it is a deliberate placeholder.
2. **Build gate after every milestone.** `dotnet build E:/Projects/GitHup/NotBook/NotBook.Solution/NotBook.Solution.slnx` must finish with 0 errors and 0 warnings. From M2 on, `dotnet test` on the same `.slnx` must also be green.
3. **Stop the API before you build.** A running `dotnet run` locks `bin/*.dll` on Windows and the build fails with MSB3027 or MSB3021.
4. **How to run the API in dev.** Use `dotnet run --project E:/Projects/GitHup/NotBook/NotBook.Solution/NotBook.APIs --launch-profile http` in the background, which serves http://localhost:5055. Always use the `http` profile in dev: the Angular proxy targets it, and M1 turns off HTTPS redirection in Development. (`NotBook.APIs.csproj.user` has VS set to `https`, which is fine for VS F5 but don't use it for proxy work.)
5. **The dev DB is disposable.** If schema or migration state gets confused, delete `NotBook.Solution/NotBook.APIs/NotBook.db*`. From M1 on, Development startup auto-migrates. Don't use `dotnet ef database update`: it resolves `Data Source=NotBook.db` against the shell's working directory and can create a stray DB file.
6. **Package versions.**
   - ASP.NET Core / EF Core / SignalR packages stay pinned to **10.0.10**, matching the existing EF packages.
   - Everything else uses the latest stable version that supports net10.0.
   - Microsoft.IdentityModel.* versions must match the version that `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.10 pulls in transitively. Check with `dotnet list package --include-transitive`, otherwise you get NU1605 downgrade errors.
7. **Deliberate change from the M1–M8 ordering: tests start earlier.** Test projects are created when a milestone first needs them as its verification tool:
   - `NotBook.UnitTests` in M2, as the safety net for the registry refactor.
   - `NotBook.IntegrationTests` in M3, because it is the only headless way to verify JWT-over-SignalR. There is no Node or browser until M7.
   - M4 and M5 each add tests for their own features.
   - **M6 remains the "test milestone"**: it fills the coverage checklist, hardens the tests, and removes flakiness.
8. **Exceptions → responses.** Application code throws typed exceptions (defined in M1). REST maps them through `GlobalExceptionHandler`; hubs map them to `HubException` through a hub filter. No custom `"Error"` events any more.

---

## 1. Target contract (the reference for both backend and Angular)

### REST

| Method & path | Auth | Body → Response |
|---|---|---|
| GET `/api/auth/config` | anonymous | → `{ googleClientId: string\|null, devLoginEnabled: bool }` |
| POST `/api/auth/guest` | anonymous | `{ displayName }` → `AuthResult` |
| POST `/api/auth/google` | anonymous; if a guest Bearer token is sent, the guest is upgraded | `{ idToken }` → `AuthResult` |
| POST `/api/auth/dev-login` | anonymous, **Development only** (otherwise 404) | `{ displayName }` → `AuthResult` |
| GET `/api/auth/me` | `[Authorize]` | → `UserDto` (also updates `LastSeenAtUtc`, at most once per hour) |
| POST `/api/sessions` | policy `Account` (non-guest) | `{ name?, workDuration, breakDuration }` → `SessionResultDto` |
| POST `/api/sessions/join` | anonymous (validate-code lookup, behaviour unchanged) | `{ joinCode }` → `SessionResultDto` or 404 |
| GET `/api/sessions/current` | `[Authorize]` | → `{ sessionId, joinCode }` or 204 |
| GET `/api/stats/me` | policy `Account` | → `{ completedWorkPhases, totalFocusMinutes }` |

Shapes:
- `AuthResult = { token, expiresAtUtc, user: UserDto }`
- `UserDto = { id, displayName, isGuest, email? }`
- Errors are RFC 7807 ProblemDetails.

### Hub `/hubs/session` (`[Authorize]`; userId always comes from the JWT `sub` claim)

- **Methods:**
  - `JoinSession(joinCode) → SessionState`
  - `LeaveSession()`
  - `StartTimer()`, `PauseTimer()`, `SkipPhase()`, `ResetTimer()`
  - `UpdateDurations(workMinutes, breakMinutes)`
  - `KickParticipant(userId)`
- **Server → client events:**
  - `SessionState(SessionState)`, the full snapshot, sent only when something changes.
  - `RemovedFromSession({ sessionId, reason: "Kicked" | "Left" })`.

`SessionState` shape:

```
SessionState = { sessionId, joinCode, name, workMinutes, breakMinutes, hostUserId, version,
                 participants: [{ userId, displayName, isConnected, isHost }],
                 timer: { phase: "Work"|"Break", isRunning, phaseEndsAtUtc|null,
                          remainingWhenPausedMs, phaseDurationMs, serverNowUtc } }
```

- `timer` is the D2 snapshot plus `phaseDurationMs`, which the progress ring needs.
- `version` increases per session. Clients ignore any snapshot with a version at or below the one they hold. This guards against out-of-order delivery from concurrent sends.

### Hub `/hubs/presence?visitorId=<uuid>` (anonymous)

- Event: `CountsUpdated({ online, inSession })`.
- It is sent to the caller when they connect, and to everyone at most every 5 s, only when the counts change.

### Exception mapping

| Exception | REST | Hub |
|---|---|---|
| `NotFoundException` | 404 | `HubException(msg)` |
| `BusinessRuleException` (new) | 400 | `HubException(msg)` |
| `ForbiddenException` (new) | 403 | `HubException(msg)` |
| `AuthenticationFailedException` (new) | 401 | `HubException(msg)` |
| anything else | 500 (logged) | generic hub error (logged) |

The existing `InvalidOperationException → 400` mapping is **removed**. Framework IOEs must not leak as 400s. `SessionService`'s break-duration check switches to `BusinessRuleException`.

---

## M1: Authentication (guest, dev-login, Google → own JWT)

**Goal:** real identities exist, REST session creation is tied to the token, and the hub still works unauthenticated exactly as today (it is rewritten in M3).

**New packages**
- `NotBook.Infrastructure`:
  - `Google.Apis.Auth` (latest)
  - `Microsoft.IdentityModel.JsonWebTokens` (version aligned per rule 0.6)
- `NotBook.APIs`: `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.10

**DB:** no schema change. `GoogleSubject` and `LastSeenAtUtc` already exist.

### Tasks

**1.1 Application exceptions.** Needed so REST and hubs can map outcomes without inspecting messages.
- Create:
  - `NotBook.Application/Exceptions/BusinessRuleException.cs`
  - `NotBook.Application/Exceptions/ForbiddenException.cs`
  - `NotBook.Application/Exceptions/AuthenticationFailedException.cs`
- Modify `NotBook.APIs/ErrorHandling/GlobalExceptionHandler.cs`: add the 400/403/401 mappings and drop the `InvalidOperationException` case.
- In `SessionService`, the break-duration check now throws `BusinessRuleException`.

**1.2 Claim constants and Application abstractions.**
- `NotBook.Application/Auth/NotBookClaimTypes.cs`: `Sub = "sub"`, `Name = "name"`, `IsGuest = "is_guest"`.
- `NotBook.Application/Auth/IJwtTokenGenerator.cs`: `IssuedToken Generate(User user)`, where `IssuedToken(string Token, DateTime ExpiresAtUtc)`.
- `NotBook.Application/Auth/IGoogleTokenValidator.cs`: `Task<GoogleIdentity> ValidateAsync(string idToken, CancellationToken ct)`, where `GoogleIdentity(string Subject, string? Email, string? Name)`. It throws `AuthenticationFailedException` for an invalid token.

**1.3 DTOs.**
- `NotBook.Application/DTOs/Auth/`:
  - `GuestLoginDto` (`[Required, StringLength(32, MinimumLength = 1)] DisplayName`)
  - `GoogleLoginDto` (`[Required] IdToken`)
  - `DevLoginDto`
  - `AuthResultDto`
  - `UserDto`
- Modify `CreateSessionDto`: **remove `CreatedByUserId`**, because it now comes from the token.
- Modify `JoinSessionDto`: remove the unused `UserId`. The JSON binder ignores extra fields, so old callers still work and the endpoint behaves the same.

**1.4 User repository.**
- `IUserRepository` and `UserRepository`: add `GetByGoogleSubjectAsync(string sub)`.

**1.5 `AuthService`** (`NotBook.Application/IServices/IAuthService.cs`, `NotBook.Application/Services/AuthService.cs`).

Dependencies: `IUserRepository`, `IJwtTokenGenerator`, `IGoogleTokenValidator`, app clock (`TimeProvider`, see 1.8), `ILogger`.

- **`GuestLoginAsync(dto)`:**
  - Trim the name. If it is empty after trimming, throw `BusinessRuleException`.
  - Create `User { IsGuest = true, Username = name, LastSeenAtUtc = now }` and issue a token.
- **`GoogleLoginAsync(dto, Guid? currentUserId, bool currentIsGuest)`:**
  1. Validate the token and get `GoogleIdentity`.
  2. If a user with that `GoogleSubject` exists: update `LastSeen` and return a token for that user. This is the "switch to existing account, no merge" rule; the guest row is left as it is.
  3. Otherwise, if the caller is a guest: **upgrade in place**. Set `GoogleSubject`, `Email`, `IsGuest = false`, keep their chosen `Username`, update `LastSeen`, and return a new token. Same userId, so history is kept.
  4. Otherwise: create an account with `Username = identity.Name ?? email-prefix ?? "User"`.
- **`DevLoginAsync(dto)`:** find or create a **non-guest** user with `GoogleSubject = "dev|" + name.ToLowerInvariant()`.
  - Logging in again with the same name returns the same account, so stats persist across dev logins.
  - The `dev|` prefix can never collide with a numeric Google `sub`.
- **`GetMeAsync(userId)`:**
  - If the user is missing, throw `AuthenticationFailedException("Account no longer exists")`. This covers a DB reset or a cleaned-up guest while the token is still valid.
  - Update `LastSeenAtUtc` if it is null or older than 1 h.
  - Return `UserDto`.

**1.6 Infrastructure auth adapters.**

- `NotBook.Infrastructure/Auth/JwtOptions.cs`: `Issuer`, `Audience`, `SigningKey`, `ExpiryDays = 7`.
- `NotBook.Infrastructure/Auth/JwtTokenGenerator.cs`:
  - Uses `JsonWebTokenHandler` with HS256.
  - Claims: `sub`, `name`, `is_guest` ("true"/"false"), `jti`.
  - **Uses `TimeProvider.System` deliberately, not the app clock.** Tokens are validated against real time, and integration tests advance a fake clock by 25+ minutes. A fake-clock issue time would produce "not yet valid" tokens.
- `NotBook.Infrastructure/Auth/GoogleAuthOptions.cs`: `ClientId`.
- `NotBook.Infrastructure/Auth/GoogleTokenValidator.cs`:
  - If `ClientId` is empty, throw `BusinessRuleException("Google sign-in is not configured on this server")`.
  - Otherwise call `GoogleJsonWebSignature.ValidateAsync(idToken, new() { Audience = [ClientId] })`.
  - Catch `InvalidJwtException` and rethrow as `AuthenticationFailedException`.
  - The "not configured" check lives here, not in the controller, so integration tests can swap in a fake validator without a client ID.

**1.7 JWT bearer setup.** Create `NotBook.APIs/Setup/AuthSetup.cs` with an extension `AddNotBookAuthentication(this IServiceCollection, IConfiguration)`.

- Bind `JwtOptions` from the `Jwt` section with `.Validate(key is at least 32 UTF-8 bytes).ValidateOnStart()`.
- Bind `GoogleAuthOptions` from `Authentication:Google`.
- `AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer()`, then configure lazily through `AddOptions<JwtBearerOptions>(scheme).Configure<IOptions<JwtOptions>>(...)`. Lazy configuration lets test config overrides apply.
- Set `MapInboundClaims = false`. Token validation parameters: issuer, audience, signing key, lifetime, `NameClaimType = "name"`.
- Set `Events.OnMessageReceived`. This is load-bearing: browsers cannot set headers on WebSockets or SSE, so the SignalR client sends the token as `?access_token=`.

```csharp
OnMessageReceived = ctx =>
{
    var token = ctx.Request.Query["access_token"];
    if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs/session"))
        ctx.Token = token;
    return Task.CompletedTask;
}
```

- Add authorization policy `"Account"` = `RequireAuthenticatedUser().RequireClaim("is_guest", "false")`.
- Create `NotBook.APIs/Auth/ClaimsPrincipalExtensions.cs` with:
  - `GetUserId()`: parses `sub`, throws `AuthenticationFailedException` if it is missing.
  - `TryGetUserId()`
  - `IsGuest()`

**1.8 App clock.** Create `NotBook.APIs/Setup/AppClock.cs` with `public const string Key = "notbook-app-clock"`.

- Register `builder.Services.AddKeyedSingleton<TimeProvider>(AppClock.Key, TimeProvider.System)`.
- Application classes take a plain `TimeProvider` in their constructor. In APIs, register them with `ActivatorUtilities.CreateInstance<T>(sp, sp.GetRequiredKeyedService<TimeProvider>(AppClock.Key))`.
- Hosted services in APIs can use `[FromKeyedServices(AppClock.Key)]`.
- **Why keyed:** ASP.NET Core's auth handlers and SignalR's keep-alive/timeout logic may pick up an unkeyed `TimeProvider` from DI. If tests replaced the global one with `FakeTimeProvider`, advancing it 16 s or 25 min could time out the SignalR connection or break token checks. The keyed clock isolates app time from framework time.

**1.9 DI and pipeline** (`NotBook.APIs/Program.cs`; optionally move registrations into `NotBook.APIs/Setup/ServiceRegistration.cs` to keep `Program.cs` short).

- `AddDbContext<AppDbContext>((sp, o) => o.UseSqlite(sp.GetRequiredService<IConfiguration>().GetConnectionString("DefaultConnection")))`. This reads the connection string lazily, so the integration-test override works.
- Register `IJwtTokenGenerator` (singleton), `IGoogleTokenValidator` (singleton), and `IAuthService` (scoped, with the app clock).
- `AddControllers().AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))`.
- Pipeline order: `UseExceptionHandler` → (non-Development only) `UseHttpsRedirection` → `UseCors` → `UseAuthentication` → `UseAuthorization` → map endpoints.
- Development only, after `Build()`: create a scope and call `db.Database.Migrate()`. This gives fresh clones and tests a DB automatically. EF 9+ throws here if model changes are pending, which is a useful guard.

**1.10 AuthController and SessionsController changes.**
- Create `NotBook.APIs/Controllers/AuthController.cs` with the endpoints from section 1.
  - `dev-login` returns `NotFound()` unless `IHostEnvironment.IsDevelopment()`.
  - `config` returns `googleClientId` (null if empty) and `devLoginEnabled = IsDevelopment()`.
  - `google` is `[AllowAnonymous]` and passes `User.TryGetUserId()` and `User.IsGuest()` so guests can upgrade.
- Modify `NotBook.APIs/Controllers/SessionsController.cs`:
  - Put `[Authorize(Policy = "Account")]` on create and pass `User.GetUserId()`.
  - Join stays anonymous.
- Modify `ISessionService`/`SessionService`:
  - Signature becomes `CreateSessionAsync(CreateSessionDto dto, Guid userId)`.
  - Inject `IUserRepository`. If the user is missing, throw `AuthenticationFailedException`; if they are a guest, throw `ForbiddenException`. This is defense in depth and prevents the FK 500 from Phase 1.

**1.11 Configuration.**
- `appsettings.json`: `"Jwt": { "Issuer": "NotBook", "Audience": "NotBook", "ExpiryDays": 7, "SigningKey": "" }` and `"Authentication": { "Google": { "ClientId": "" } }`, with a placeholder comment in the README (M8).
- `appsettings.Development.json`: `Jwt:SigningKey` set to a clearly named dev-only key of at least 48 chars. Outside Development, `ValidateOnStart` fails fast if the key is empty.

**1.12 `.http` file.** Update `NotBook.APIs/NotBook.APIs.http`:
- Target `http://localhost:5055`.
- Add guest, dev-login, me, config, create (with `Authorization: Bearer {{token}}`), and join.

### Verification (M1)

1. `dotnet build` passes.
2. Run the API (http profile) and check with `curl`:
   - `GET /api/auth/config` → `devLoginEnabled: true`, `googleClientId: null`.
   - `POST /api/auth/guest {"displayName":"Ann"}` → token. Then `POST /api/sessions` with that token → **403**. The same call without a token → **401**.
   - `POST /api/auth/dev-login {"displayName":"Dev"}` → token. `POST /api/sessions` → 200 with a join code.
   - `POST /api/sessions/join {"joinCode":"<code lower-cased>"}` → 200.
   - `GET /api/auth/me` with the token → 200.
   - `POST /api/auth/google {"idToken":"x"}` → 400 "not configured".
3. The existing hub still accepts `JoinSession(code, userId)`. It is unchanged in M1.

---

## M2: Live-session registry refactor (behaviour-preserving)

**Goal:** replace `SessionConnectionManager` with an Application-layer registry, a notifier interface, a TimeProvider, and a 1 s ticker. The observable behaviour stays the same:
- `JoinSession(joinCode, userId)` works.
- `ParticipantsUpdated(count)` is broadcast.
- One session per user.
- Multiple connections per user.
- 15 s grace.

Hub errors become `HubException` (Phase 3 decision). The old test page already handles invoke failures.

**New packages**
- `NotBook.Application`: `Microsoft.Extensions.Logging.Abstractions` (10.0.x).
- `NotBook.UnitTests` (new):
  - `xunit` (created from the `dotnet new xunit` template)
  - `Microsoft.Extensions.TimeProvider.Testing`
  - project references to Domain and Application
- Add to the solution with `dotnet sln NotBook.Solution.slnx add NotBook.UnitTests/NotBook.UnitTests.csproj`.

**DB:** none.

### Tasks

**2.1 Registry constants and notifier interface.**
- `NotBook.Application/Sessions/SessionRules.cs`: `GracePeriod = 15 s`, `MaxParticipants = 20`. The cap is only enforced from M4.
- `NotBook.Application/Sessions/ISessionNotifier.cs`, **interim M2 shape**: `Task ParticipantCountChangedAsync(Guid sessionId, int count)`. It is replaced in M3; keeping it minimal here keeps M2 truly behaviour-preserving.

**2.2 Registry.**
- Files: `NotBook.Application/Sessions/ILiveSessionRegistry.cs` and `LiveSessionRegistry.cs`, plus internal `LiveSession.cs` and `LiveParticipant.cs`.
- **State:** a single `lock` guards everything:
  - `Dictionary<Guid, LiveSession> _sessions`
  - `Dictionary<Guid userId, Guid sessionId> _userSession`
  - `Dictionary<string connId, (Guid UserId, Guid SessionId)> _connections`
  - `LiveParticipant` holds `UserId`, `JoinedAtUtc`, `HashSet<string> ConnectionIds`, and `DateTimeOffset? GraceExpiresAtUtc`.
- **Grace is data, not a Task.** When a participant's last connection drops, set `GraceExpiresAtUtc = now + 15s`. A rejoin clears it. `TickAsync` removes expired participants. This deletes the `Task.Delay`/`CancellationTokenSource` machinery.
- **Interim API:**
  - `Task<int> JoinAsync(Guid sessionId, Guid userId, string connectionId)`. Throws `BusinessRuleException("You are already in another session")`. Broadcasts the count through the notifier.
  - `Task DisconnectAsync(string connectionId)`
  - `Task TickAsync(CancellationToken ct)`
  - `int GetParticipantCount(Guid sessionId)`
- **Concurrency pattern (keep it for all later milestones):**
  1. Under the lock, mutate state and build an immutable list of pending effects (notifications, and later store writes).
  2. Release the lock.
  3. Await each effect, wrapped in `try/catch` with a log. Never await inside the lock.
- Inject a `TimeProvider` (the app clock) and `ILogger<LiveSessionRegistry>`.

**2.3 APIs adapters.**
- `NotBook.APIs/Hubs/SignalRSessionNotifier.cs`: uses `IHubContext<SessionHub>` and sends `"ParticipantsUpdated"` with the count to group `sessionId.ToString()`.
- `NotBook.APIs/BackgroundServices/SessionTickerService.cs`:
  - A `BackgroundService` with `using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), appClock)`.
  - Loop: `await registry.TickAsync(ct)` inside `try/catch (Exception) { log }`, so the loop never dies.

**2.4 Hub.**
- Modify `NotBook.APIs/Hubs/SessionHub.cs`: same signature `JoinSession(string joinCode, Guid userId)`.
  - Order: look up the session (throw `NotFoundException` if not found), add to the group, call `registry.JoinAsync`. If the join throws, remove from the group again.
  - `OnDisconnectedAsync` calls `registry.DisconnectAsync`.
  - Remove the `IHubContext` callback plumbing.
- Create `NotBook.APIs/Hubs/HubExceptionFilter.cs` (`IHubFilter`): maps the Application exceptions to `HubException(message)`. Register it with `AddSignalR(o => { o.AddFilter<HubExceptionFilter>(); ... })`.
- **Delete** `NotBook.APIs/Hubs/SessionConnectionManager.cs`.
- In `Program.cs`, register:
  - the registry as a singleton with the app clock
  - `ISessionNotifier` → `SignalRSessionNotifier` as a singleton
  - `AddHostedService<SessionTickerService>()`

**2.5 First unit tests** (`NotBook.Solution/NotBook.UnitTests/Sessions/LiveSessionRegistryGraceTests.cs`, plus `Fakes/FakeSessionNotifier.cs`, which records calls).

Build the registry with `new FakeTimeProvider(DateTimeOffset.UtcNow)` and call `TickAsync` directly (no background service). Test cases:
- Join → count 1.
- Two connections for the same user → count 1.
- Dropping one of two connections → no grace.
- Dropping the last connection → still counted, then after `Advance(14s)` + Tick still counted, then after `Advance(2s)` + Tick removed and the notifier was called.
- Rejoin within grace cancels the removal.
- Joining another session → `BusinessRuleException`.
- After grace expiry the user can join a different session.

### Verification (M2)

- `dotnet build` passes.
- `dotnet test` → registry grace tests green.
- Run the API: it starts without errors and the ticker log shows no exceptions.
- The old manual test page, if the user runs it, still works. This is optional; the unit tests are the gate.

---

## M3: SessionHub rewrite (authenticated, full state), PresenceHub, session lifecycle

**Goal:**
- The hub requires a JWT and there is no `userId` parameter any more.
- Clients receive a full `SessionState` (participants with names, host, connected flag).
- Host assignment and handover work.
- Explicit leave works.
- A session ends when its last participant leaves.
- Global counters work.

**New packages**
- `NotBook.IntegrationTests` (new xunit project):
  - `Microsoft.AspNetCore.Mvc.Testing` 10.0.10
  - `Microsoft.AspNetCore.SignalR.Client` 10.0.10
  - `Microsoft.Extensions.TimeProvider.Testing`
  - project reference to `NotBook.APIs`
- Add it to the `.slnx`.

**DB:** none. `EndedAtUtc` already exists.

### Tasks

**3.1 State DTOs** (`NotBook.Application/Sessions/SessionStateDto.cs`): immutable records `SessionStateDto`, `ParticipantDto`, and `SessionRemovalDto`, plus `RemovalReason { Kicked, Left }`.
- M3 ships `SessionStateDto` without `Timer`; M4 adds it.
- `LiveSessionInfo(Guid SessionId, string JoinCode, string? Name, int WorkMinutes, int BreakMinutes)`
- `ParticipantIdentity(Guid UserId, string DisplayName)`

**3.2 Notifier, final shape.**
- Replace the interim method with:
  - `Task SessionStateChangedAsync(SessionStateDto state)`, which sends `"SessionState"` to the group.
  - `Task ParticipantRemovedAsync(Guid sessionId, IReadOnlyCollection<string> connectionIds, RemovalReason reason)`, which removes each connection from the group and sends `"RemovedFromSession"` to those connection ids.
- Update `SignalRSessionNotifier` accordingly.

**3.3 Persistence port for the singleton registry.**
- `NotBook.Application/Sessions/ILiveSessionStore.cs`: `Task MarkEndedAsync(Guid sessionId, DateTime endedAtUtc)`. It grows in M4 and M5.
- `NotBook.Infrastructure/Sessions/LiveSessionStore.cs`: a singleton that uses `IServiceScopeFactory` to create a scope, gets `AppDbContext`, and runs `ExecuteUpdateAsync(...SetProperty(s => s.EndedAtUtc, ...))`.
- Why a port: the registry is a singleton and repositories are scoped. A port keeps the registry unit-testable with an in-memory fake store.

**3.4 Registry v2** (modify `LiveSessionRegistry`/`ILiveSessionRegistry`):

- **`JoinAsync(LiveSessionInfo, ParticipantIdentity, string connectionId) → SessionStateDto`**
  1. If the session id is in `_endedSessionIds` (in-memory tombstones), throw `NotFoundException("Session has ended")`. This closes the race between "DB lookup said active" and "the registry just ended it".
  2. If the user is in another session (connected or in grace), throw `BusinessRuleException`.
  3. Create the `LiveSession` lazily on the first successful join, from `LiveSessionInfo`. This is the D5 lazy rebuild.
  4. **The first participant becomes host.**
  5. A rejoin within grace keeps the original `JoinedAtUtc`. A fresh join gets a new `JoinedAtUtc`.
  6. The same connection joining again is idempotent.
  7. Bump `version`, then broadcast the state.
- **`DisconnectAsync(connId)`:** as in M2, and additionally re-broadcast the state (`isConnected` changed).
- **`LeaveAsync(Guid userId)`** (explicit):
  1. Remove immediately, with no grace.
  2. `ParticipantRemovedAsync(connIds, Left)`, so the user's other tabs navigate away.
  3. If the host left, hand over immediately.
  4. If the session is now empty, end it.
- **`TickAsync`:**
  1. Expire due graces.
  2. If the removed participant was host, hand over to the **oldest remaining participant by `JoinedAtUtc`, preferring one with ≥1 live connection**.
  3. If the session is empty, end it: remove it from `_sessions`, add a tombstone, queue `store.MarkEndedAsync`.
  4. Queue a state broadcast for changed sessions.
- **Queries:**
  - `GetCurrentSession(Guid userId) → (Guid SessionId, string JoinCode)?`
  - `int CountUsersInSessions()` (all participants, including those in grace)
  - `bool IsUserLive(Guid userId)` (used by M5 cleanup)
- **Never-joined sessions:** they never exist in the registry, so they never end. This matches the vision.

**3.5 Active-code lookup.**
- `ISessionRepository`/`SessionRepository`: add `GetActiveByJoinCodeAsync(code)` with `EndedAtUtc == null`.
- `SessionService.GetSessionByJoinCodeAsync` and `JoinSessionAsync` use it, so dead codes return 404 on REST.
- The create-time uniqueness loop keeps using `GetByJoinCodeAsync` (all sessions), because the unique index covers ended sessions too.
- Add `WorkDuration`/`BreakDuration` to what the hub needs; they are already in `SessionResultDto`.

**3.6 SessionHub rewrite** (`NotBook.APIs/Hubs/SessionHub.cs`):
- `[Authorize]` on the class.
- **`JoinSession(string joinCode)`:**
  1. `userId = Context.User.GetUserId()`.
  2. `user = authService.GetMeAsync(userId)`. This checks the user still exists, touches `LastSeen`, and supplies the display name.
  3. `session = sessionService.GetSessionByJoinCodeAsync(code)`; if null, throw `NotFoundException`.
  4. `Groups.AddToGroupAsync` **first**, then `registry.JoinAsync`. On an exception, `RemoveFromGroupAsync` and rethrow.
  5. Return the state.
- **`LeaveSession()`:** `registry.LeaveAsync(userId)`.
- **`OnDisconnectedAsync`:** `registry.DisconnectAsync`.
- **Remove `DebugDisconnect`.** The test page is obsolete once the hub requires a JWT; tests use `DisposeAsync`.

**3.7 Presence.**
- `NotBook.Application/Presence/IPresenceTracker.cs` and `PresenceTracker.cs` (singleton, own lock):
  - `Connect(Guid visitorId, string connId)` and `Disconnect(string connId)`.
  - `int OnlineCount` = number of visitors with at least one connection.
  - `bool TryTakeBroadcast(DateTimeOffset now, int inSessionCount, out PresenceCountsDto counts)` returns true only if the counts differ from the last broadcast **and** at least 5 s have passed since then.
- `NotBook.Application/Presence/IPresenceNotifier.cs` and `PresenceCountsDto(int Online, int InSession)`.
- `NotBook.APIs/Hubs/PresenceHub.cs` (anonymous):
  - `OnConnectedAsync` parses `visitorId` from `Context.GetHttpContext()!.Request.Query`. If it is not a Guid, abort the connection.
  - Then `tracker.Connect` and send `"CountsUpdated"` to the caller.
  - `OnDisconnectedAsync` calls `Disconnect`.
- `NotBook.APIs/Hubs/SignalRPresenceNotifier.cs`: `IHubContext<PresenceHub>.Clients.All`.
- `SessionTickerService`: after `registry.TickAsync`, call `tracker.TryTakeBroadcast(now, registry.CountUsersInSessions(), out c)`, then `presenceNotifier.CountsChangedAsync(c)`.

**3.8 Program.cs and REST.**
- `MapHub<PresenceHub>("/hubs/presence")`.
- SignalR `.AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))`.
- Register `ILiveSessionStore`, `IPresenceTracker`, `IPresenceNotifier`.
- Replace the hard-coded `"AllowTestPage"` CORS policy with a config-driven `Cors:AllowedOrigins` array (empty by default, which means CORS is not applied). The dev proxy makes CORS unnecessary; this keeps deployment options open.
- `SessionsController`: add `GET current` (`[Authorize]`), which returns 200 or 204 from `registry.GetCurrentSession`.

**3.9 Integration test harness** (`NotBook.Solution/NotBook.IntegrationTests/`):
- **`Infrastructure/NotBookApiFactory.cs`** (`WebApplicationFactory<Program>`):
  - Opens and holds a keep-alive `SqliteConnection` on `Data Source=file:nb-{Guid};Mode=Memory;Cache=Shared`.
  - Calls `builder.UseSetting("ConnectionStrings:DefaultConnection", cs)`. This works because of the lazy DbContext config from 1.9.
  - Environment stays **Development**, which gives auto-migrate, dev-login, and the dev JWT key.
  - In `ConfigureTestServices`:
    - Replace `IGoogleTokenValidator` with `FakeGoogleTokenValidator` (parses `"fake:{sub}:{email}:{name}"`, anything else throws `AuthenticationFailedException`).
    - Replace the keyed app clock: remove the keyed descriptor and `AddKeyedSingleton<TimeProvider>(AppClock.Key, Clock)`, where `Clock = new FakeTimeProvider(DateTimeOffset.UtcNow)`. **It must start at UtcNow**: the default start is the year 2000, and any real-clock comparisons would break.
- **`Infrastructure/TestClient.cs` helpers:**
  - `GuestLoginAsync`, `DevLoginAsync`, `CreateSessionAsync(token)`.
  - `ConnectSessionHubAsync(token, transport)`:
    - LongPolling: `HttpMessageHandlerFactory = _ => factory.Server.CreateHandler()`.
    - WebSockets: `SkipNegotiation = true`, `Transports = WebSockets`, `WebSocketFactory = (ctx, ct) => factory.Server.CreateWebSocketClient().ConnectAsync(ctx.Uri, ct)`. This path exercises the **query-string token**.
  - Add the client-side JSON enum converter.
- **`Infrastructure/HubEventRecorder.cs`:** registers `On<SessionStateDto>` and `On<SessionRemovalDto>` into a `Channel`, and provides `WaitForAsync(predicate, timeout = 5s)`. **No `Task.Delay` assertions anywhere.**
- **Tests (M3):**
  - Negotiating without a token throws `HttpRequestException` 401.
  - A WebSockets connection with the token can `JoinSession`.
  - User B joins, and A receives a state with 2 participants and host = A.
  - A disconnects, then `Clock.Advance(16s)` → B receives a state with 1 participant and host = B.
  - B calls `LeaveSession` → the DB row has `EndedAtUtc` set (query through a scope), and REST join on that code → 404.
  - Presence: connect 2 visitors (one with 2 connections) → `CountsUpdated.online == 2`. For throttled broadcasts, advance the clock 5 s.

### Verification (M3)

- `dotnet build` and `dotnet test` (unit + integration) are green.
- Update the unit tests from M2 to the v2 API.
- Add unit tests for: host = first joiner, handover after the host's grace (prefers a connected participant), explicit leave hands over immediately, last leave ends the session and calls the store fake, a tombstone blocks rejoin, and the presence throttle.

---

## M4: Timer engine, host powers, kick, cap

**Goal:**
- A server-authoritative timer that cycles Work and Break automatically.
- Host-only controls.
- Duration editing that applies from the next phase.
- Instant kick with rejoin allowed.
- A cap of 20 participants.

**New packages:** none. **DB:** none; the durations update the existing columns and `UpdatedByUserId`.

### Tasks

**4.1 Domain value objects.**
- `NotBook.Domain/Sessions/SessionDurations.cs`:
  - `record SessionDurations(int WorkMinutes, int BreakMinutes)` with `static bool TryCreate(int work, int brk, out SessionDurations? d, out string? error)`.
  - Rules, taken from the existing code: Work 25–480; Break 0–90; `Break <= Work / 5`.
  - This is the single source of these rules. `SessionService.CreateSessionAsync` uses it (on failure, throw `BusinessRuleException`); the DTO `[Range]` attributes stay for model-validation messages.
- `NotBook.Domain/Timers/TimerPhase.cs`: `enum { Work, Break }`.

**4.2 `SessionTimer`** (`NotBook.Domain/Timers/SessionTimer.cs`): an immutable sealed record with pure math, no I/O.
- **State:** `Phase`, `IsRunning`, `PhaseDuration`, `PhaseEndsAtUtc` (set when running), `RemainingWhenPaused` (set when paused).
- **Operations:**
  - `static Initial(SessionDurations)`: Work, paused, remaining = full Work duration.
  - `Start(now)`: if paused, set `EndsAt = now + remaining`. If already running, return itself unchanged (no-op).
  - `Pause(now)`: `remaining = max(0, EndsAt - now)`. No-op if already paused.
  - `Skip(now, durations)`: switch to the other phase with its full duration and keep the running/paused state.
  - `Reset(durations)`: returns `Initial(durations)`.
  - `Advance(now, durations) → (SessionTimer next, IReadOnlyList<CompletedPhase> completed)`. While running and `EndsAt <= now`, record `CompletedPhase(Phase, PhaseDuration, EndsAt)` and start the next phase **at the previous `EndsAt`**. The next phase uses the current durations. The loop handles late ticks with several flips and never drifts. A zero-length Break flips through in the same loop; it terminates because Work is at least 25 min.
  - `ApplyDurations(old, new)`: returns itself unchanged, so the change takes effect at the next phase. Exception: when the timer is **pristine** (paused, remaining equals the full current-phase duration), apply the new duration immediately so a not-yet-started timer shows the new value.
  - `GetRemaining(now)`
- `CompletedPhase` record lives in the same folder.

**4.3 Registry timer integration.**
- `LiveSession` gains `SessionDurations Durations` and `SessionTimer Timer`, initialised with `Initial` on the lazy create. That is D5: after a restart the timer is paused at the start of Work.
- `TickAsync` calls `Timer.Advance(now, Durations)` per session. If any phase completed, bump the version and broadcast. The completed list is kept for M5.
- Add `TimerSnapshotDto` to `SessionStateDto.Timer`, using `phase`, `isRunning`, `phaseEndsAtUtc`, `remainingWhenPausedMs`, `phaseDurationMs`, `serverNowUtc = now`.

**4.4 Host commands** (registry):
- `StartAsync(userId)`, `PauseAsync(userId)`, `SkipAsync(userId)`, `ResetAsync(userId)`, `UpdateDurationsAsync(userId, work, brk)`, `KickAsync(hostUserId, targetUserId)`.
- Each one resolves the session through `_userSession[userId]`:
  - not in a session → `BusinessRuleException("You are not in a session")`
  - not the host → `ForbiddenException("Only the host can do that")`
- **`UpdateDurationsAsync`:** validate with `SessionDurations.TryCreate` (on failure, `BusinessRuleException`). Set `Durations`, apply `Timer.ApplyDurations`, queue `store.SaveDurationsAsync(sessionId, work, brk, updatedByUserId)`, and broadcast.
- **`KickAsync`:**
  - Target is self → `BusinessRuleException`. Target not in the session → `NotFoundException`.
  - Remove immediately, with no grace. Also remove the target's connection ids from `_connections` so their later disconnect is a no-op.
  - `ParticipantRemovedAsync(conns, Kicked)`, then broadcast.
  - The kicked user may call `JoinSession` again (rejoin allowed).
- **Cap in `JoinAsync`:** if the user is not already a participant and the count is 20 or more (including participants in grace), throw `BusinessRuleException("Session is full")`. A rejoin within grace is never blocked by the cap.

**4.5 Store.**
- `ILiveSessionStore.SaveDurationsAsync(Guid sessionId, int work, int brk, Guid updatedByUserId)`.
- `LiveSessionStore`: `ExecuteUpdateAsync` setting `WorkDuration`, `BreakDuration`, `UpdatedByUserId`.

**4.6 Hub methods.**
- `SessionHub`: `StartTimer`, `PauseTimer`, `SkipPhase`, `ResetTimer`, `UpdateDurations(int workMinutes, int breakMinutes)`, `KickParticipant(Guid userId)`. Each is a one-liner calling the registry with `Context.User.GetUserId()`.

### Verification (M4)

- **Unit tests:**
  - `NotBook.UnitTests/Domain/SessionTimerTests.cs`: start, pause, resume, skip, reset, advance with a single flip, multiple flips, no drift, zero break, next-phase durations, pristine apply, pause clamps at zero.
  - `SessionDurationsTests.cs`.
  - `LiveSessionRegistryHostTests.cs`: non-host commands throw Forbidden; the 21st joiner is rejected while a rejoin at the cap is accepted; kick (Forbidden for non-host, self-kick rejected, removal notified, rejoin allowed); duration edits persist through the fake store with `UpdatedBy`; `version` increases monotonically.
- **Integration:**
  - Host `StartTimer` → B receives `isRunning = true`.
  - B's `StartTimer` → `HubException` "Only the host…".
  - Host kicks B → B receives `RemovedFromSession(Kicked)`, then B rejoins successfully.
  - `Clock.Advance(25 min + 1 s)` → a state with `phase = Break`.
- `dotnet test` is green.

---

## M5: Focus stats and guest cleanup

**Goal:** persist one focus record per present user for each naturally completed Work phase, provide a totals endpoint, and run a daily job that deletes guests unseen for 30 days.

**New packages:** none.

**DB:** new table **FocusRecords**, migration `AddFocusRecords`:
- `Id`, `CreatedAt` (from `BaseEntity`), `UserId` (FK → Users, **Cascade**), `SessionId` (FK → Sessions, **Restrict**), `WorkMinutes` (int), `CompletedAtUtc` (DateTime).
- Index on `UserId` (created automatically for the FK).

### Tasks

**5.1 Entity and model.**
- `NotBook.Domain/Entities/FocusRecord.cs`.
- `User.FocusRecords` navigation property.
- `AppDbContext`: add `DbSet<FocusRecord>` and configure both FKs.
- `UpdatedByUserId` intentionally stays without an FK, so deleted guests leave a harmless dangling id.

**5.2 Migration.**
- Run from `NotBook.Solution/`: `dotnet ef migrations add AddFocusRecords -p NotBook.Infrastructure -s NotBook.APIs -o Data/Migrations`.
- Review the generated SQLite ops: it should be one CreateTable plus indexes, with no table rebuilds of Users or Sessions.

**5.3 Recording in the registry.**
- In `TickAsync`, for each `CompletedPhase` with `Phase == Work`: build a `FocusRecord(UserId, SessionId, WorkMinutes = (int)PhaseDuration.TotalMinutes, CompletedAtUtc = phase.EndedAtUtc)` for every participant with **at least one live connection**. Participants in grace do not count (D6). Guests are included.
- Queue `store.AddFocusRecordsAsync(records)`.
- A skipped Work phase does **not** record anything; only natural completion does.
- Add `ILiveSessionStore.AddFocusRecordsAsync(IReadOnlyList<FocusRecord>)` and implement it in `LiveSessionStore` (scope → `AddRange` + `SaveChanges`).

**5.4 Stats.**
- `NotBook.Application/IRepositories/IFocusRecordRepository.cs`: `GetTotalsAsync(userId) → (int count, int minutes)`, implemented in `NotBook.Infrastructure/Repository/FocusRecordRepository.cs` with `CountAsync` and `SumAsync(r => (int?)r.WorkMinutes) ?? 0`.
- `NotBook.Application/IServices/IStatsService.cs`, `NotBook.Application/Services/StatsService.cs`, `DTOs/StatsDto.cs`.
- `NotBook.APIs/Controllers/StatsController.cs`: `GET /api/stats/me` with `[Authorize(Policy = "Account")]`. Guests get 403, so stats are hidden from them.

**5.5 Guest cleanup.**
- `NotBook.Application/IServices/IGuestCleanupService.cs` and `Services/GuestCleanupService.cs`: `Task<int> CleanupAsync(CancellationToken)`.
  - `cutoff = appClock.UtcNow - 30 days` (from options `GuestCleanup:RetentionDays`, default 30).
  - Exclude `registry` live users (`IsUserLive`).
  - Call `userRepository.DeleteStaleGuestsAsync(cutoff, excludedIds)`.
- `IUserRepository.DeleteStaleGuestsAsync`:
  - In a transaction, select guest ids where `(LastSeenAtUtc ?? CreatedAt) < cutoff` and the id is not excluded.
  - `ExecuteDeleteAsync` the FocusRecords of those ids, then `ExecuteDeleteAsync` the Users.
  - Use explicit deletes rather than relying on cascade: `ExecuteDelete` bypasses EF cascade, and this keeps it correct on SQL Server later.
  - Guests never create sessions, so the `Sessions.CreatedByUserId` Restrict FK cannot be violated.
- `NotBook.APIs/BackgroundServices/GuestCleanupService.cs` (hosted; name it `GuestCleanupWorker` to avoid a clash):
  - Runs once shortly after startup, then every 24 h using `PeriodicTimer` on the app clock.
  - Creates a scope per run and logs the deleted count.
  - Wrapped in `try/catch` so it never dies.

### Verification (M5)

- `dotnet ef migrations has-pending-model-changes -p NotBook.Infrastructure -s NotBook.APIs` → no changes.
- Delete the dev DB, run the API, and confirm auto-migrate creates `FocusRecords`.
- **Unit:** the registry records only connected participants; records carry the correct `WorkMinutes` after a duration change (the old phase keeps its old length); skip records nothing.
- **Integration:**
  1. An account user and a guest join; the host starts the timer; `Clock.Advance(25 min + 1 s)`.
  2. Wait for the Break state.
  3. `GET /api/stats/me` for the account → `{1, 25}`. For the guest → 403. The DB holds 2 FocusRecords.
  4. Cleanup: seed a guest with `LastSeen` 31 days before `Clock` plus a FocusRecord, and a fresh guest. Resolve `IGuestCleanupService` in a scope and run it → only the stale guest and its record are gone.
- `dotnet test` is green.

---

## M6: Test hardening (the "tests" milestone)

**Goal:** complete the coverage checklist, remove flakiness, and make the suite the regression gate for M7 and M8.

### Tasks

**6.1 Gap audit.** Compare the existing tests with this checklist and add what is missing.

- **Domain:** every `SessionTimer` transition and edge case from 4.2; every `SessionDurations` boundary (24/25, 480/481, break 0, 90/91, the 20% rule).
- **Registry:**
  - join / multi-tab / grace start–cancel–expire
  - handover (host in grace keeps host; after expiry the oldest connected participant takes over, falling back to the oldest overall)
  - explicit leave
  - last-leave end plus tombstone
  - cap
  - kick matrix
  - host-command matrix
  - duration persistence
  - focus-recording rules
  - version monotonicity
  - `GetCurrentSession`, `CountUsersInSessions`, `IsUserLive`
- **PresenceTracker:** multi-tab counted once; throttle at 5 s; no broadcast when unchanged.
- **AuthService** (fake repos in `NotBook.UnitTests/Fakes/`):
  - guest name trimming and rejection
  - Google new account / existing account / guest upgrade in place / guest when the account already exists → switch with the guest untouched
  - dev-login is idempotent by name
  - `GetMe` for a missing user → `AuthenticationFailed`
  - `LastSeen` throttling
- **Integration:**
  - config endpoint
  - all three login types, including upgrade through `FakeGoogleTokenValidator` with a guest Bearer token
  - 401/403/200 matrix on create
  - join validation: lower-case code, unknown code 404, ended code 404
  - `/current` 200/204
  - hub: no token → 401; WebSockets with the query token; LongPolling with the header
  - full lifecycle: join, host handover, kick, rejoin, cap (21 clients)
  - timer and stats flow
  - guest cleanup
  - presence

**6.2 Flakiness rules.**
- No wall-clock sleeps. All waits go through `HubEventRecorder.WaitForAsync(..., 5s)`.
- Every hub client is disposed with `await using`.
- One factory per test class (`IClassFixture`), so each class gets its own in-memory DB and registry.
- Tests that advance the shared fake clock must not share a factory with tests that assume a fresh clock. Put them in their own classes.

**6.3 Repeat runs.** Run `dotnet test` 3 times in a row. It must be green every time. If a test is flaky, fix the synchronization; don't add retries.

**6.4 Coverage (optional).** The template's `coverlet.collector` supports `dotnet test --collect:"XPlat Code Coverage"`. It is informational, not a gate.

### Verification (M6)

`dotnet test E:/Projects/GitHup/NotBook/NotBook.Solution/NotBook.Solution.slnx` is green three times, with 0 build warnings.

---

## M7: Angular client (`client/` at repo root, next to `NotBook.Solution/`)

**Goal:** a full English UI running through the dev proxy, fully usable without Google through guest and dev-login.

### Prerequisite: Node.js is not installed on this machine

`node` and `npm` are missing; `winget` is available.

- **Task 7.0:** `winget install --id OpenJS.NodeJS.LTS -e --accept-source-agreements --accept-package-agreements`.
- Git Bash will not see the new PATH in the current shell. Use `export PATH="/c/Program Files/nodejs:$PATH"` per command, or call `"/c/Program Files/nodejs/npm.cmd"`.
- **If winget fails** (UAC/elevation): download the Node LTS **Windows x64 zip** from nodejs.org with `curl`, extract it to `$LOCALAPPDATA/nodejs`, and prepend that to PATH.
- **Verify:** `node -v` (≥ 22.12, matching the Angular CLI's engines requirement) and `npm -v`.

**New npm packages**
- `@angular/*` (latest, via CLI)
- `@angular/material` + `@angular/cdk`
- `@microsoft/signalr`
- dev: `@types/google.accounts` (optional, for GIS typings)

### Tasks

**7.1 Scaffold.**
- From the repo root: `npx -y @angular/cli@latest new client --routing --style=scss --ssr=false --skip-git --interactive=false`. Add `--ai-config=none` if the CLI version supports it.
- Accept the CLI defaults: standalone, signals, zoneless or not, file naming, and Vitest or Karma. Follow whatever the latest CLI generates; don't fight conventions.
- The CLI's `client/.gitignore` covers `node_modules`, `dist`, and `.angular`.
- Verify: `npx ng build` in `client/`.

**7.2 Material, SignalR, and proxy.**
- `npx ng add @angular/material --skip-confirmation`, picking any prebuilt theme. If `ng add` prompts in a way that can't be automated, fall back to `npm i @angular/material @angular/cdk` and add the theme SCSS by hand.
- `npm i @microsoft/signalr`.
- Create `client/proxy.conf.json`:
  - `/api` → `http://localhost:5055`
  - `/hubs` → `http://localhost:5055` with `"ws": true`
  - both with `secure: false`
- Wire it into `angular.json` under `serve.options.proxyConfig`.
- All client URLs are relative (`/api/...`, `/hubs/...`).
- Verify: run the API and `npx ng serve`, then `curl http://localhost:4200/api/auth/config` → JSON.

**7.3 Core layer** (`client/src/app/core/`):
- **`models.ts`:** TypeScript interfaces mirroring section 1 exactly.
- **`auth.service.ts`:**
  - Signals `token` and `user`, persisted in `localStorage` (`notbook.token`, `notbook.user`).
  - `loginGuest`, `loginDev`, `loginGoogle(idToken)` (sends Bearer if the current user is a guest, which makes it an upgrade), `logout`.
  - `isGuest`/`isAccount` computed signals.
  - At startup: decode `exp` from the JWT payload; if expired, log out; otherwise call `GET /api/auth/me` to validate, and log out on 401.
- **`auth.interceptor.ts`** (functional `HttpInterceptorFn`): adds the Bearer header for `/api/`; on 401, log out and go to `/login`.
- **`guards.ts`:** `authGuard` (logged in) and `accountGuard` (non-guest, otherwise redirect home with a snackbar).
- **`auth-config.service.ts`:** loads `/api/auth/config` once.
- **`visitor-id.ts`:** `localStorage['notbook.visitorId'] ??= crypto.randomUUID()`, with a fallback generator when `crypto.randomUUID` is unavailable (non-secure origin).
- **`presence.service.ts`:** connects to `/hubs/presence?visitorId=…` with automatic reconnect. Signals `online` and `inSession`. Started in `provideAppInitializer` so every visitor counts.
- **`session-hub.service.ts`:**
  - Connection built with `withUrl('/hubs/session', { accessTokenFactory: () => auth.token() })` and `withAutomaticReconnect()`.
  - Signal `state` (only accepts a higher `version`), plus `clockOffsetMs = serverNowUtc - Date.now()` updated on every snapshot.
  - Signal `now` refreshed every 250 ms while in a session.
  - Computed `remainingMs`: when running, `phaseEndsAtUtc - (now + offset)` clamped at 0; when paused, `remainingWhenPausedMs`.
  - Command methods that wrap `invoke`.
  - `onreconnected` → re-invoke `JoinSession(lastCode)`.
  - On `RemovedFromSession`: set a `removal` signal and clear `state`.
  - **On any identity change** (login switch or upgrade): stop and restart the connection, because the token is only read at connect time.
- **`app.config.ts`:** `provideHttpClient(withInterceptors([authInterceptor]))`, the router, the app initializer, and whatever animations provider the generated Material setup needs.

**7.4 Routes** (`client/src/app/app.routes.ts`):

| Route | Guard | Content |
|---|---|---|
| `/login` | none | login screen |
| `/` | none | home: dashboard counters; plus create/join if logged in, or a login CTA if not |
| `/create` | `accountGuard` | create session |
| `/join` | `authGuard` | join by code; accepts `?code=` |
| `/session/:code` | `authGuard` | session view |
| `/stats` | `accountGuard` | stats |

Plus an app shell: a toolbar with the app name, the user name with a "Guest" chip, a Stats link (accounts only), and Logout.

**7.5 Feature screens.** Pattern: `client/src/app/features/<name>/<name>.ts|html|scss`, standalone components using signals and Material. Representative files: `features/login/login.ts` and `features/session/session.ts`.

- **Login:**
  - Guest name form (1–32 chars).
  - A **Google button** rendered with Google Identity Services, only when `googleClientId` is set. The GIS script (`https://accounts.google.com/gsi/client`) is loaded dynamically. `google.accounts.id.initialize({ client_id, callback: r => auth.loginGoogle(r.credential) })` and `renderButton`.
  - A **Dev login** form, only when `devLoginEnabled`.
- **Home/dashboard:**
  - Online and in-session counters from `PresenceService`.
  - Calls `GET /api/sessions/current`. If the user is still in a session (e.g. during grace), show a banner "You're in session ABC123" with [Rejoin] and [Leave]; Leave connects to the hub and invokes `LeaveSession`.
  - Guests see "Sign in with Google to keep your stats" (the upgrade path) when Google is configured.
- **Create session:** name, work minutes (25–480), break minutes (0–90, at most work/5), with client-side validators matching the server. `POST /api/sessions`, then navigate to `/session/{joinCode}`.
- **Join:** code input (upper-cased), `POST /api/sessions/join` to validate (show 404 inline), then navigate.
- **Session view:**
  - Big mm:ss countdown plus a `mat-progress-spinner` ring (`remainingMs / phaseDurationMs`).
  - Phase label (Work/Break), running/paused status, session name, and the join code with a copy button.
  - Participant list: names, a "Host" badge, a "reconnecting…" style when `!isConnected`, and "(you)".
  - **Host controls**, visible only when `hostUserId === me`:
    - Start/Pause toggle, Skip, Reset.
    - An "Edit durations" `MatDialog` (same validators; explains "applies from the next phase").
    - A Kick icon per participant (not for self), with a confirm step.
  - Leave button → `LeaveSession` → home.
  - A join error (`HubException` message) shows a snackbar and returns to `/join`.
  - **Kicked handling:** on `RemovedFromSession(Kicked)`, show the message "You were removed by the host" with a [Rejoin] button and a Home link. On `Left` (from another tab), go home.
- **Stats:** a card with completed Work phases and total focus time (formatted as h:mm).

**7.6 Tests and build.**
- Keep or adjust the generated `app.spec` so the CLI's test command passes, if it can run headless in this environment. Don't block the milestone on browser-based test runners.
- Optionally add 1–2 pure unit tests, e.g. the remaining-time computation and the version gate.

### Verification (M7)

1. `npx ng build` succeeds.
2. With the API and `ng serve` both running, proxy smoke checks through `curl`:
   - `http://localhost:4200/api/auth/config`
   - `POST /api/auth/guest` through the proxy
   - `curl -i http://localhost:4200/hubs/presence/negotiate?negotiateVersion=1 -X POST` → 200
3. If a browser-automation tool is available, drive the checklist below. Otherwise record it in the README for the user.
   - Two browser profiles (normal + incognito): the dev-login user creates a session and the guest joins it by code.
   - Both see each other; the host badge is shown; both dashboards show online 2, in-session 2.
   - Host Start → both count down in sync. Pause, Skip, and Reset are reflected on both.
   - Edit durations works.
   - Kick guest → the guest sees the kicked message → Rejoin works.
   - Close the host tab → after about 15 s the guest becomes host.
   - Guest Leave → the session ends; joining with that code → "invalid code".

---

## M8: Final verification and handover

### Tasks

**8.1 Clean-slate backend.**
- Delete `bin`/`obj` if needed.
- `dotnet build` (0 warnings), then `dotnet test` (all green).
- `dotnet ef migrations has-pending-model-changes` → none.
- Delete the dev `NotBook.db*`, start the API, and confirm it auto-migrates and starts cleanly with no ticker or cleanup exceptions in the log.

**8.2 Frontend.**
- `npx ng build` (production config) succeeds with no errors. Budget warnings are acceptable; note them if any.

**8.3 Manual end-to-end smoke** (as in M7), plus:
- `GET /api/stats/me` for the dev account after a completed Work phase. A natural completion takes 25 minutes; if that is impractical, rely on the M5 integration test and state that in the handover notes.
- Guest upgrade path: blocked on the Google Client ID. Verify it through the integration test with the fake validator.

**8.4 Docs.**
- **`README.md` at repo root:**
  - Prerequisites (.NET 10 SDK, Node LTS).
  - Run steps: API with the http profile; `cd client && npm install && npx ng serve`; open http://localhost:4200.
  - Test command.
  - **Google setup placeholder:**
    1. Google Cloud Console → Credentials → OAuth 2.0 Client ID (Web).
    2. Authorized JavaScript origins: `http://localhost:4200` (plus the prod origin).
    3. Set `Authentication:Google:ClientId` via user-secrets (`dotnet user-secrets set "Authentication:Google:ClientId" "<id>" --project NotBook.Solution/NotBook.APIs`) or appsettings. No Angular rebuild is needed because the client reads `/api/auth/config`.
  - Production notes: set `Jwt:SigningKey` via an env var (`Jwt__SigningKey`); set CORS origins if hosting the SPA on another origin; the SQL Server switch needs a new migration baseline (Phase 3 decision).
  - The old `NotBook Front-End/Index.HTML` test page is obsolete now that the hub requires a JWT.
- **`NotBook.APIs/NotBook.APIs.http`:** final set of requests, including stats and current.

**8.5 Consistency sweep.**
- No leftover references to `SessionConnectionManager`, `DebugDisconnect`, `"Error"` hub events, the `CreatedByUserId` DTO field, or `InvalidOperationException` mapping.
- `EnableDetailedErrors` is dev-only.
- No `Console.WriteLine`.
- Do not commit; the user commits.

**8.6 Update the planning file** `C:\Users\Sharaf\.claude\plans\i-want-to-plan-crispy-eich.md` with a short "Phase 6 done" section listing any open items: the Google Client ID, and whatever was decided below.

### Verification (M8)

All commands from 8.1 and 8.2 pass. The README instructions work from a clean clone, confirmed by following them literally.

---

## Risks and open decisions (the implementing agent decides these)

1. **Node is missing, and winget may need elevation.** Use the portable-zip fallback (7.0). If neither works, M7 cannot run; the backend milestones don't depend on it.
2. **Framework code picking up a DI `TimeProvider`.** This is why the app clock is keyed (1.8). If the agent finds the keyed plumbing awkward, the alternative is registering a plain fake `TimeProvider` in tests. Only do that after confirming SignalR keep-alive and auth are unaffected, because the risk is connection timeouts after large `Advance` calls.
3. **Tests created before M6** (rule 0.7). This is intentional so every milestone has a headless verification step. M6 is still the hardening and coverage pass.
4. **Explicit Leave is immediate** (no grace). The host leaving hands over immediately, and the last person leaving ends the session at once. It is consistent with "grace only covers accidental disconnects". Alternative: Leave also waits for grace. Decided: immediate.
5. **Handover target: oldest remaining participant, preferring one who is connected.** A participant currently in grace only becomes host if nobody is connected. This refines "oldest remaining participant" without contradicting it.
6. **Host = first joiner, not the session creator.** Normally the creator joins first because the UI navigates straight in. Keep that rule; the creator does not reclaim host later.
7. **Pristine duration edits apply immediately.** "Applies next phase" otherwise feels broken before Start. If this seems like scope creep, drop the pristine rule; it's one branch plus one test.
8. **Skip never records focus**, and neither does Reset. Only natural Work completion counts.
9. **Sessions stranded by a server restart never end** unless someone rejoins and then leaves. This follows from D5's "DB untouched", and it is the same as never-joined sessions. It is acceptable for the MVP; a startup sweep could be added later.
10. **The 25-minute Work minimum** makes manual verification of auto-cycling and stats slow. Skip covers phase flips, and the fake-clock integration tests cover completion and stats. Don't add a dev time-scale hack unless it's really needed.
11. **Snapshot ordering.** Concurrent sends can reorder messages; the `version` field plus client-side gating handles it. The server builds snapshots under the lock, so versions are consistent.
12. **Presence counts can be inflated** by clients sending random visitor ids. This is accepted for the MVP; rate limiting is out of scope.
13. **Security trade-offs.**
    - The JWT in the query string can appear in server logs (standard SignalR practice).
    - The dev signing key is committed in `appsettings.Development.json`, and production fails fast without a real key.
    - JWTs in `localStorage` were decided in D3.
14. **Guest upgrade while in a live session.** Upgrading in place keeps the same userId, so nothing changes. Switching to an *existing* Google account changes the userId, and the guest's live membership stays under the old id until grace or leave. Mitigation: the UI offers upgrade only outside sessions (home/stats), and `SessionHubService` restarts on identity change.
15. **Valid token but deleted user** (DB reset or guest cleanup). `/me` and hub join return 401 or `HubException`, and the client logs out. Guest tokens last 7 days and cleanup waits 30, so in practice this only happens after a dev DB reset.
16. **Integration-test DB isolation.** Use a unique shared-cache in-memory SQLite database per factory, held open by a keep-alive connection. If `UseSetting` does not reach the lazy DbContext config in some edge case, fall back to removing `DbContextOptions<AppDbContext>` and `IDbContextOptionsConfiguration<AppDbContext>` in `ConfigureTestServices` and re-adding the context.
17. **Angular "latest" specifics** (zoneless default, file-naming style, Vitest vs Karma, whether Material needs an animations provider). Follow what the CLI generates; the plan's structure is convention-neutral.
18. **Production hosting of the SPA is undecided.** Nothing here blocks either option: same-origin static hosting from the API (`UseStaticFiles` + `MapFallbackToFile`) or a separate host with `Cors:AllowedOrigins`. Don't build either now.
19. **`BaseEntity.CreatedAt` uses `DateTime.UtcNow`**, not the app clock. Cleanup uses `LastSeenAtUtc ?? CreatedAt`, and tests seed both explicitly, so this is harmless.
20. **Tombstone set growth.** It holds one Guid per ended session in memory: negligible, and reset on restart, where the DB `EndedAtUtc` filter takes over.
21. **HTTPS redirection is disabled in Development** (1.9) so the Vite proxy's plain-http requests aren't redirected to :7000. VS F5 with the `https` profile still works directly.

---

### Critical files for implementation

- `E:\Projects\GitHup\NotBook\NotBook.Solution\NotBook.APIs\Program.cs`
- `E:\Projects\GitHup\NotBook\NotBook.Solution\NotBook.APIs\Hubs\SessionHub.cs`, which is rewritten; `SessionConnectionManager.cs` in the same folder is deleted in M2.
- `E:\Projects\GitHup\NotBook\NotBook.Solution\NotBook.Application\Services\SessionService.cs` (plus the new `NotBook.Application\Sessions\LiveSessionRegistry.cs`)
- `E:\Projects\GitHup\NotBook\NotBook.Solution\NotBook.Infrastructure\Data\AppDbContext.cs` (plus the `Data\Migrations\` folder, where M5 adds `AddFocusRecords`)
- `E:\Projects\GitHup\NotBook\NotBook.Solution\NotBook.APIs\ErrorHandling\GlobalExceptionHandler.cs`
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Subject, firstValueFrom } from 'rxjs';
import { AuthResultDto, UserDto } from './models';

// Why the access token lives only in memory: the long-lived credential is the refresh
// token, which sits in an HttpOnly cookie that JavaScript (and so any XSS) can't read.
// The 15-minute access token is re-obtained from that cookie on page load (restore()),
// shortly before it expires (scheduled), and on any 401 (auth.interceptor).
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);

  private readonly accessToken = signal<string | null>(null);
  private readonly expiresAt = signal(0);
  readonly user = signal<UserDto | null>(null);

  readonly isLoggedIn = computed(() => this.user() !== null);
  readonly isGuest = computed(() => this.user()?.isGuest ?? false);
  readonly isAccount = computed(() => this.isLoggedIn() && !this.isGuest());
  readonly isAdmin = computed(() => this.user()?.role === 'Admin');
  readonly isVerified = computed(() => this.isAccount() && (this.user()?.emailConfirmed ?? false));

  // Fires when a signed-in session can no longer be renewed (refresh token expired,
  // revoked, or "log out everywhere" from another device). The shell reacts.
  readonly sessionExpired$ = new Subject<void>();

  private refreshInFlight: Promise<boolean> | null = null;
  private refreshTimer: ReturnType<typeof setTimeout> | null = null;
  private readonly channel = typeof BroadcastChannel !== 'undefined' ? new BroadcastChannel('notbook-auth') : null;

  constructor() {
    // Keep tabs consistent: signing in/out in one tab updates the others.
    this.channel?.addEventListener('message', (event: MessageEvent<string>) => {
      if (event.data === 'logout' && this.isLoggedIn()) {
        this.clear();
        this.sessionExpired$.next();
      } else if (event.data === 'login') {
        void this.refresh();
      }
    });
  }

  token(): string | null {
    return this.accessToken();
  }

  // On startup: silently turn the refresh cookie (if any) back into a session.
  async restore(): Promise<void> {
    await this.refresh();
  }

  // A token that's good for at least the next 30s, refreshing first if needed.
  async getValidToken(): Promise<string | null> {
    if (this.accessToken() && this.expiresAt() - Date.now() > 30_000) {
      return this.accessToken();
    }
    return (await this.refresh()) ? this.accessToken() : null;
  }

  // Single-flight: concurrent callers (several 401s at once, a SignalR reconnect...)
  // share one /refresh request instead of racing each other's cookie rotation.
  refresh(): Promise<boolean> {
    this.refreshInFlight ??= this.doRefresh().finally(() => (this.refreshInFlight = null));
    return this.refreshInFlight;
  }

  async login(email: string, password: string): Promise<void> {
    this.apply(await firstValueFrom(this.http.post<AuthResultDto>('/api/auth/login', { email, password })), true);
  }

  async register(email: string, password: string, displayName: string): Promise<void> {
    this.apply(await firstValueFrom(this.http.post<AuthResultDto>('/api/auth/register', { email, password, displayName })), true);
  }

  async loginGuest(displayName: string): Promise<void> {
    this.apply(await firstValueFrom(this.http.post<AuthResultDto>('/api/auth/guest', { displayName })), true);
  }

  async loginDev(displayName: string): Promise<void> {
    this.apply(await firstValueFrom(this.http.post<AuthResultDto>('/api/auth/dev-login', { displayName })), true);
  }

  // A signed-in guest's token is attached by the interceptor, which the server reads
  // as "upgrade this guest" rather than "create a new account".
  async loginGoogle(idToken: string): Promise<void> {
    this.apply(await firstValueFrom(this.http.post<AuthResultDto>('/api/auth/google', { idToken })), true);
  }

  async changePassword(currentPassword: string, newPassword: string): Promise<void> {
    this.apply(
      await firstValueFrom(this.http.post<AuthResultDto>('/api/auth/change-password', { currentPassword, newPassword })),
      false
    );
  }

  forgotPassword(email: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/auth/forgot-password', { email }));
  }

  resetPassword(email: string, token: string, newPassword: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/auth/reset-password', { email, token, newPassword }));
  }

  async confirmEmail(userId: string, token: string): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/confirm-email', { userId, token }));
    // The email_verified claim lives in the access token; get a fresh one.
    if (this.isLoggedIn()) await this.refresh();
  }

  resendConfirmation(): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/auth/resend-confirmation', {}));
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post('/api/auth/logout', {}));
    } catch {
      // Signing out locally must work even if the server is unreachable.
    }
    this.clear();
    this.channel?.postMessage('logout');
  }

  async logoutEverywhere(): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/logout-all', {}));
    this.clear();
    this.channel?.postMessage('logout');
  }

  // For the interceptor: a 401 that refreshing couldn't fix.
  handleUnrecoverable401(): void {
    if (!this.isLoggedIn()) return;
    this.clear();
    this.sessionExpired$.next();
  }

  private async doRefresh(): Promise<boolean> {
    for (let attempt = 0; attempt < 2; attempt++) {
      try {
        this.apply(await firstValueFrom(this.http.post<AuthResultDto>('/api/auth/refresh', {})), false);
        return true;
      } catch (err) {
        // Another tab rotated the cookie a moment ago; the browser now holds the new
        // one, so a short pause and one retry succeeds.
        const code = err instanceof HttpErrorResponse ? (err.error as { code?: string } | null)?.code : undefined;
        if (code === 'refresh_rotated' && attempt === 0) {
          await new Promise((resolve) => setTimeout(resolve, 400));
          continue;
        }

        const wasLoggedIn = this.isLoggedIn();
        this.clear();
        // Only a genuine expiry is worth telling the user about — not "never signed in".
        if (wasLoggedIn && err instanceof HttpErrorResponse && err.status === 401) {
          this.sessionExpired$.next();
        }
        return false;
      }
    }
    return false;
  }

  private apply(result: AuthResultDto, announce: boolean): void {
    this.accessToken.set(result.token);
    this.expiresAt.set(new Date(result.expiresAtUtc).getTime());
    this.user.set(result.user);
    this.scheduleRefresh();
    if (announce) this.channel?.postMessage('login');
  }

  private clear(): void {
    this.accessToken.set(null);
    this.expiresAt.set(0);
    this.user.set(null);
    if (this.refreshTimer) clearTimeout(this.refreshTimer);
    this.refreshTimer = null;
  }

  // Renew a minute before expiry so requests rarely hit a 401 at all.
  private scheduleRefresh(): void {
    if (this.refreshTimer) clearTimeout(this.refreshTimer);
    const delay = Math.max(5_000, this.expiresAt() - Date.now() - 60_000);
    this.refreshTimer = setTimeout(() => void this.refresh(), delay);
  }
}

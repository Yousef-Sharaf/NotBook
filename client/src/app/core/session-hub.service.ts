import { Injectable, computed, signal } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { AuthService } from './auth.service';
import { SessionRemovalDto, SessionStateDto } from './models';

@Injectable({ providedIn: 'root' })
export class SessionHubService {
  readonly state = signal<SessionStateDto | null>(null);
  readonly removal = signal<SessionRemovalDto | null>(null);

  // Ticks every 250ms while connected, purely to give `remainingMs` something to
  // recompute against — the server is never asked for this, the client counts down
  // locally between snapshots.
  private readonly now = signal(Date.now());

  private connection: signalR.HubConnection | null = null;
  private clockOffsetMs = 0; // localClockMs - serverClockMs, from the latest snapshot
  private lastJoinCode: string | null = null;
  private nowTimer: ReturnType<typeof setInterval> | null = null;

  readonly remainingMs = computed(() => {
    const s = this.state();
    if (!s) return 0;

    if (s.timer.isRunning && s.timer.phaseEndsAtUtc) {
      const endsAtServerMs = new Date(s.timer.phaseEndsAtUtc).getTime();
      const endsAtLocalMs = endsAtServerMs + this.clockOffsetMs;
      return Math.max(0, endsAtLocalMs - this.now());
    }

    return s.timer.remainingWhenPausedMs;
  });

  constructor(private readonly auth: AuthService) {}

  // The token is only read once, at connect time — call this again after any
  // identity change (a fresh login, a guest-to-account upgrade) so a stale token
  // isn't reused for the lifetime of the tab.
  async restart(): Promise<void> {
    this.stopClock();
    this.lastJoinCode = null;
    this.state.set(null);
    if (this.connection) {
      await this.connection.stop();
      this.connection = null;
    }
  }

  async joinSession(joinCode: string): Promise<SessionStateDto> {
    const connection = this.ensureConnection();
    if (connection.state === signalR.HubConnectionState.Disconnected) {
      await connection.start();
    }

    this.lastJoinCode = joinCode;
    const state = await connection.invoke<SessionStateDto>('JoinSession', joinCode);
    this.applyState(state);
    this.startClock();
    return state;
  }

  async leaveSession(): Promise<void> {
    this.lastJoinCode = null;
    this.stopClock();
    this.state.set(null);

    if (this.connection) {
      try {
        await this.connection.invoke('LeaveSession');
      } catch {
        // Already gone server-side (e.g. kicked moments earlier) — nothing left to do.
      }
    }
  }

  startTimer(): Promise<SessionStateDto> {
    return this.invokeStateCommand('StartTimer');
  }

  pauseTimer(): Promise<SessionStateDto> {
    return this.invokeStateCommand('PauseTimer');
  }

  skipPhase(): Promise<SessionStateDto> {
    return this.invokeStateCommand('SkipPhase');
  }

  resetTimer(): Promise<SessionStateDto> {
    return this.invokeStateCommand('ResetTimer');
  }

  updateDurations(workMinutes: number, breakMinutes: number): Promise<SessionStateDto> {
    return this.invokeStateCommand('UpdateDurations', workMinutes, breakMinutes);
  }

  async kick(userId: string): Promise<void> {
    if (!this.connection) return;
    await this.connection.invoke('KickParticipant', userId);
  }

  clearRemoval(): void {
    this.removal.set(null);
  }

  private ensureConnection(): signalR.HubConnection {
    if (this.connection) return this.connection;

    const connection = new signalR.HubConnectionBuilder()
      // Called on every (re)connect: always hand SignalR a token that isn't about to
      // expire, refreshing from the cookie first if needed.
      .withUrl('/hubs/session', { accessTokenFactory: async () => (await this.auth.getValidToken()) ?? '' })
      .withAutomaticReconnect()
      .build();

    connection.on('SessionState', (state: SessionStateDto) => this.applyState(state));

    connection.on('RemovedFromSession', (removal: SessionRemovalDto) => {
      this.removal.set(removal);
      this.state.set(null);
      this.stopClock();
    });

    connection.onreconnected(async () => {
      if (!this.lastJoinCode) return;
      try {
        const state = await connection.invoke<SessionStateDto>('JoinSession', this.lastJoinCode);
        this.applyState(state);
      } catch {
        // The session may have ended while we were disconnected. There's no state
        // to show; the session view's own "not in a session" fallback takes over.
        this.state.set(null);
        this.stopClock();
      }
    });

    this.connection = connection;
    return connection;
  }

  private async invokeStateCommand(method: string, ...args: unknown[]): Promise<SessionStateDto> {
    if (!this.connection) throw new Error('Not connected to a session.');
    const state = await this.connection.invoke<SessionStateDto>(method, ...args);
    this.applyState(state);
    return state;
  }

  private applyState(state: SessionStateDto): void {
    const current = this.state();
    if (current && state.version <= current.version) return; // out-of-order delivery guard

    this.clockOffsetMs = Date.now() - new Date(state.timer.serverNowUtc).getTime();
    this.state.set(state);
  }

  private startClock(): void {
    if (this.nowTimer) return;
    this.nowTimer = setInterval(() => this.now.set(Date.now()), 250);
  }

  private stopClock(): void {
    if (this.nowTimer) {
      clearInterval(this.nowTimer);
      this.nowTimer = null;
    }
  }
}

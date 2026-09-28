import { ChangeDetectionStrategy, Component, OnDestroy, OnInit, computed, effect, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Title } from '@angular/platform-browser';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { SessionStateDto } from '../../core/models';
import { SessionHubService } from '../../core/session-hub.service';
import { ToastService } from '../../core/toast.service';
import { ConfirmService } from '../../shared/ui/confirm-dialog';
import { Skeleton } from '../../shared/ui/skeleton';
import { ErrorState } from '../../shared/ui/states';
import { EditDurationsDialog, EditDurationsData, EditDurationsResult } from './edit-durations-dialog';

type HostAction = 'toggle' | 'skip' | 'reset' | 'durations';

const RING_RADIUS = 104;
const RING_CIRCUMFERENCE = 2 * Math.PI * RING_RADIUS;

@Component({
  selector: 'nb-session',
  imports: [RouterLink, MatButtonModule, MatIconModule, MatTooltipModule, Skeleton, ErrorState],
  templateUrl: './session.html',
  styleUrl: './session.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class Session implements OnInit, OnDestroy {
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);
  protected readonly hub = inject(SessionHubService);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmService);
  private readonly dialog = inject(MatDialog);
  private readonly title = inject(Title);
  private readonly originalTitle = this.title.getTitle();

  // Route param (withComponentInputBinding).
  readonly code = input.required<string>();

  protected readonly joining = signal(true);
  protected readonly joinError = signal<string | null>(null);
  protected readonly pending = signal<HostAction | null>(null);
  protected readonly copied = signal<'code' | 'link' | null>(null);
  protected readonly announcement = signal('');

  protected readonly ringCircumference = RING_CIRCUMFERENCE;
  protected readonly ringRadius = RING_RADIUS;

  protected readonly myUserId = computed(() => this.auth.user()?.id ?? '');
  protected readonly isHost = computed(() => this.hub.state()?.hostUserId === this.myUserId());
  protected readonly remainingLabel = computed(() => formatMs(this.hub.remainingMs()));
  protected readonly connectedCount = computed(() => this.hub.state()?.participants.filter((p) => p.isConnected).length ?? 0);

  protected readonly progress = computed(() => {
    const state = this.hub.state();
    if (!state || state.timer.phaseDurationMs === 0) return 0;
    const elapsed = state.timer.phaseDurationMs - this.hub.remainingMs();
    return Math.min(1, Math.max(0, elapsed / state.timer.phaseDurationMs));
  });
  protected readonly ringOffset = computed(() => RING_CIRCUMFERENCE * (1 - this.progress()));

  private lastPhase: string | null = null;

  constructor() {
    // A "Left" removal means this same identity left from another tab — just follow
    // along. "Kicked" is handled in the template (it offers Rejoin / Home).
    effect(() => {
      if (this.hub.removal()?.reason === 'Left') {
        this.hub.clearRemoval();
        void this.router.navigateByUrl('/');
      }
    });

    // Screen readers hear phase changes, not a ticking clock.
    effect(() => {
      const state = this.hub.state();
      if (!state) return;
      const key = `${state.timer.phase}:${state.timer.isRunning}`;
      if (this.lastPhase !== null && key !== this.lastPhase) {
        this.announcement.set(
          state.timer.isRunning ? `${state.timer.phase} phase started.` : `Timer paused during ${state.timer.phase.toLowerCase()} phase.`
        );
      }
      this.lastPhase = key;
    });

    // Remaining time in the tab title, so it's visible from other tabs.
    effect(() => {
      const state = this.hub.state();
      this.title.setTitle(
        state ? `${this.remainingLabel()} · ${state.timer.phase}${state.timer.isRunning ? '' : ' (paused)'} · NotBook` : this.originalTitle
      );
    });
  }

  ngOnInit(): void {
    void this.attemptJoin();
  }

  ngOnDestroy(): void {
    this.title.setTitle(this.originalTitle);
  }

  protected async attemptJoin(): Promise<void> {
    this.joining.set(true);
    this.joinError.set(null);
    this.hub.clearRemoval();
    try {
      await this.hub.joinSession(this.code().trim().toUpperCase());
    } catch (err) {
      this.joinError.set(toApiError(err, "We couldn't join that session. It may have ended.").message);
    } finally {
      this.joining.set(false);
    }
  }

  protected async copy(kind: 'code' | 'link', state: SessionStateDto): Promise<void> {
    const text = kind === 'code' ? state.joinCode : `${location.origin}/join?code=${state.joinCode}`;
    try {
      await navigator.clipboard.writeText(text);
      this.copied.set(kind);
      this.toast.success(kind === 'code' ? 'Code copied.' : 'Invite link copied.');
      setTimeout(() => this.copied.set(null), 2000);
    } catch {
      this.toast.info(`Copy blocked by the browser. The code is ${state.joinCode}.`);
    }
  }

  protected async leave(): Promise<void> {
    const ok = await this.confirm.ask({
      title: 'Leave this session?',
      message: this.isHost()
        ? 'Hosting passes to the next participant. You can rejoin with the code while the session is running.'
        : 'You can rejoin with the code while the session is running.',
      confirmText: 'Leave',
      destructive: true
    });
    if (!ok) return;
    await this.hub.leaveSession();
    await this.router.navigateByUrl('/');
  }

  protected toggleStartPause(state: SessionStateDto): Promise<void> {
    return this.run('toggle', () => (state.timer.isRunning ? this.hub.pauseTimer() : this.hub.startTimer()));
  }

  protected skip(): Promise<void> {
    return this.run('skip', () => this.hub.skipPhase());
  }

  protected async reset(): Promise<void> {
    const ok = await this.confirm.ask({
      title: 'Reset the timer?',
      message: 'Everyone goes back to the start of a work phase, paused.',
      confirmText: 'Reset'
    });
    if (ok) await this.run('reset', () => this.hub.resetTimer());
  }

  protected async openEditDurations(state: SessionStateDto): Promise<void> {
    const ref = this.dialog.open<EditDurationsDialog, EditDurationsData, EditDurationsResult>(EditDurationsDialog, {
      data: { workMinutes: state.workMinutes, breakMinutes: state.breakMinutes },
      width: 'min(440px, calc(100vw - 32px))'
    });
    const result = await firstValueFrom(ref.afterClosed());
    if (!result) return;
    await this.run('durations', async () => {
      await this.hub.updateDurations(result.workMinutes, result.breakMinutes);
      this.toast.success('Durations updated.');
    });
  }

  protected async kick(userId: string, name: string): Promise<void> {
    const ok = await this.confirm.ask({
      title: `Remove ${name}?`,
      message: 'They leave immediately, but can rejoin with the code.',
      confirmText: 'Remove',
      destructive: true
    });
    if (!ok) return;
    try {
      await this.hub.kick(userId);
    } catch (err) {
      this.toast.fromError(err, "Couldn't remove that participant.");
    }
  }

  private async run(action: HostAction, fn: () => Promise<unknown>): Promise<void> {
    this.pending.set(action);
    try {
      await fn();
    } catch (err) {
      this.toast.fromError(err, "That didn't work. Please try again.");
    } finally {
      this.pending.set(null);
    }
  }
}

function formatMs(ms: number): string {
  const totalSeconds = Math.max(0, Math.ceil(ms / 1000));
  const hours = Math.floor(totalSeconds / 3600);
  const minutes = Math.floor((totalSeconds % 3600) / 60);
  const seconds = totalSeconds % 60;
  const mmss = `${minutes.toString().padStart(hours ? 2 : 1, '0')}:${seconds.toString().padStart(2, '0')}`;
  return hours ? `${hours}:${mmss}` : mmss;
}

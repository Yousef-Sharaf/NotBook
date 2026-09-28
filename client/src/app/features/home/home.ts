import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { Router, RouterLink } from '@angular/router';
import { toApiError } from '../../core/api-error';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { CurrentSessionDto, SessionListItemDto } from '../../core/models';
import { PresenceService } from '../../core/presence.service';
import { SessionHubService } from '../../core/session-hub.service';
import { ToastService } from '../../core/toast.service';
import { ConfirmService } from '../../shared/ui/confirm-dialog';
import { Skeleton } from '../../shared/ui/skeleton';
import { StatCard } from '../../shared/ui/stat-card';
import { EmptyState, ErrorState } from '../../shared/ui/states';

@Component({
  selector: 'nb-home',
  imports: [DatePipe, RouterLink, MatButtonModule, MatIconModule, Skeleton, StatCard, EmptyState, ErrorState],
  templateUrl: './home.html',
  styleUrl: './home.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class Home implements OnInit {
  protected readonly auth = inject(AuthService);
  protected readonly presence = inject(PresenceService);
  private readonly api = inject(ApiService);
  private readonly sessionHub = inject(SessionHubService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmService);

  protected readonly currentSession = signal<CurrentSessionDto | null>(null);

  protected readonly recent = signal<SessionListItemDto[] | null>(null);
  protected readonly recentError = signal<string | null>(null);

  ngOnInit(): void {
    if (!this.auth.isLoggedIn()) return;
    void this.loadCurrent();
    if (this.auth.isAccount()) void this.loadRecent();
  }

  protected async loadRecent(): Promise<void> {
    this.recent.set(null);
    this.recentError.set(null);
    try {
      const page = await this.api.mySessions({ pageSize: 5, sort: '-createdAt' });
      this.recent.set(page.items);
    } catch (err) {
      this.recentError.set(toApiError(err, "We couldn't load your sessions.").message);
    }
  }

  protected rejoin(): void {
    const current = this.currentSession();
    if (current) void this.router.navigate(['/session', current.joinCode]);
  }

  protected async leave(): Promise<void> {
    const ok = await this.confirm.ask({
      title: 'Leave this session?',
      message: 'You can rejoin later with the code while the session is still running.',
      confirmText: 'Leave',
      destructive: true
    });
    if (!ok) return;

    const current = this.currentSession();
    try {
      // leaveSession() needs a live hub connection to that session first.
      if (current) await this.sessionHub.joinSession(current.joinCode);
      await this.sessionHub.leaveSession();
      this.currentSession.set(null);
      this.toast.success('You left the session.');
    } catch (err) {
      this.toast.fromError(err, "Couldn't leave the session.");
    }
  }

  private async loadCurrent(): Promise<void> {
    try {
      this.currentSession.set(await this.api.currentSession());
    } catch {
      // Non-essential: the banner simply doesn't show.
      this.currentSession.set(null);
    }
  }
}

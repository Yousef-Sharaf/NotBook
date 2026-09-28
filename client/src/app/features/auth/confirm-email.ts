import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { AuthLayout } from './auth-layout';

type State = 'working' | 'done' | 'failed';

@Component({
  selector: 'nb-confirm-email',
  imports: [RouterLink, MatButtonModule, MatIconModule, MatProgressSpinnerModule, AuthLayout],
  template: `
    @switch (state()) {
      @case ('working') {
        <nb-auth-layout title="Confirming your email…">
          <div class="center" role="status" aria-live="polite">
            <mat-progress-spinner mode="indeterminate" diameter="40" style="margin: 0 auto" />
            <span class="nb-visually-hidden">Confirming your email address</span>
          </div>
        </nb-auth-layout>
      }
      @case ('done') {
        <nb-auth-layout title="Email confirmed">
          <div class="alert alert--success" role="status">
            <mat-icon aria-hidden="true">verified</mat-icon>
            <span>Thanks — your email is confirmed. You can now create sessions.</span>
          </div>
          <a mat-flat-button class="primary-action" [routerLink]="auth.isLoggedIn() ? '/create' : '/login'">
            {{ auth.isLoggedIn() ? 'Create a session' : 'Sign in' }}
          </a>
        </nb-auth-layout>
      }
      @case ('failed') {
        <nb-auth-layout title="Link didn't work">
          <div class="alert alert--error" role="alert">
            <mat-icon aria-hidden="true">link_off</mat-icon>
            <span>{{ error() }}</span>
          </div>
          <p class="nb-muted small">
            Links expire after 24 hours and only the newest one works. Sign in and request a fresh link from your account page.
          </p>
          <a mat-flat-button class="primary-action" [routerLink]="auth.isLoggedIn() ? '/account' : '/login'">
            {{ auth.isLoggedIn() ? 'Go to my account' : 'Sign in' }}
          </a>
        </nb-auth-layout>
      }
    }
  `,
  styleUrl: './auth-forms.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ConfirmEmail implements OnInit {
  protected readonly auth = inject(AuthService);
  private readonly params = inject(ActivatedRoute).snapshot.queryParamMap;

  protected readonly state = signal<State>('working');
  protected readonly error = signal('This confirmation link is invalid or has expired.');

  async ngOnInit(): Promise<void> {
    const userId = this.params.get('userId');
    const token = this.params.get('token');
    if (!userId || !token) {
      this.state.set('failed');
      return;
    }

    try {
      await this.auth.confirmEmail(userId, token);
      this.state.set('done');
    } catch (err) {
      this.error.set(toApiError(err, this.error()).message);
      this.state.set('failed');
    }
  }
}

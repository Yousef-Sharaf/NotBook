import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { BusyLabel } from '../../shared/ui/busy-label';
import { AuthLayout } from './auth-layout';
import { PASSWORD_RULES, matchesValidator, passwordPolicyValidator } from './password-rules';

@Component({
  selector: 'nb-reset-password',
  imports: [ReactiveFormsModule, RouterLink, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, AuthLayout, BusyLabel],
  template: `
    @if (!email || !token) {
      <nb-auth-layout title="Invalid reset link">
        <div class="alert alert--error" role="alert">
          <mat-icon aria-hidden="true">link_off</mat-icon>
          <span>This link is incomplete. Open the link from your email again, or request a new one.</span>
        </div>
        <a mat-flat-button routerLink="/forgot-password" class="primary-action">Request a new link</a>
      </nb-auth-layout>
    } @else if (done()) {
      <nb-auth-layout title="Password updated">
        <div class="alert alert--success" role="status">
          <mat-icon aria-hidden="true">check_circle</mat-icon>
          <span>Your password has been changed and you've been signed out of every device.</span>
        </div>
        <a mat-flat-button routerLink="/login" class="primary-action">Sign in</a>
      </nb-auth-layout>
    } @else {
      <nb-auth-layout title="Choose a new password" [subtitle]="'For ' + email">
        @if (error(); as message) {
          <div class="alert alert--error" role="alert">
            <mat-icon aria-hidden="true">error</mat-icon>
            <span>{{ message }}</span>
          </div>
        }
        <form [formGroup]="form" (ngSubmit)="submit()" novalidate class="form">
          <mat-form-field appearance="outline">
            <mat-label>New password</mat-label>
            <input matInput [type]="show() ? 'text' : 'password'" formControlName="password" autocomplete="new-password" aria-describedby="reset-rules" />
            <button mat-icon-button matSuffix type="button" (click)="show.set(!show())"
              [attr.aria-label]="show() ? 'Hide password' : 'Show password'" [attr.aria-pressed]="show()">
              <mat-icon>{{ show() ? 'visibility_off' : 'visibility' }}</mat-icon>
            </button>
            @if (form.controls.password.hasError('passwordPolicy') || form.controls.password.hasError('required')) {
              <mat-error>Your password doesn't meet the requirements below.</mat-error>
            }
          </mat-form-field>

          <ul id="reset-rules" class="rules" aria-label="Password requirements">
            @for (rule of ruleState(); track rule.key) {
              <li [class.met]="rule.met">
                <mat-icon aria-hidden="true">{{ rule.met ? 'check_circle' : 'radio_button_unchecked' }}</mat-icon>
                {{ rule.label }}
              </li>
            }
          </ul>

          <mat-form-field appearance="outline">
            <mat-label>Confirm new password</mat-label>
            <input matInput [type]="show() ? 'text' : 'password'" formControlName="confirm" autocomplete="new-password" />
            @if (form.controls.confirm.hasError('mismatch')) {
              <mat-error>Passwords don't match.</mat-error>
            }
          </mat-form-field>

          <button mat-flat-button type="submit" class="primary-action" [disabled]="busy()">
            <nb-busy-label [busy]="busy()" busyText="Saving…">Set new password</nb-busy-label>
          </button>
        </form>
        <div footer><a routerLink="/forgot-password">Request a new link</a></div>
      </nb-auth-layout>
    }
  `,
  styleUrl: './auth-forms.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ResetPassword {
  private readonly auth = inject(AuthService);
  private readonly params = inject(ActivatedRoute).snapshot.queryParamMap;

  protected readonly email = this.params.get('email');
  protected readonly token = this.params.get('token');

  protected readonly form = inject(FormBuilder).nonNullable.group({
    password: ['', [Validators.required, passwordPolicyValidator]],
    confirm: ['', [Validators.required, matchesValidator('password')]]
  });

  private readonly password = toSignal(this.form.controls.password.valueChanges, { initialValue: '' });
  protected readonly ruleState = computed(() => PASSWORD_RULES.map((r) => ({ ...r, met: r.test(this.password()) })));

  protected readonly show = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly done = signal(false);

  protected async submit(): Promise<void> {
    this.form.controls.confirm.updateValueAndValidity();
    this.form.markAllAsTouched();
    if (this.form.invalid || !this.email || !this.token) return;

    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.resetPassword(this.email, this.token, this.form.controls.password.value);
      this.done.set(true);
    } catch (err) {
      this.error.set(toApiError(err, 'Could not reset your password.').message);
    } finally {
      this.busy.set(false);
    }
  }
}

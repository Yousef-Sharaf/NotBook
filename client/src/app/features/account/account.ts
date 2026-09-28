import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { Router, RouterLink } from '@angular/router';
import { toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { SessionHubService } from '../../core/session-hub.service';
import { ToastService } from '../../core/toast.service';
import { BusyLabel } from '../../shared/ui/busy-label';
import { ConfirmService } from '../../shared/ui/confirm-dialog';
import { PageHeader } from '../../shared/ui/page-header';
import { PASSWORD_RULES, matchesValidator, passwordPolicyValidator } from '../auth/password-rules';

@Component({
  selector: 'nb-account',
  imports: [ReactiveFormsModule, RouterLink, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, BusyLabel, PageHeader],
  templateUrl: './account.html',
  styleUrl: './account.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class Account {
  protected readonly auth = inject(AuthService);
  private readonly sessionHub = inject(SessionHubService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmService);

  protected readonly resending = signal(false);
  protected readonly changing = signal(false);
  protected readonly signingOutAll = signal(false);
  protected readonly passwordError = signal<string | null>(null);
  protected readonly showPasswords = signal(false);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    currentPassword: ['', [Validators.required, Validators.maxLength(128)]],
    newPassword: ['', [Validators.required, passwordPolicyValidator]],
    confirm: ['', [Validators.required, matchesValidator('newPassword')]]
  });

  private readonly newPassword = toSignal(this.form.controls.newPassword.valueChanges, { initialValue: '' });
  protected readonly ruleState = computed(() => PASSWORD_RULES.map((r) => ({ ...r, met: r.test(this.newPassword()) })));

  protected async resend(): Promise<void> {
    this.resending.set(true);
    try {
      await this.auth.resendConfirmation();
      this.toast.success('Confirmation email sent. Check your inbox.');
    } catch (err) {
      this.toast.fromError(err);
    } finally {
      this.resending.set(false);
    }
  }

  protected async changePassword(): Promise<void> {
    this.form.controls.confirm.updateValueAndValidity();
    this.form.markAllAsTouched();
    if (this.form.invalid) return;

    this.changing.set(true);
    this.passwordError.set(null);
    const { currentPassword, newPassword } = this.form.getRawValue();
    try {
      await this.auth.changePassword(currentPassword, newPassword);
      this.form.reset();
      this.toast.success('Password changed. Other devices have been signed out.');
    } catch (err) {
      const apiError = toApiError(err, "Couldn't change your password.");
      if (apiError.code === 'wrong_password' || apiError.fieldErrors['currentPassword']) {
        this.form.controls.currentPassword.setErrors({ server: apiError.message });
      } else {
        this.passwordError.set(apiError.message);
      }
    } finally {
      this.changing.set(false);
    }
  }

  protected async logoutEverywhere(): Promise<void> {
    const ok = await this.confirm.ask({
      title: 'Sign out everywhere?',
      message: 'This signs you out on every device and browser, including this one.',
      confirmText: 'Sign out everywhere',
      destructive: true
    });
    if (!ok) return;

    this.signingOutAll.set(true);
    try {
      await this.sessionHub.restart();
      await this.auth.logoutEverywhere();
      this.toast.success('Signed out on all devices.');
      await this.router.navigateByUrl('/login');
    } catch (err) {
      this.toast.fromError(err);
    } finally {
      this.signingOutAll.set(false);
    }
  }
}

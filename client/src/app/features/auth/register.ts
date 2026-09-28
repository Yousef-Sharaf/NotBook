import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { toApiError } from '../../core/api-error';
import { AuthConfigService } from '../../core/auth-config.service';
import { AuthService } from '../../core/auth.service';
import { safeReturnUrl } from '../../core/navigation';
import { BusyLabel } from '../../shared/ui/busy-label';
import { AuthLayout } from './auth-layout';
import { GoogleButton } from './google-button';
import { PASSWORD_RULES, passwordPolicyValidator } from './password-rules';

@Component({
  selector: 'nb-register',
  imports: [ReactiveFormsModule, RouterLink, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, AuthLayout, BusyLabel, GoogleButton],
  templateUrl: './register.html',
  styleUrl: './auth-forms.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class Register {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly fb = inject(FormBuilder);
  protected readonly config = inject(AuthConfigService).config;

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly showPassword = signal(false);
  protected readonly registeredEmail = signal<string | null>(null);
  protected readonly rules = PASSWORD_RULES;

  // A signed-in guest registering keeps their identity and history (server upgrades in place).
  protected readonly isUpgrade = computed(() => this.auth.isGuest());

  protected readonly form = this.fb.nonNullable.group({
    displayName: [this.auth.user()?.displayName ?? '', [Validators.required, Validators.maxLength(32)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(254)]],
    password: ['', [Validators.required, passwordPolicyValidator]]
  });

  private readonly password = toSignal(this.form.controls.password.valueChanges, { initialValue: '' });
  protected readonly ruleState = computed(() => PASSWORD_RULES.map((r) => ({ ...r, met: r.test(this.password()) })));

  private readonly returnUrl = safeReturnUrl(this.route.snapshot.queryParamMap.get('returnUrl'));

  protected async submit(): Promise<void> {
    this.form.markAllAsTouched();
    if (this.form.invalid) return;

    const { displayName, email, password } = this.form.getRawValue();
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.register(email.trim(), password, displayName.trim());
      this.registeredEmail.set(email.trim());
    } catch (err) {
      const apiError = toApiError(err, 'Could not create your account.');
      if (apiError.code === 'email_taken') this.form.controls.email.setErrors({ taken: true });
      this.error.set(apiError.message);
    } finally {
      this.busy.set(false);
    }
  }

  protected async google(idToken: string): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.loginGoogle(idToken);
      await this.router.navigateByUrl(this.returnUrl);
    } catch (err) {
      this.error.set(toApiError(err, 'Google sign-in failed.').message);
    } finally {
      this.busy.set(false);
    }
  }

  protected continue(): Promise<boolean> {
    return this.router.navigateByUrl(this.returnUrl);
  }
}

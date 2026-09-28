import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';
import { MatExpansionModule } from '@angular/material/expansion';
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

type Busy = 'password' | 'guest' | 'dev' | 'google' | null;

@Component({
  selector: 'nb-login',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatDividerModule,
    MatExpansionModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    AuthLayout,
    BusyLabel,
    GoogleButton
  ],
  templateUrl: './login.html',
  styleUrl: './auth-forms.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class Login {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly fb = inject(FormBuilder);
  protected readonly config = inject(AuthConfigService).config;

  protected readonly busy = signal<Busy>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly showPassword = signal(false);

  protected readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email, Validators.maxLength(254)]],
    password: ['', [Validators.required, Validators.maxLength(128)]]
  });

  protected readonly guestName = this.fb.nonNullable.control('', [Validators.required, Validators.maxLength(32)]);
  protected readonly devName = this.fb.nonNullable.control('', [Validators.required, Validators.maxLength(32)]);

  private readonly returnUrl = safeReturnUrl(this.route.snapshot.queryParamMap.get('returnUrl'));

  protected submit(): Promise<void> {
    this.form.markAllAsTouched();
    if (this.form.invalid) return Promise.resolve();
    const { email, password } = this.form.getRawValue();
    return this.run('password', () => this.auth.login(email, password));
  }

  protected continueAsGuest(): Promise<void> {
    this.guestName.markAsTouched();
    if (this.guestName.invalid || !this.guestName.value.trim()) return Promise.resolve();
    return this.run('guest', () => this.auth.loginGuest(this.guestName.value.trim()));
  }

  protected devLogin(): Promise<void> {
    this.devName.markAsTouched();
    if (this.devName.invalid || !this.devName.value.trim()) return Promise.resolve();
    return this.run('dev', () => this.auth.loginDev(this.devName.value.trim()));
  }

  protected google(idToken: string): Promise<void> {
    return this.run('google', () => this.auth.loginGoogle(idToken));
  }

  private async run(kind: Busy, action: () => Promise<void>): Promise<void> {
    this.busy.set(kind);
    this.error.set(null);
    try {
      await action();
      await this.router.navigateByUrl(this.returnUrl);
    } catch (err) {
      this.error.set(toApiError(err, 'Sign-in failed. Please try again.').message);
    } finally {
      this.busy.set(null);
    }
  }
}

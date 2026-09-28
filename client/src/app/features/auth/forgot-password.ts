import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { RouterLink } from '@angular/router';
import { toApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { BusyLabel } from '../../shared/ui/busy-label';
import { AuthLayout } from './auth-layout';

@Component({
  selector: 'nb-forgot-password',
  imports: [ReactiveFormsModule, RouterLink, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, AuthLayout, BusyLabel],
  template: `
    <nb-auth-layout title="Reset your password" subtitle="Enter your account email and we'll send you a reset link.">
      @if (sentTo(); as email) {
        <div class="alert alert--success" role="status">
          <mat-icon aria-hidden="true">mark_email_read</mat-icon>
          <span>
            If an account exists for <strong>{{ email }}</strong>, a reset link is on its way. It expires in 1 hour.
          </span>
        </div>
        <p class="nb-muted small">Didn't get it? Check your spam folder, or try again in a minute.</p>
        <button mat-stroked-button type="button" class="primary-action" (click)="sentTo.set(null)">Send another link</button>
      } @else {
        @if (error(); as message) {
          <div class="alert alert--error" role="alert"><mat-icon aria-hidden="true">error</mat-icon><span>{{ message }}</span></div>
        }
        <form [formGroup]="form" (ngSubmit)="submit()" novalidate class="form">
          <mat-form-field appearance="outline">
            <mat-label>Email</mat-label>
            <input matInput type="email" formControlName="email" autocomplete="email" inputmode="email" />
            @if (form.controls.email.hasError('required')) {
              <mat-error>Enter your email.</mat-error>
            } @else if (form.controls.email.hasError('email')) {
              <mat-error>That doesn't look like an email address.</mat-error>
            }
          </mat-form-field>
          <button mat-flat-button type="submit" class="primary-action" [disabled]="busy()">
            <nb-busy-label [busy]="busy()" busyText="Sending…">Send reset link</nb-busy-label>
          </button>
        </form>
      }
      <div footer><a routerLink="/login">Back to sign in</a></div>
    </nb-auth-layout>
  `,
  styleUrl: './auth-forms.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ForgotPassword {
  private readonly auth = inject(AuthService);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email, Validators.maxLength(254)]]
  });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly sentTo = signal<string | null>(null);

  protected async submit(): Promise<void> {
    this.form.markAllAsTouched();
    if (this.form.invalid) return;
    const email = this.form.controls.email.value.trim();
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.forgotPassword(email);
      this.sentTo.set(email);
    } catch (err) {
      this.error.set(toApiError(err).message);
    } finally {
      this.busy.set(false);
    }
  }
}

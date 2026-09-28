import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { Router } from '@angular/router';
import { toApiError } from '../../core/api-error';
import { ApiService } from '../../core/api.service';
import { BusyLabel } from '../../shared/ui/busy-label';
import { PageHeader } from '../../shared/ui/page-header';

@Component({
  selector: 'nb-join-session',
  imports: [ReactiveFormsModule, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, BusyLabel, PageHeader],
  template: `
    <div class="page nb-appear">
      <nb-page-header title="Join a session" subtitle="Enter the code your host shared with you." />

      <form class="nb-card" (ngSubmit)="submit()" novalidate>
        <mat-form-field appearance="outline">
          <mat-label>Join code</mat-label>
          <mat-icon matPrefix aria-hidden="true">key</mat-icon>
          <input
            matInput
            [formControl]="joinCode"
            class="code-input"
            maxlength="12"
            autocomplete="off"
            autocapitalize="characters"
            spellcheck="false"
            (input)="upperCase()"
          />
          @if (joinCode.hasError('required')) {
            <mat-error>Enter the join code.</mat-error>
          } @else if (joinCode.hasError('pattern') || joinCode.hasError('minlength')) {
            <mat-error>Codes are 4–12 letters and numbers.</mat-error>
          } @else if (joinCode.hasError('server')) {
            <mat-error>{{ joinCode.getError('server') }}</mat-error>
          }
        </mat-form-field>

        <button mat-flat-button type="submit" class="submit" [disabled]="busy()">
          <nb-busy-label [busy]="busy()" busyText="Checking code…">Join session</nb-busy-label>
        </button>
      </form>
    </div>
  `,
  styles: `
    .page { max-width: 480px; margin-inline: auto; }
    .code-input { font-family: var(--nb-font-mono); font-size: var(--nb-text-xl); letter-spacing: 0.2em; text-transform: uppercase; }
    .submit { width: 100%; height: 48px; }
    mat-icon[matPrefix] { margin-inline: var(--nb-space-3) var(--nb-space-2); color: var(--nb-color-text-subtle); }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class JoinSession implements OnInit {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  // Bound from ?code= (withComponentInputBinding), e.g. a shared invite link.
  readonly code = input<string>();

  protected readonly busy = signal(false);
  protected readonly joinCode = inject(FormBuilder).nonNullable.control('', [
    Validators.required,
    Validators.minLength(4),
    Validators.maxLength(12),
    Validators.pattern(/^[A-Za-z0-9]+$/)
  ]);

  ngOnInit(): void {
    const fromLink = this.code();
    if (fromLink) this.joinCode.setValue(fromLink.trim().toUpperCase());
  }

  protected upperCase(): void {
    const value = this.joinCode.value;
    if (value !== value.toUpperCase()) this.joinCode.setValue(value.toUpperCase(), { emitEvent: false });
  }

  protected async submit(): Promise<void> {
    this.joinCode.setValue(this.joinCode.value.trim());
    this.joinCode.markAsTouched();
    if (this.joinCode.invalid) return;

    this.busy.set(true);
    try {
      // A REST pre-check only: it never adds anyone to the session. Actually joining
      // happens over the authenticated SessionHub, once we navigate there.
      await this.api.validateJoinCode(this.joinCode.value);
      await this.router.navigate(['/session', this.joinCode.value]);
    } catch (err) {
      const apiError = toApiError(err);
      const message = apiError.status === 404 ? "That code doesn't match an active session." : apiError.message;
      this.joinCode.setErrors({ server: message });
    } finally {
      this.busy.set(false);
    }
  }
}

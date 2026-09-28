import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { Router } from '@angular/router';
import { toApiError } from '../../core/api-error';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { ToastService } from '../../core/toast.service';
import { BusyLabel } from '../../shared/ui/busy-label';
import { breakRatioValidator } from '../../shared/session-validators';
import { PageHeader } from '../../shared/ui/page-header';

interface Preset {
  label: string;
  work: number;
  break: number;
}

@Component({
  selector: 'nb-create-session',
  imports: [ReactiveFormsModule, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, BusyLabel, PageHeader],
  templateUrl: './create-session.html',
  styleUrl: './create-session.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class CreateSession {
  protected readonly auth = inject(AuthService);
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);

  protected readonly presets: Preset[] = [
    { label: 'Classic', work: 25, break: 5 },
    { label: 'Deep work', work: 50, break: 10 },
    { label: 'Marathon', work: 90, break: 18 }
  ];

  protected readonly busy = signal(false);
  protected readonly resending = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly form = inject(FormBuilder).nonNullable.group(
    {
      name: ['', [Validators.maxLength(100)]],
      workDuration: [25, [Validators.required, Validators.min(25), Validators.max(480)]],
      breakDuration: [5, [Validators.required, Validators.min(0), Validators.max(90)]]
    },
    { validators: breakRatioValidator }
  );

  private readonly values = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });
  protected readonly maxBreak = computed(() => Math.min(90, Math.floor((Number(this.values().workDuration) || 0) / 5)));
  protected readonly activePreset = computed(() => {
    const v = this.values();
    return this.presets.find((p) => p.work === Number(v.workDuration) && p.break === Number(v.breakDuration))?.label ?? null;
  });

  protected applyPreset(preset: Preset): void {
    this.form.patchValue({ workDuration: preset.work, breakDuration: preset.break });
  }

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

  protected async submit(): Promise<void> {
    this.form.markAllAsTouched();
    if (this.form.invalid) return;

    this.busy.set(true);
    this.error.set(null);
    const { name, workDuration, breakDuration } = this.form.getRawValue();
    try {
      const result = await this.api.createSession({
        name: name.trim() || null,
        workDuration: Number(workDuration),
        breakDuration: Number(breakDuration)
      });
      this.toast.success(`Session created. Share code ${result.joinCode}.`);
      await this.router.navigate(['/session', result.joinCode]);
    } catch (err) {
      this.error.set(toApiError(err, "Couldn't create the session.").message);
    } finally {
      this.busy.set(false);
    }
  }
}

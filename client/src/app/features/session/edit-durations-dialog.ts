import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { breakRatioValidator } from '../../shared/session-validators';

export interface EditDurationsData {
  workMinutes: number;
  breakMinutes: number;
}

export type EditDurationsResult = EditDurationsData;

@Component({
  selector: 'nb-edit-durations-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule],
  template: `
    <h2 mat-dialog-title>Edit durations</h2>
    <form [formGroup]="form" (ngSubmit)="save()" novalidate>
      <mat-dialog-content>
        <p class="nb-muted hint">Applies from the next phase — or right away if the timer hasn't started.</p>
        <mat-form-field appearance="outline">
          <mat-label>Work (minutes)</mat-label>
          <input matInput type="number" inputmode="numeric" formControlName="workDuration" min="25" max="480" cdkFocusInitial />
          @if (form.controls.workDuration.invalid) {
            <mat-error>Enter 25 to 480 minutes.</mat-error>
          }
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>Break (minutes)</mat-label>
          <input matInput type="number" inputmode="numeric" formControlName="breakDuration" min="0" max="90" />
          @if (form.controls.breakDuration.invalid) {
            <mat-error>Enter 0 to 90 minutes.</mat-error>
          }
        </mat-form-field>
        @if (form.hasError('breakRatio')) {
          <p class="error" role="alert">Break must be 20% or less of the work time.</p>
        }
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button mat-button type="button" mat-dialog-close>Cancel</button>
        <button mat-flat-button type="submit">Save</button>
      </mat-dialog-actions>
    </form>
  `,
  styles: `
    .hint { font-size: var(--nb-text-sm); }
    .error { color: var(--nb-color-error); font-size: var(--nb-text-sm); margin: 0; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EditDurationsDialog {
  private readonly ref = inject(MatDialogRef<EditDurationsDialog, EditDurationsResult>);
  private readonly data = inject<EditDurationsData>(MAT_DIALOG_DATA);

  protected readonly form = inject(FormBuilder).nonNullable.group(
    {
      workDuration: [this.data.workMinutes, [Validators.required, Validators.min(25), Validators.max(480)]],
      breakDuration: [this.data.breakMinutes, [Validators.required, Validators.min(0), Validators.max(90)]]
    },
    { validators: breakRatioValidator }
  );

  protected save(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid) return;
    const { workDuration, breakDuration } = this.form.getRawValue();
    this.ref.close({ workMinutes: Number(workDuration), breakMinutes: Number(breakDuration) });
  }
}

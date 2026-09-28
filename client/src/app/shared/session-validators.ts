import { AbstractControl, ValidationErrors } from '@angular/forms';

// Mirrors the Domain's SessionDurations rule (break ≤ 20% of work) so the mistake is
// caught before the round trip; the server re-validates regardless.
// Apply to a group with `workDuration` and `breakDuration` controls.
export function breakRatioValidator(group: AbstractControl): ValidationErrors | null {
  const work = Number(group.get('workDuration')?.value);
  const brk = Number(group.get('breakDuration')?.value);
  return brk > work / 5 ? { breakRatio: true } : null;
}

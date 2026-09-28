import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

// Mirrors PasswordPolicy on the server (NotBook.Application/Auth/IPasswordService.cs).
export const PASSWORD_RULES = [
  { key: 'length', label: 'At least 8 characters', test: (v: string) => v.length >= 8 && v.length <= 128 },
  { key: 'letter', label: 'At least one letter', test: (v: string) => /\p{L}/u.test(v) },
  { key: 'digit', label: 'At least one number', test: (v: string) => /\d/.test(v) }
] as const;

export const passwordPolicyValidator: ValidatorFn = (control: AbstractControl): ValidationErrors | null => {
  const value = (control.value as string) ?? '';
  return PASSWORD_RULES.every((rule) => rule.test(value)) ? null : { passwordPolicy: true };
};

export const matchesValidator =
  (otherControlName: string): ValidatorFn =>
  (control: AbstractControl): ValidationErrors | null => {
    const other = control.parent?.get(otherControlName);
    return other && control.value !== other.value ? { mismatch: true } : null;
  };

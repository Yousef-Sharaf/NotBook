import { Injectable, inject } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { toApiError } from './api-error';

type ToastKind = 'success' | 'error' | 'warning' | 'info';

// Thin, consistent wrapper over MatSnackBar (which already announces its text to
// screen readers through a live region). Errors stay up longer than confirmations.
@Injectable({ providedIn: 'root' })
export class ToastService {
  private readonly snackBar = inject(MatSnackBar);

  success(message: string): void {
    this.show(message, 'success', 3500);
  }

  info(message: string): void {
    this.show(message, 'info', 4000);
  }

  warning(message: string): void {
    this.show(message, 'warning', 6000);
  }

  error(message: string): void {
    this.show(message, 'error', 7000);
  }

  // For a caught API/hub error: shows its user-facing message.
  fromError(error: unknown, fallback?: string): void {
    this.error(toApiError(error, fallback).message);
  }

  private show(message: string, kind: ToastKind, duration: number): void {
    this.snackBar.open(message, 'Dismiss', {
      duration,
      panelClass: ['nb-toast', `nb-toast--${kind}`],
      politeness: kind === 'error' ? 'assertive' : 'polite',
      horizontalPosition: 'center',
      verticalPosition: 'bottom'
    });
  }
}

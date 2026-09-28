import { HttpErrorResponse } from '@angular/common/http';
import { ErrorHandler, Injectable, NgZone, inject } from '@angular/core';
import { ToastService } from './toast.service';

// Last line of defence for errors nothing else caught. Logs everything; tells the
// user once (throttled) instead of failing silently. A stale lazy chunk after a
// deploy is the one case worth auto-fixing: a reload fetches the new build.
@Injectable()
export class GlobalErrorHandler implements ErrorHandler {
  private readonly zone = inject(NgZone);
  private readonly toast = inject(ToastService);
  private lastToastAt = 0;

  handleError(error: unknown): void {
    console.error(error);

    const message = error instanceof Error ? error.message : String(error);
    if (/Failed to fetch dynamically imported module|Loading chunk .* failed/i.test(message)) {
      window.location.reload();
      return;
    }

    // HTTP failures are handled (and shown) by the component that made the call.
    if (error instanceof HttpErrorResponse) return;

    const now = Date.now();
    if (now - this.lastToastAt < 10_000) return;
    this.lastToastAt = now;
    this.zone.run(() => this.toast.error('Something went wrong. If it keeps happening, reload the page.'));
  }
}

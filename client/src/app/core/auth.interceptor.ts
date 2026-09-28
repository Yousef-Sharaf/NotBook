import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

// Endpoints that authenticate by credentials/cookie themselves: never retry these
// via refresh (a 401 there is a real answer, e.g. "wrong password").
const SELF_AUTHENTICATING = /\/api\/auth\/(refresh|login|register|guest|google|dev-login|logout|forgot-password|reset-password|confirm-email)$/;

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  if (!req.url.startsWith('/api/')) return next(req);

  const auth = inject(AuthService);
  const withToken = (request: HttpRequest<unknown>, token: string | null) =>
    token ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request;

  return next(withToken(req, auth.token())).pipe(
    catchError((err: unknown) => {
      const retryable =
        err instanceof HttpErrorResponse && err.status === 401 && !SELF_AUTHENTICATING.test(req.url) && auth.isLoggedIn();

      if (!retryable) return throwError(() => err);

      // The access token expired or was revoked mid-flight: refresh once, replay once.
      return from(auth.refresh()).pipe(
        switchMap((ok) => {
          if (!ok) {
            auth.handleUnrecoverable401();
            return throwError(() => err);
          }
          return next(withToken(req, auth.token()));
        })
      );
    })
  );
};

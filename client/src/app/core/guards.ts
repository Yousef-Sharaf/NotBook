import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

// All guards run after AuthService.restore() (an app initializer), so the signed-in
// state they read is already settled on a hard refresh.

export const authGuard: CanActivateFn = (_route, state) => {
  if (inject(AuthService).isLoggedIn()) return true;
  return inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

export const accountGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  if (auth.isAccount()) return true;
  const router = inject(Router);
  return auth.isLoggedIn()
    ? router.createUrlTree(['/register'], { queryParams: { upgrade: 1 } })
    : router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

export const adminGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isAdmin() ? true : inject(Router).createUrlTree(['/']);
};

// Sign-in pages make no sense once signed in (guests may still register/upgrade).
export const signedOutGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isLoggedIn() ? inject(Router).createUrlTree(['/']) : true;
};

export const notAccountGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isAccount() ? inject(Router).createUrlTree(['/']) : true;
};

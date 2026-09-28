import { Routes } from '@angular/router';
import { accountGuard, adminGuard, authGuard, notAccountGuard } from './core/guards';

export const routes: Routes = [
  { path: '', title: 'NotBook', loadComponent: () => import('./features/home/home').then((m) => m.Home) },

  // Auth
  {
    path: 'login',
    title: 'Sign in · NotBook',
    canActivate: [notAccountGuard],
    loadComponent: () => import('./features/auth/login').then((m) => m.Login)
  },
  {
    path: 'register',
    title: 'Create account · NotBook',
    canActivate: [notAccountGuard],
    loadComponent: () => import('./features/auth/register').then((m) => m.Register)
  },
  {
    path: 'forgot-password',
    title: 'Forgot password · NotBook',
    loadComponent: () => import('./features/auth/forgot-password').then((m) => m.ForgotPassword)
  },
  {
    path: 'reset-password',
    title: 'Reset password · NotBook',
    loadComponent: () => import('./features/auth/reset-password').then((m) => m.ResetPassword)
  },
  {
    path: 'confirm-email',
    title: 'Confirm email · NotBook',
    loadComponent: () => import('./features/auth/confirm-email').then((m) => m.ConfirmEmail)
  },

  // Sessions
  {
    path: 'create',
    title: 'Create a session · NotBook',
    canActivate: [accountGuard],
    loadComponent: () => import('./features/create-session/create-session').then((m) => m.CreateSession)
  },
  {
    path: 'join',
    title: 'Join a session · NotBook',
    canActivate: [authGuard],
    loadComponent: () => import('./features/join-session/join-session').then((m) => m.JoinSession)
  },
  {
    path: 'session/:code',
    title: 'Session · NotBook',
    canActivate: [authGuard],
    loadComponent: () => import('./features/session/session').then((m) => m.Session)
  },

  // Account
  {
    path: 'stats',
    title: 'Your focus · NotBook',
    canActivate: [accountGuard],
    loadComponent: () => import('./features/stats/stats').then((m) => m.Stats)
  },
  {
    path: 'account',
    title: 'Account · NotBook',
    canActivate: [accountGuard],
    loadComponent: () => import('./features/account/account').then((m) => m.Account)
  },
  {
    path: 'admin',
    title: 'Users · Admin · NotBook',
    canActivate: [authGuard, adminGuard],
    loadComponent: () => import('./features/admin/admin-users').then((m) => m.AdminUsers)
  },

  // Errors
  {
    path: 'error',
    title: 'Something went wrong · NotBook',
    loadComponent: () => import('./features/errors/server-error').then((m) => m.ServerError)
  },
  {
    path: '**',
    title: 'Page not found · NotBook',
    loadComponent: () => import('./features/errors/not-found').then((m) => m.NotFound)
  }
];

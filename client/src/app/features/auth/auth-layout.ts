import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'nb-auth-layout',
  imports: [MatIconModule, RouterLink],
  template: `
    <div class="card nb-appear">
      <a routerLink="/" class="brand" aria-label="NotBook home">
        <span class="logo" aria-hidden="true"><mat-icon>timer</mat-icon></span>
        NotBook
      </a>
      <h1>{{ title() }}</h1>
      @if (subtitle()) {
        <p class="nb-muted subtitle">{{ subtitle() }}</p>
      }
      <ng-content />
      <div class="footer"><ng-content select="[footer]" /></div>
    </div>
  `,
  styles: `
    :host {
      display: grid;
      place-items: start center;
      padding: var(--nb-space-6) 0 var(--nb-space-12);
      @media (min-width: 600px) { place-items: center; min-height: calc(100dvh - var(--nb-header-height) - 96px); }
    }
    .card {
      width: 100%;
      max-width: 440px;
      background: var(--nb-color-surface);
      border: 1px solid var(--nb-color-border);
      border-radius: var(--nb-radius-xl);
      box-shadow: var(--nb-shadow-md);
      padding: var(--nb-space-6);
      @media (min-width: 600px) { padding: var(--nb-space-8); }
    }
    .brand {
      display: inline-flex;
      align-items: center;
      gap: var(--nb-space-2);
      font-weight: var(--nb-weight-bold);
      color: var(--nb-color-text);
      text-decoration: none;
      margin-bottom: var(--nb-space-6);
    }
    .logo {
      display: grid;
      place-items: center;
      width: 32px;
      height: 32px;
      border-radius: var(--nb-radius-sm);
      background: var(--nb-color-primary);
      color: var(--nb-color-on-primary);
    }
    .logo mat-icon { font-size: 20px; width: 20px; height: 20px; }
    h1 { font-size: var(--nb-text-2xl); margin-bottom: var(--nb-space-2); }
    .subtitle { margin-bottom: var(--nb-space-6); }
    .footer:not(:empty) {
      margin-top: var(--nb-space-6);
      padding-top: var(--nb-space-4);
      border-top: 1px solid var(--nb-color-border);
      text-align: center;
      font-size: var(--nb-text-sm);
      color: var(--nb-color-text-muted);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AuthLayout {
  readonly title = input.required<string>();
  readonly subtitle = input<string>();
}

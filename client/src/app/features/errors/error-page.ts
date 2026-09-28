import { ChangeDetectionStrategy, Component, input } from '@angular/core';

// Shared frame for the 404 and 500 pages: a big friendly status, a message, and
// projected actions.
@Component({
  selector: 'nb-error-page',
  template: `
    <div class="code" aria-hidden="true">{{ code() }}</div>
    <h1>{{ title() }}</h1>
    <p class="nb-muted">{{ message() }}</p>
    <div class="nb-cluster actions"><ng-content /></div>
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      align-items: center;
      text-align: center;
      max-width: 520px;
      margin: var(--nb-space-12) auto;
      animation: nb-fade-in var(--nb-duration-slow) var(--nb-ease-out) both;
    }
    .code {
      font-size: clamp(4.5rem, 20vw, 7rem);
      font-weight: var(--nb-weight-bold);
      line-height: 1;
      letter-spacing: -0.04em;
      margin-bottom: var(--nb-space-4);
      background: linear-gradient(135deg, var(--nb-color-primary), var(--nb-color-secondary));
      -webkit-background-clip: text;
      background-clip: text;
      color: transparent;
    }
    h1 { font-size: var(--nb-text-2xl); }
    .actions { justify-content: center; margin-top: var(--nb-space-4); }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ErrorPage {
  readonly code = input.required<string>();
  readonly title = input.required<string>();
  readonly message = input.required<string>();
}

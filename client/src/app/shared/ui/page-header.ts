import { ChangeDetectionStrategy, Component, input } from '@angular/core';

@Component({
  selector: 'nb-page-header',
  template: `
    <div class="text">
      <h1>{{ title() }}</h1>
      @if (subtitle()) {
        <p class="nb-muted">{{ subtitle() }}</p>
      }
    </div>
    <div class="actions"><ng-content /></div>
  `,
  styles: `
    :host {
      display: flex;
      flex-wrap: wrap;
      align-items: flex-end;
      justify-content: space-between;
      gap: var(--nb-space-4);
      margin-bottom: var(--nb-space-6);
    }
    h1 { margin-bottom: var(--nb-space-1); font-size: clamp(1.5rem, 4vw, var(--nb-text-3xl)); }
    p { margin: 0; }
    .actions { display: flex; flex-wrap: wrap; gap: var(--nb-space-3); }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PageHeader {
  readonly title = input.required<string>();
  readonly subtitle = input<string>();
}

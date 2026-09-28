import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';

@Component({
  selector: 'nb-stat-card',
  imports: [MatIconModule],
  template: `
    <div class="icon" [attr.data-tone]="tone()" aria-hidden="true"><mat-icon>{{ icon() }}</mat-icon></div>
    <div>
      <div class="value">{{ value() }}</div>
      <div class="label">{{ label() }}</div>
    </div>
  `,
  styles: `
    :host {
      display: flex;
      align-items: center;
      gap: var(--nb-space-4);
      padding: var(--nb-space-5);
      background: var(--nb-color-surface);
      border: 1px solid var(--nb-color-border);
      border-radius: var(--nb-radius-lg);
      box-shadow: var(--nb-shadow-sm);
    }
    .icon {
      display: grid;
      place-items: center;
      flex: none;
      width: 48px;
      height: 48px;
      border-radius: var(--nb-radius-md);
      background: var(--nb-color-primary-soft);
      color: var(--nb-color-primary);
    }
    .icon[data-tone='accent'] { background: var(--nb-color-accent-soft); color: var(--nb-color-accent); }
    .icon[data-tone='secondary'] { background: var(--nb-color-secondary-soft); color: var(--nb-color-secondary); }
    .value { font-size: var(--nb-text-2xl); font-weight: var(--nb-weight-bold); line-height: 1.1; font-variant-numeric: tabular-nums; }
    .label { color: var(--nb-color-text-muted); font-size: var(--nb-text-sm); }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class StatCard {
  readonly icon = input.required<string>();
  readonly value = input.required<string | number>();
  readonly label = input.required<string>();
  readonly tone = input<'primary' | 'accent' | 'secondary'>('primary');
}

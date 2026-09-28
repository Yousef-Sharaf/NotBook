import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';

// "Nothing here yet" — always explains what would appear and how to get it there.
@Component({
  selector: 'nb-empty-state',
  imports: [MatIconModule],
  template: `
    <div class="icon" aria-hidden="true"><mat-icon>{{ icon() }}</mat-icon></div>
    <h3>{{ title() }}</h3>
    @if (description()) {
      <p class="nb-muted">{{ description() }}</p>
    }
    <div class="actions"><ng-content /></div>
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      align-items: center;
      text-align: center;
      padding: var(--nb-space-10) var(--nb-space-4);
    }
    .icon {
      display: grid;
      place-items: center;
      width: 56px;
      height: 56px;
      border-radius: var(--nb-radius-full);
      background: var(--nb-color-primary-soft);
      color: var(--nb-color-primary);
      margin-bottom: var(--nb-space-4);
    }
    h3 { margin-bottom: var(--nb-space-2); }
    p { max-width: 42ch; }
    .actions { display: flex; gap: var(--nb-space-3); flex-wrap: wrap; justify-content: center; margin-top: var(--nb-space-2); }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EmptyState {
  readonly icon = input('inbox');
  readonly title = input.required<string>();
  readonly description = input<string>();
}

// A load failed: say so plainly and offer a retry, instead of an endless spinner.
@Component({
  selector: 'nb-error-state',
  imports: [MatButtonModule, MatIconModule],
  template: `
    <div class="icon" aria-hidden="true"><mat-icon>cloud_off</mat-icon></div>
    <h3>{{ title() }}</h3>
    <p class="nb-muted">{{ message() }}</p>
    <button mat-stroked-button type="button" (click)="retry.emit()">
      <mat-icon>refresh</mat-icon>
      Try again
    </button>
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      align-items: center;
      text-align: center;
      padding: var(--nb-space-10) var(--nb-space-4);
    }
    .icon {
      display: grid;
      place-items: center;
      width: 56px;
      height: 56px;
      border-radius: var(--nb-radius-full);
      background: var(--nb-color-error-soft);
      color: var(--nb-color-error);
      margin-bottom: var(--nb-space-4);
    }
    h3 { margin-bottom: var(--nb-space-2); }
    p { max-width: 46ch; }
  `,
  host: { role: 'alert' },
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ErrorState {
  readonly title = input("Couldn't load this");
  readonly message = input('Something went wrong. Please try again.');
  readonly retry = output<void>();
}

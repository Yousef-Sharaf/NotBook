import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';

// Button content that swaps to a spinner while an action runs, keeping the button's
// width stable and announcing the busy state to screen readers.
//   <button mat-flat-button [disabled]="busy()"><nb-busy-label [busy]="busy()">Save</nb-busy-label></button>
@Component({
  selector: 'nb-busy-label',
  imports: [MatProgressSpinnerModule],
  template: `
    <span class="label" [class.hidden]="busy()"><ng-content /></span>
    @if (busy()) {
      <mat-progress-spinner mode="indeterminate" diameter="18" strokeWidth="2.5" aria-hidden="true" />
      <span class="nb-visually-hidden" role="status">{{ busyText() }}</span>
    }
  `,
  styles: `
    :host { display: inline-grid; place-items: center; }
    :host > * { grid-area: 1 / 1; }
    .label { display: inline-flex; align-items: center; gap: var(--nb-space-2); }
    .hidden { visibility: hidden; }
    mat-progress-spinner { --mdc-circular-progress-active-indicator-color: currentColor; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class BusyLabel {
  readonly busy = input(false);
  readonly busyText = input('Working…');
}

import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

// Placeholder shimmer shown while content loads, shaped like what's coming so the
// layout doesn't jump when it arrives. Hidden from assistive tech; pair it with an
// aria-busy container or a visually hidden "Loading…" message.
@Component({
  selector: 'nb-skeleton',
  template: `
    @for (line of lineArray(); track $index) {
      <span
        class="bone"
        [style.width]="$last && lines() > 1 ? '60%' : width()"
        [style.height]="height()"
        [style.border-radius]="radius()"
      ></span>
    }
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      gap: var(--nb-space-2);
    }

    .bone {
      display: block;
      background: linear-gradient(
        90deg,
        var(--nb-skeleton-base) 0%,
        var(--nb-skeleton-shine) 50%,
        var(--nb-skeleton-base) 100%
      );
      background-size: 200% 100%;
      animation: shimmer 1.4s ease-in-out infinite;
    }

    @keyframes shimmer {
      from { background-position: 200% 0; }
      to { background-position: -200% 0; }
    }

    @media (prefers-reduced-motion: reduce) {
      .bone { animation: none; }
    }
  `,
  host: { 'aria-hidden': 'true' },
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class Skeleton {
  readonly width = input('100%');
  readonly height = input('1rem');
  readonly radius = input('var(--nb-radius-sm)');
  readonly lines = input(1);

  protected readonly lineArray = computed(() => Array.from({ length: Math.max(1, this.lines()) }));
}

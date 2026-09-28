import { AfterViewInit, ChangeDetectionStrategy, Component, ElementRef, inject, input, output, viewChild } from '@angular/core';
import { ThemeService } from '../../core/theme.service';

// Google Identity Services attaches itself to window; no npm typings needed for the
// two calls used here.
declare const google: {
  accounts: {
    id: {
      initialize(config: { client_id: string; callback: (response: { credential: string }) => void }): void;
      renderButton(parent: HTMLElement, options: Record<string, unknown>): void;
    };
  };
};

let scriptLoad: Promise<void> | null = null;

function loadGoogleScript(): Promise<void> {
  scriptLoad ??= new Promise((resolve, reject) => {
    const script = document.createElement('script');
    script.src = 'https://accounts.google.com/gsi/client';
    script.async = true;
    script.onload = () => resolve();
    script.onerror = () => {
      scriptLoad = null;
      reject(new Error('Failed to load Google Identity Services'));
    };
    document.head.appendChild(script);
  });
  return scriptLoad;
}

@Component({
  selector: 'nb-google-button',
  template: `<div #host class="host"></div>`,
  styles: `:host { display: flex; justify-content: center; min-height: 44px; } .host { color-scheme: normal; }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class GoogleButton implements AfterViewInit {
  readonly clientId = input.required<string>();
  readonly text = input<'signin_with' | 'signup_with' | 'continue_with'>('continue_with');
  readonly credential = output<string>();
  readonly failed = output<void>();

  private readonly host = viewChild.required<ElementRef<HTMLDivElement>>('host');
  private readonly theme = inject(ThemeService);

  async ngAfterViewInit(): Promise<void> {
    try {
      await loadGoogleScript();
      google.accounts.id.initialize({
        client_id: this.clientId(),
        callback: (response) => this.credential.emit(response.credential)
      });
      google.accounts.id.renderButton(this.host().nativeElement, {
        theme: this.theme.isDark() ? 'filled_black' : 'outline',
        size: 'large',
        shape: 'rectangular',
        text: this.text(),
        width: 320
      });
    } catch {
      this.failed.emit();
    }
  }
}

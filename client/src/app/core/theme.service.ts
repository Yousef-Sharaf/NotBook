import { DOCUMENT } from '@angular/common';
import { Injectable, computed, inject, signal } from '@angular/core';

export type Theme = 'light' | 'dark';

const STORAGE_KEY = 'notbook.theme'; // keep in sync with public/theme-init.js

// First visit: follow the OS preference (and keep following it live). Once the user
// toggles, their explicit choice is remembered and wins from then on.
@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly document = inject(DOCUMENT);
  private readonly media = this.document.defaultView?.matchMedia?.('(prefers-color-scheme: dark)');

  private readonly explicit = signal<Theme | null>(this.readStored());
  private readonly systemTheme = signal<Theme>(this.media?.matches ? 'dark' : 'light');

  readonly theme = computed<Theme>(() => this.explicit() ?? this.systemTheme());
  readonly isDark = computed(() => this.theme() === 'dark');
  readonly followsSystem = computed(() => this.explicit() === null);

  constructor() {
    this.media?.addEventListener('change', (e) => {
      this.systemTheme.set(e.matches ? 'dark' : 'light');
      this.apply();
    });
    this.apply();
  }

  toggle(): void {
    this.set(this.isDark() ? 'light' : 'dark');
  }

  set(theme: Theme): void {
    this.explicit.set(theme);
    try {
      localStorage.setItem(STORAGE_KEY, theme);
    } catch {
      // Storage blocked: the choice still applies for this page view.
    }
    this.apply();
  }

  useSystem(): void {
    this.explicit.set(null);
    try {
      localStorage.removeItem(STORAGE_KEY);
    } catch {
      // ignore
    }
    this.apply();
  }

  private apply(): void {
    this.document.documentElement.setAttribute('data-theme', this.theme());
  }

  private readStored(): Theme | null {
    try {
      const value = localStorage.getItem(STORAGE_KEY);
      return value === 'light' || value === 'dark' ? value : null;
    } catch {
      return null;
    }
  }
}

import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { NavigationCancel, NavigationEnd, NavigationError, NavigationStart, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { AuthService } from './core/auth.service';
import { SessionHubService } from './core/session-hub.service';
import { ToastService } from './core/toast.service';
import { ThemeToggle } from './shared/ui/theme-toggle';

interface NavItem {
  path: string;
  label: string;
  icon: string;
  exact?: boolean;
}

@Component({
  selector: 'app-root',
  imports: [
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
    MatButtonModule,
    MatDividerModule,
    MatIconModule,
    MatMenuModule,
    MatProgressBarModule,
    ThemeToggle
  ],
  templateUrl: './app.html',
  styleUrl: './app.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class App {
  protected readonly auth = inject(AuthService);
  private readonly sessionHub = inject(SessionHubService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);

  protected readonly year = new Date().getFullYear();
  protected readonly navigating = signal(false);
  protected readonly mobileNavOpen = signal(false);

  protected readonly nav = computed<NavItem[]>(() => {
    if (!this.auth.isLoggedIn()) return [];
    const items: NavItem[] = [
      { path: '/', label: 'Home', icon: 'home', exact: true },
      { path: '/join', label: 'Join', icon: 'group_add' }
    ];
    if (this.auth.isAccount()) {
      items.push({ path: '/create', label: 'Create', icon: 'add_circle' });
      items.push({ path: '/stats', label: 'Stats', icon: 'insights' });
    }
    if (this.auth.isAdmin()) items.push({ path: '/admin', label: 'Admin', icon: 'admin_panel_settings' });
    return items;
  });

  protected readonly initials = computed(() => {
    const name = this.auth.user()?.displayName?.trim() ?? '';
    const parts = name.split(/\s+/).filter(Boolean);
    return ((parts[0]?.[0] ?? '') + (parts[1]?.[0] ?? '')).toUpperCase() || '?';
  });

  constructor() {
    const destroyRef = inject(DestroyRef);

    // A thin progress bar for lazy-loaded route chunks; also closes the mobile menu.
    this.router.events.pipe(takeUntilDestroyed(destroyRef)).subscribe((event) => {
      if (event instanceof NavigationStart) this.navigating.set(true);
      if (event instanceof NavigationEnd || event instanceof NavigationCancel || event instanceof NavigationError) {
        this.navigating.set(false);
        this.mobileNavOpen.set(false);
      }
    });

    this.router.events
      .pipe(
        filter((e): e is NavigationError => e instanceof NavigationError),
        takeUntilDestroyed(destroyRef)
      )
      .subscribe(() => void this.router.navigateByUrl('/error', { skipLocationChange: true }));

    // The refresh token ran out, was revoked, or the user signed out elsewhere.
    this.auth.sessionExpired$.pipe(takeUntilDestroyed(destroyRef)).subscribe(() => {
      void this.sessionHub.restart();
      this.toast.warning('Your session has ended. Please sign in again.');
      const returnUrl = this.router.url;
      void this.router.navigate(['/login'], { queryParams: returnUrl && returnUrl !== '/' ? { returnUrl } : {} });
    });
  }

  protected async logout(): Promise<void> {
    await this.sessionHub.restart();
    await this.auth.logout();
    this.toast.info('You have been signed out.');
    await this.router.navigateByUrl('/login');
  }
}

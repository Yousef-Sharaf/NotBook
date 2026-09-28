import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatMenuModule } from '@angular/material/menu';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSelectModule } from '@angular/material/select';
import { MatSortModule, Sort } from '@angular/material/sort';
import { MatTableModule } from '@angular/material/table';
import { debounceTime, distinctUntilChanged } from 'rxjs';
import { toApiError } from '../../core/api-error';
import { ApiService, UserListQuery } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { AdminUserDto, PagedResult, Role } from '../../core/models';
import { ToastService } from '../../core/toast.service';
import { ConfirmService } from '../../shared/ui/confirm-dialog';
import { PageHeader } from '../../shared/ui/page-header';
import { Skeleton } from '../../shared/ui/skeleton';
import { EmptyState, ErrorState } from '../../shared/ui/states';

type KindFilter = 'all' | 'accounts' | 'guests';

@Component({
  selector: 'nb-admin-users',
  imports: [
    DatePipe,
    ReactiveFormsModule,
    MatButtonModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatMenuModule,
    MatPaginatorModule,
    MatSelectModule,
    MatSortModule,
    MatTableModule,
    PageHeader,
    Skeleton,
    EmptyState,
    ErrorState
  ],
  templateUrl: './admin-users.html',
  styleUrl: './admin-users.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AdminUsers implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly columns = ['displayName', 'kind', 'status', 'createdAt', 'lastSeen', 'actions'];

  protected readonly result = signal<PagedResult<AdminUserDto> | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly loading = signal(false);
  protected readonly working = signal<string | null>(null);

  protected readonly page = signal(1);
  protected readonly pageSize = signal(20);
  protected readonly sort = signal<Sort>({ active: 'createdAt', direction: 'desc' });

  protected readonly filters = inject(FormBuilder).nonNullable.group({
    search: '',
    kind: 'all' as KindFilter,
    role: '' as Role | '',
    lockedOnly: false
  });

  ngOnInit(): void {
    this.filters.valueChanges
      .pipe(debounceTime(300), distinctUntilChanged((a, b) => JSON.stringify(a) === JSON.stringify(b)), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        this.page.set(1);
        void this.load();
      });
    void this.load();
  }

  protected isSelf(user: AdminUserDto): boolean {
    return user.id === this.auth.user()?.id;
  }

  protected isLocked(user: AdminUserDto): boolean {
    return !!user.lockoutEndUtc && new Date(user.lockoutEndUtc).getTime() > Date.now();
  }

  protected async load(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    const f = this.filters.getRawValue();
    const sort = this.sort();
    const query: UserListQuery = {
      page: this.page(),
      pageSize: this.pageSize(),
      search: f.search.trim() || undefined,
      sort: sort.direction ? `${sort.direction === 'desc' ? '-' : ''}${sort.active}` : undefined,
      isGuest: f.kind === 'all' ? undefined : f.kind === 'guests',
      role: f.role || undefined,
      locked: f.lockedOnly ? true : undefined
    };
    try {
      this.result.set(await this.api.listUsers(query));
    } catch (err) {
      this.error.set(toApiError(err, "We couldn't load users.").message);
    } finally {
      this.loading.set(false);
    }
  }

  protected onPage(event: PageEvent): void {
    this.page.set(event.pageIndex + 1);
    this.pageSize.set(event.pageSize);
    void this.load();
  }

  protected onSort(sort: Sort): void {
    this.sort.set(sort);
    this.page.set(1);
    void this.load();
  }

  protected unlock(user: AdminUserDto): Promise<void> {
    return this.act(user, () => this.api.unlockUser(user.id), `${user.displayName} can sign in again.`);
  }

  protected async setRole(user: AdminUserDto, role: Role): Promise<void> {
    const ok = await this.confirm.ask({
      title: role === 'Admin' ? `Make ${user.displayName} an admin?` : `Remove admin from ${user.displayName}?`,
      message:
        role === 'Admin'
          ? 'Admins can manage every user. They will be signed out and get admin access on their next sign-in.'
          : 'They will be signed out and lose admin access.',
      confirmText: role === 'Admin' ? 'Make admin' : 'Remove admin',
      destructive: role !== 'Admin'
    });
    if (ok) await this.act(user, () => this.api.setUserRole(user.id, role), 'Role updated.');
  }

  protected async revoke(user: AdminUserDto): Promise<void> {
    const ok = await this.confirm.ask({
      title: `Sign ${user.displayName} out everywhere?`,
      message: 'Every active sign-in for this user ends immediately.',
      confirmText: 'Sign out',
      destructive: true
    });
    if (ok) await this.act(user, () => this.api.revokeUserSessions(user.id), `${user.displayName} was signed out everywhere.`);
  }

  private async act(user: AdminUserDto, fn: () => Promise<unknown>, success: string): Promise<void> {
    this.working.set(user.id);
    try {
      await fn();
      this.toast.success(success);
      await this.load();
    } catch (err) {
      this.toast.fromError(err);
    } finally {
      this.working.set(null);
    }
  }
}

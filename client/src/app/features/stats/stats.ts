import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSortModule, Sort } from '@angular/material/sort';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { toApiError } from '../../core/api-error';
import { ApiService } from '../../core/api.service';
import { FocusRecordDto, PagedResult, StatsDto } from '../../core/models';
import { PageHeader } from '../../shared/ui/page-header';
import { Skeleton } from '../../shared/ui/skeleton';
import { StatCard } from '../../shared/ui/stat-card';
import { EmptyState, ErrorState } from '../../shared/ui/states';

export function formatMinutes(total: number): string {
  const hours = Math.floor(total / 60);
  const minutes = total % 60;
  return hours > 0 ? `${hours}h ${minutes}m` : `${minutes}m`;
}

@Component({
  selector: 'nb-stats',
  imports: [
    DatePipe,
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatPaginatorModule,
    MatSortModule,
    MatTableModule,
    PageHeader,
    Skeleton,
    StatCard,
    EmptyState,
    ErrorState
  ],
  templateUrl: './stats.html',
  styleUrl: './stats.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class Stats implements OnInit {
  private readonly api = inject(ApiService);

  protected readonly columns = ['completedAt', 'session', 'workMinutes'];

  protected readonly stats = signal<StatsDto | null>(null);
  protected readonly statsError = signal<string | null>(null);

  protected readonly history = signal<PagedResult<FocusRecordDto> | null>(null);
  protected readonly historyError = signal<string | null>(null);
  protected readonly loadingHistory = signal(false);

  private readonly page = signal(1);
  protected readonly pageSize = signal(10);
  protected readonly sort = signal<Sort>({ active: 'completedAt', direction: 'desc' });

  protected readonly filters = inject(FormBuilder).nonNullable.group({ from: '', to: '' });
  protected readonly filtered = signal(false);

  protected readonly averageMinutes = computed(() => {
    const s = this.stats();
    return s && s.completedWorkPhases > 0 ? Math.round(s.totalFocusMinutes / s.completedWorkPhases) : 0;
  });

  protected readonly format = formatMinutes;

  ngOnInit(): void {
    void this.loadStats();
    void this.loadHistory();
  }

  protected async loadStats(): Promise<void> {
    this.statsError.set(null);
    this.stats.set(null);
    try {
      this.stats.set(await this.api.myStats());
    } catch (err) {
      this.statsError.set(toApiError(err, "We couldn't load your totals.").message);
    }
  }

  protected async loadHistory(): Promise<void> {
    this.loadingHistory.set(true);
    this.historyError.set(null);
    const { from, to } = this.filters.getRawValue();
    const sort = this.sort();
    try {
      this.history.set(
        await this.api.myHistory({
          page: this.page(),
          pageSize: this.pageSize(),
          sort: sort.direction ? `${sort.direction === 'desc' ? '-' : ''}${sort.active}` : undefined,
          // Date inputs are local calendar days: from = start of day, to = end of day.
          fromUtc: from ? new Date(`${from}T00:00:00`).toISOString() : undefined,
          toUtc: to ? new Date(`${to}T23:59:59.999`).toISOString() : undefined
        })
      );
    } catch (err) {
      this.historyError.set(toApiError(err, "We couldn't load your history.").message);
    } finally {
      this.loadingHistory.set(false);
    }
  }

  protected applyFilters(): void {
    const { from, to } = this.filters.getRawValue();
    this.filtered.set(!!(from || to));
    this.page.set(1);
    void this.loadHistory();
  }

  protected clearFilters(): void {
    this.filters.reset();
    this.applyFilters();
  }

  protected onPage(event: PageEvent): void {
    this.page.set(event.pageIndex + 1);
    this.pageSize.set(event.pageSize);
    void this.loadHistory();
  }

  protected onSort(sort: Sort): void {
    this.sort.set(sort);
    this.page.set(1);
    void this.loadHistory();
  }
}

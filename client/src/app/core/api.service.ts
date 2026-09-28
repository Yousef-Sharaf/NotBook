import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  AdminUserDto,
  CurrentSessionDto,
  FocusRecordDto,
  PagedResult,
  Role,
  SessionListItemDto,
  SessionResultDto,
  StatsDto
} from './models';

// Matches the backend's PageRequest: ?page=1&pageSize=20&search=..&sort=-createdAt
export interface PageQuery {
  page?: number;
  pageSize?: number;
  search?: string;
  sort?: string;
}

export interface SessionListQuery extends PageQuery {
  status?: 'All' | 'Active' | 'Ended';
}

export interface FocusHistoryQuery extends PageQuery {
  fromUtc?: string;
  toUtc?: string;
}

export interface UserListQuery extends PageQuery {
  isGuest?: boolean;
  role?: Role;
  locked?: boolean;
}

// Drops empty values so the URL only carries what the user actually set.
function toParams(query: object): HttpParams {
  let params = new HttpParams();
  for (const [key, value] of Object.entries(query)) {
    if (value === undefined || value === null || value === '') continue;
    params = params.set(key, String(value));
  }
  return params;
}

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  // Sessions
  createSession(body: { name: string | null; workDuration: number; breakDuration: number }): Promise<SessionResultDto> {
    return firstValueFrom(this.http.post<SessionResultDto>('/api/sessions', body));
  }

  validateJoinCode(joinCode: string): Promise<SessionResultDto> {
    return firstValueFrom(this.http.post<SessionResultDto>('/api/sessions/join', { joinCode }));
  }

  // 204 (not in a session) resolves to null.
  currentSession(): Promise<CurrentSessionDto | null> {
    return firstValueFrom(this.http.get<CurrentSessionDto | null>('/api/sessions/current'));
  }

  mySessions(query: SessionListQuery = {}): Promise<PagedResult<SessionListItemDto>> {
    return firstValueFrom(this.http.get<PagedResult<SessionListItemDto>>('/api/sessions/mine', { params: toParams(query) }));
  }

  // Stats
  myStats(): Promise<StatsDto> {
    return firstValueFrom(this.http.get<StatsDto>('/api/stats/me'));
  }

  myHistory(query: FocusHistoryQuery = {}): Promise<PagedResult<FocusRecordDto>> {
    return firstValueFrom(this.http.get<PagedResult<FocusRecordDto>>('/api/stats/me/history', { params: toParams(query) }));
  }

  // Admin
  listUsers(query: UserListQuery = {}): Promise<PagedResult<AdminUserDto>> {
    return firstValueFrom(this.http.get<PagedResult<AdminUserDto>>('/api/admin/users', { params: toParams(query) }));
  }

  unlockUser(id: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/admin/users/${id}/unlock`, {}));
  }

  setUserRole(id: string, role: Role): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/admin/users/${id}/role`, { role }));
  }

  revokeUserSessions(id: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/admin/users/${id}/revoke-sessions`, {}));
  }
}

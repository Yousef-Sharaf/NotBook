// Mirrors the backend DTOs field for field (camelCase over the wire).

export type Role = 'User' | 'Admin';

export interface UserDto {
  id: string;
  displayName: string;
  isGuest: boolean;
  email?: string | null;
  emailConfirmed: boolean;
  role: Role;
  hasPassword: boolean;
  hasGoogle: boolean;
}

export interface AuthResultDto {
  token: string;
  expiresAtUtc: string;
  user: UserDto;
}

export interface AuthConfigDto {
  googleClientId: string | null;
  devLoginEnabled: boolean;
}

export interface SessionResultDto {
  id: string;
  joinCode: string;
  name: string | null;
  workDuration: number;
  breakDuration: number;
}

export interface CurrentSessionDto {
  sessionId: string;
  joinCode: string;
}

export interface StatsDto {
  completedWorkPhases: number;
  totalFocusMinutes: number;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasNextPage: boolean;
}

export interface SessionListItemDto {
  id: string;
  joinCode: string;
  name: string | null;
  workDuration: number;
  breakDuration: number;
  createdAt: string;
  endedAtUtc: string | null;
  isActive: boolean;
}

export interface FocusRecordDto {
  id: string;
  sessionId: string;
  sessionName: string | null;
  workMinutes: number;
  completedAtUtc: string;
}

export interface AdminUserDto {
  id: string;
  displayName: string;
  email: string | null;
  isGuest: boolean;
  role: Role;
  emailConfirmed: boolean;
  lockoutEndUtc: string | null;
  createdAt: string;
  lastSeenAtUtc: string | null;
}

// RFC 7807 problem details, as returned by every failed API call.
export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  code?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

export type TimerPhase = 'Work' | 'Break';

export interface TimerSnapshotDto {
  phase: TimerPhase;
  isRunning: boolean;
  phaseEndsAtUtc: string | null;
  remainingWhenPausedMs: number;
  phaseDurationMs: number;
  serverNowUtc: string;
}

export interface ParticipantDto {
  userId: string;
  displayName: string;
  isConnected: boolean;
  isHost: boolean;
}

export interface SessionStateDto {
  sessionId: string;
  joinCode: string;
  name: string | null;
  workMinutes: number;
  breakMinutes: number;
  hostUserId: string;
  version: number;
  participants: ParticipantDto[];
  timer: TimerSnapshotDto;
}

export type RemovalReason = 'Kicked' | 'Left';

export interface SessionRemovalDto {
  sessionId: string;
  reason: RemovalReason;
}

export interface PresenceCountsDto {
  online: number;
  inSession: number;
}

import { HttpErrorResponse } from '@angular/common/http';
import { ProblemDetails } from './models';

export interface ApiError {
  status: number;
  code: string;
  message: string;
  // Field-level validation messages, keyed by lower-camel field name.
  fieldErrors: Record<string, string>;
  traceId?: string;
}

// Normalizes anything thrown by HttpClient (or by a SignalR invoke) into one shape
// the UI can render: a user-facing message, a stable code, and per-field errors.
export function toApiError(error: unknown, fallback = 'Something went wrong. Please try again.'): ApiError {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) {
      return { status: 0, code: 'network_error', message: "Can't reach the server. Check your connection and try again.", fieldErrors: {} };
    }

    const problem = (typeof error.error === 'object' && error.error) ? (error.error as ProblemDetails) : {};
    const fieldErrors: Record<string, string> = {};
    for (const [field, messages] of Object.entries(problem.errors ?? {})) {
      if (messages?.length) fieldErrors[field.charAt(0).toLowerCase() + field.slice(1)] = messages[0];
    }

    const message =
      problem.code === 'validation_failed'
        ? (Object.values(fieldErrors)[0] ?? 'Please check the highlighted fields.')
        : problem.detail || problem.title || fallback;

    return { status: error.status, code: problem.code ?? 'error', message, fieldErrors, traceId: problem.traceId };
  }

  if (error instanceof Error) {
    // SignalR HubExceptions arrive as "An unexpected error occurred invoking 'X' on the server. HubException: <msg>".
    const hubMessage = /HubException: (.*)$/.exec(error.message)?.[1];
    return { status: 0, code: 'error', message: hubMessage ?? fallback, fieldErrors: {} };
  }

  return { status: 0, code: 'error', message: fallback, fieldErrors: {} };
}

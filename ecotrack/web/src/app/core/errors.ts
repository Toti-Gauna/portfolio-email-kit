import { HttpErrorResponse } from '@angular/common/http';

/** Turns any API failure into one readable sentence (RFC 7807 problem details, validation maps, rate limits, network errors). */
export function problemMessage(err: unknown): string {
  if (!(err instanceof HttpErrorResponse)) return 'Something went wrong. Please try again.';
  if (err.status === 0) return 'Cannot reach the server. Check your connection and try again.';
  if (err.status === 401) return 'Your session has expired. Please sign in again.';
  if (err.status === 403) return 'Your role does not allow this action.';
  if (err.status === 404) return 'That record was not found.';
  if (err.status === 429) return 'Too many requests. Wait a minute and try again.';
  const body = err.error as { title?: string; detail?: string; errors?: Record<string, string[]> } | null;
  const validation = body?.errors ? Object.values(body.errors).flat().filter(Boolean) : [];
  if (validation.length) return validation.join(' ');
  return body?.detail ?? body?.title ?? 'The server could not process the request.';
}

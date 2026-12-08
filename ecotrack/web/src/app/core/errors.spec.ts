import { HttpErrorResponse } from '@angular/common/http';
import { describe, expect, it } from 'vitest';
import { problemMessage } from './errors';

const http = (status: number, error?: unknown) => new HttpErrorResponse({ status, error });

describe('problemMessage', () => {
  it('explains network failures', () => expect(problemMessage(http(0))).toMatch(/cannot reach the server/i));
  it('explains 401, 403, 404 and 429 in plain words', () => {
    expect(problemMessage(http(401))).toMatch(/sign in again/i);
    expect(problemMessage(http(403))).toMatch(/role does not allow/i);
    expect(problemMessage(http(404))).toMatch(/not found/i);
    expect(problemMessage(http(429))).toMatch(/too many requests/i);
  });
  it('joins validation errors', () => expect(problemMessage(http(400, { errors: { a: ['Bad a.'], b: ['Bad b.'] } }))).toBe('Bad a. Bad b.'));
  it('uses the problem detail, then the title', () => {
    expect(problemMessage(http(409, { title: 'Conflict', detail: 'Already exists.' }))).toBe('Already exists.');
    expect(problemMessage(http(409, { title: 'Duplicate manifest number' }))).toBe('Duplicate manifest number');
  });
  it('never leaks unknown errors', () => expect(problemMessage(new Error('secret stack'))).toBe('Something went wrong. Please try again.'));
});

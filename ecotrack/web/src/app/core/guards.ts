import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

export const authGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isAuthenticated() ? true : inject(Router).parseUrl('/login');
};

/** Pages that only make sense for roles that can write (the API enforces this too; the guard just avoids dead ends). */
export const writerGuard: CanActivateFn = () => (inject(AuthService).canWrite() ? true : inject(Router).parseUrl('/'));

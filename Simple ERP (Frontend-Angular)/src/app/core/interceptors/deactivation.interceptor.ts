import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { AuthService } from '../services/auth.service';

export const deactivationInterceptor: HttpInterceptorFn = (req, next) => {
  const router = inject(Router);
  const authService = inject(AuthService);

  // A failed login/register call must not tear down an existing session.
  const isAuthRequest = req.url.toLowerCase().includes('/api/auth/');

  return next(req).pipe(
    catchError((error: HttpErrorResponse) => {
      // Logout only when authentication itself is invalid/expired.
      // 403 means "authenticated but not allowed" — keep the session and let
      // the error interceptor show an access-denied message.
      if (error.status === 401 && !isAuthRequest) {
        authService.logout();
        router.navigate(['/login']);
      }

      return throwError(() => error);
    })
  );
};

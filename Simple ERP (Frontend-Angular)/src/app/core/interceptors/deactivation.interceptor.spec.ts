import { HttpErrorResponse, HttpRequest } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { throwError } from 'rxjs';
import { AuthService } from '../services/auth.service';
import { deactivationInterceptor } from './deactivation.interceptor';

describe('deactivationInterceptor', () => {
  let auth: jasmine.SpyObj<Pick<AuthService, 'logout'>>;
  let router: jasmine.SpyObj<Pick<Router, 'navigate'>>;

  const request = (url: string) => new HttpRequest('GET', url);

  const runInterceptor = (req: HttpRequest<unknown>, status: number): any => {
    let caught: any;
    TestBed.runInInjectionContext(() =>
      deactivationInterceptor(req, () =>
        throwError(() => new HttpErrorResponse({ status, statusText: 'Error' }))
      )
    ).subscribe({
      error: (error) => (caught = error),
    });
    return caught;
  };

  beforeEach(() => {
    auth = jasmine.createSpyObj<Pick<AuthService, 'logout'>>('AuthService', ['logout']);
    router = jasmine.createSpyObj<Pick<Router, 'navigate'>>('Router', ['navigate']);

    TestBed.configureTestingModule({
      providers: [
        { provide: AuthService, useValue: auth },
        { provide: Router, useValue: router },
      ],
    });
  });

  it('logs out and redirects to login on 401 from a protected API request', () => {
    const error = runInterceptor(request('/api/orders'), 401);

    expect(error.status).toBe(401);
    expect(auth.logout).toHaveBeenCalledTimes(1);
    expect(router.navigate).toHaveBeenCalledOnceWith(['/login']);
  });

  it('preserves the session on 403 (authenticated but not allowed)', () => {
    const error = runInterceptor(request('/api/orders'), 403);

    expect(error.status).toBe(403);
    expect(auth.logout).not.toHaveBeenCalled();
    expect(router.navigate).not.toHaveBeenCalled();
  });

  it('preserves an existing session when an auth request itself returns 401', () => {
    const error = runInterceptor(request('/api/Auth/login'), 401);

    expect(error.status).toBe(401);
    expect(auth.logout).not.toHaveBeenCalled();
    expect(router.navigate).not.toHaveBeenCalled();
  });
});

import { HttpInterceptorFn } from '@angular/common/http';

export const authHeaders: HttpInterceptorFn = (request, next) => {
  const isApiRequest = request.url.startsWith('/api/');
  return next(isApiRequest && !['GET', 'HEAD', 'OPTIONS'].includes(request.method)
    ? request.clone({ setHeaders: { 'X-ZL-Request': '1' } })
    : request);
};

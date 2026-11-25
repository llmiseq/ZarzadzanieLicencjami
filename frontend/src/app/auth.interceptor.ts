import { HttpInterceptorFn } from '@angular/common/http';

let lastInteraction = Number.NEGATIVE_INFINITY;

export function recordInteractiveActivity() {
  lastInteraction = performance.now();
}

// Nagłówek żądań modyfikujących jest niezależny od sygnału aktywności sesji.
export const authHeaders: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith('/api/')) return next(request);
  const headers:Record<string,string> = {};
  if (!['GET', 'HEAD', 'OPTIONS'].includes(request.method)) headers['X-ZL-Request'] = '1';
  if (performance.now() - lastInteraction < 2_000) headers['X-ZL-Interactive'] = '1';
  return next(request.clone({ setHeaders: headers }));
};

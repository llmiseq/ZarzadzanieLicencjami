import { bootstrapApplication } from '@angular/platform-browser';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { AppComponent } from './app/app.component';
import { authHeaders } from './app/auth.interceptor';
bootstrapApplication(AppComponent, { providers: [provideHttpClient(withInterceptors([authHeaders]))] }).catch(error => console.error(error));

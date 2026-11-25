import { bootstrapApplication } from '@angular/platform-browser';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { AppComponent } from './app/app.component';
import { authHeaders } from './app/auth.interceptor';
import { isTutorialPreview, tutorialPreviewApi } from './app/tutorial-preview';
import { environment } from './environments/environment';

// Ramka ma własny adres API i interceptor, który odpowiada wyłącznie z pamięci.
if (isTutorialPreview) environment.apiUrl = '/tutorial-preview-api';
bootstrapApplication(AppComponent, {
  providers: [provideHttpClient(withInterceptors(isTutorialPreview ? [tutorialPreviewApi] : [authHeaders]))]
}).catch(error => console.error(error));

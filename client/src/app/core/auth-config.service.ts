import { HttpClient } from '@angular/common/http';
import { Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthConfigDto } from './models';

@Injectable({ providedIn: 'root' })
export class AuthConfigService {
  private readonly _config = signal<AuthConfigDto>({ googleClientId: null, devLoginEnabled: false });
  readonly config = this._config.asReadonly();

  constructor(private readonly http: HttpClient) {}

  async load(): Promise<void> {
    try {
      const config = await firstValueFrom(this.http.get<AuthConfigDto>('/api/auth/config'));
      this._config.set(config);
    } catch {
      // Leaves the safe default (no Google button, no dev-login form) if this fails.
    }
  }
}

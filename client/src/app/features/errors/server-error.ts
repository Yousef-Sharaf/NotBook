import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { ErrorPage } from './error-page';

@Component({
  selector: 'nb-server-error',
  imports: [RouterLink, MatButtonModule, MatIconModule, ErrorPage],
  template: `
    <nb-error-page
      code="500"
      title="Something went wrong on our side"
      message="It's not you. Reloading usually fixes it — if not, give us a minute and try again."
    >
      <button mat-flat-button type="button" (click)="reload()"><mat-icon>refresh</mat-icon>Reload</button>
      <a mat-stroked-button routerLink="/"><mat-icon>home</mat-icon>Back home</a>
    </nb-error-page>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ServerError {
  protected reload(): void {
    window.location.reload();
  }
}

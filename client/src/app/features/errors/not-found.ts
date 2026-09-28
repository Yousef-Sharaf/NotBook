import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { ErrorPage } from './error-page';

@Component({
  selector: 'nb-not-found',
  imports: [RouterLink, MatButtonModule, MatIconModule, ErrorPage],
  template: `
    <nb-error-page
      code="404"
      title="This page took a break"
      message="We couldn't find what you were looking for. The link may be old, or the session may have ended."
    >
      <a mat-flat-button routerLink="/"><mat-icon>home</mat-icon>Back home</a>
      <a mat-stroked-button routerLink="/join"><mat-icon>login</mat-icon>Join a session</a>
    </nb-error-page>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class NotFound {}

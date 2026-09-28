import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { safeReturnUrl } from './core/navigation';
import { PASSWORD_RULES, passwordPolicyValidator } from './features/auth/password-rules';
import { FormControl } from '@angular/forms';

describe('App shell', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])]
    }).compileComponents();
  });

  it('creates the app', () => {
    const fixture = TestBed.createComponent(App);
    expect(fixture.componentInstance).toBeTruthy();
  });

  it('renders the brand and a skip link', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.brand')?.textContent).toContain('NotBook');
    expect(el.querySelector('a.nb-skip-link')?.getAttribute('href')).toBe('#main');
  });

  it('offers sign-in when signed out', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Sign in');
  });
});

describe('safeReturnUrl', () => {
  it('allows same-app paths', () => {
    expect(safeReturnUrl('/stats')).toBe('/stats');
  });

  it.each(['//evil.com', 'https://evil.com', 'javascript:alert(1)', '/\\evil.com', '/login', ''])('rejects %s', (url) => {
    expect(safeReturnUrl(url)).toBe('/');
  });
});

describe('password policy', () => {
  it('matches the server rules', () => {
    expect(passwordPolicyValidator(new FormControl('abc12345'))).toBeNull();
    expect(passwordPolicyValidator(new FormControl('abcdefgh'))).toEqual({ passwordPolicy: true });
    expect(passwordPolicyValidator(new FormControl('12345678'))).toEqual({ passwordPolicy: true });
    expect(passwordPolicyValidator(new FormControl('a1'))).toEqual({ passwordPolicy: true });
  });

  it('lists three rules', () => {
    expect(PASSWORD_RULES.length).toBe(3);
  });
});

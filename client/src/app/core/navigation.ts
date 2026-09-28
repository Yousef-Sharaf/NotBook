// Only same-app paths are allowed as post-login redirects: "/stats" yes;
// "//evil.com", "https://evil.com", "javascript:" no (open-redirect protection).
export function safeReturnUrl(url: string | null | undefined, fallback = '/'): string {
  if (!url || !url.startsWith('/') || url.startsWith('//') || url.startsWith('/\\')) return fallback;
  if (url.startsWith('/login') || url.startsWith('/register')) return fallback;
  return url;
}

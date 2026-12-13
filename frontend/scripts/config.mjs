import { mkdirSync, writeFileSync } from 'node:fs';

const environment = process.env.APP_ENVIRONMENT ?? 'development';
const production = environment === 'production' || process.env.VERCEL_ENV === 'production';
const apiUrl = process.env.API_BASE_URL ?? (production ? '' : 'http://localhost:5000');
const hubUrl = process.env.SIGNALR_HUB_URL ?? (apiUrl ? apiUrl.replace(/\/$/, '') + '/hubs/challenge' : '');

for (const value of [apiUrl, hubUrl]) {
  const url = new URL(value);
  const loopback = ['localhost', '127.0.0.1', '[::1]'].includes(url.hostname);
  if (url.username || url.password || url.search || url.hash ||
      (url.protocol !== 'https:' && (production || url.protocol !== 'http:' || !loopback))) {
    throw new Error('Configure HTTPS public endpoints for production or loopback endpoints for development.');
  }
}
mkdirSync('public', { recursive: true });
writeFileSync('public/runtime-config.json', JSON.stringify({ apiUrl: apiUrl.replace(/\/$/, ''), hubUrl, environment }));

import { Injectable, signal } from '@angular/core';
import { Tokens } from './models';

interface Config { apiUrl: string; hubUrl: string; environment: string }
type Role = 'admin' | 'participant' | 'public';
type RequestOptions = { method?: string; body?: unknown; role?: Role; signal?: AbortSignal; binary?: boolean };
const refreshKey = 'soul.admin.refresh';
const participantKey = 'soul.participant';

export class ApiError extends Error {
  constructor(public readonly status: number, message: string) { super(message); }
}

export function errorText(error: unknown) {
  return error instanceof Error ? error.message : 'Something went wrong. Please try again.';
}

export function query(parameters: Record<string, string | number | null | undefined>) {
  const items = Object.entries(parameters).filter((entry): entry is [string, string | number] => entry[1] != null && entry[1] !== '');
  return items.length ? '?' + new URLSearchParams(items.map(([key, value]) => [key, String(value)])).toString() : '';
}

export function recoveryToken() {
  const bytes = crypto.getRandomValues(new Uint8Array(32));
  return btoa(String.fromCharCode(...bytes)).replaceAll('+', '-').replaceAll('/', '_').replaceAll('=', '');
}

@Injectable({ providedIn: 'root' })
export class Api {
  private configuration?: Promise<Config>;
  private refreshTask?: Promise<string | null>;
  private tokens?: Tokens;
  readonly username = signal('');
  readonly invitations = new Map<string, string>();

  config(): Promise<Config> {
    return this.configuration ??= fetch('/runtime-config.json', {cache: 'no-store'}).then(response => {
      if (!response.ok) throw new Error('The application configuration is unavailable.');
      return response.json() as Promise<Config>;
    }).catch(error => { this.configuration = undefined; throw error; });
  }

  saveAdmin(tokens: Tokens) {
    this.tokens = tokens;
    sessionStorage.setItem(refreshKey, tokens.refreshToken);
    this.username.set(tokens.username);
  }

  clearAdmin() {
    this.tokens = undefined;
    sessionStorage.removeItem(refreshKey);
    this.invitations.clear();
    this.username.set('');
  }

  participantToken() { return sessionStorage.getItem(participantKey); }
  setParticipant(token: string) { sessionStorage.setItem(participantKey, token); }
  clearParticipant() { sessionStorage.removeItem(participantKey); }

  async adminToken(force = false): Promise<string | null> {
    if (!force && this.tokens && Date.parse(this.tokens.expiresAt) > Date.now() + 20_000) return this.tokens.accessToken;
    if (this.refreshTask) return this.refreshTask;
    const refreshToken = sessionStorage.getItem(refreshKey);
    if (!refreshToken) return null;
    this.refreshTask = this.request<Tokens>('auth/refresh', { role: 'public', method: 'POST', body: { refreshToken } })
      .then(tokens => { this.saveAdmin(tokens); return tokens.accessToken; })
      .catch(error => {
        if (error instanceof ApiError && error.status === 401) { this.clearAdmin(); return null; }
        throw error;
      }).finally(() => { this.refreshTask = undefined; });
    return this.refreshTask;
  }

  async request<T>(path: string, options: RequestOptions = {}): Promise<T> {
    const { apiUrl } = await this.config();
    const role = options.role ?? 'admin';
    const send = async (token: string | null) => {
      if (role !== 'public' && !token) throw new ApiError(401, 'Your session has expired.');
      const headers = new Headers();
      if (token) headers.set('Authorization', 'Bearer ' + token);
      if (options.body !== undefined) headers.set('Content-Type', 'application/json');
      return fetch(apiUrl + '/api/v1/' + path, {
        method: options.method ?? 'GET', headers, credentials: 'omit', cache: 'no-store', referrerPolicy: 'no-referrer',
        body: options.body === undefined ? undefined : JSON.stringify(options.body), signal: options.signal,
      });
    };
    let response: Response;
    try {
      response = await send(role === 'public' ? null : role === 'participant' ? this.participantToken() : await this.adminToken());
      if (response.status === 401 && role === 'admin') response = await send(await this.adminToken(true));
    } catch (error) {
      if (error instanceof TypeError) throw new ApiError(0, 'Could not connect. Check your connection and try again.');
      throw error;
    }
    if (!response.ok) {
      const problem: { detail?: string } = await response.json().catch(() => ({}));
      const messages: Record<number, string> = {
        401: 'The credentials or session could not be verified.', 403: 'This information is currently private.',
        404: 'This information is unavailable.', 429: 'Too many requests. Give it a moment and try again.',
      };
      throw new ApiError(response.status, problem.detail ?? messages[response.status] ?? 'The request could not be completed.');
    }
    if (options.binary) return await response.blob() as T;
    if (response.status === 204) return undefined as T;
    return response.json() as Promise<T>;
  }

  get<T>(path: string, role: Role = 'admin') { return this.request<T>(path, { role }); }
  post<T>(path: string, body?: unknown, role: Role = 'admin') {
    return this.request<T>(path, { method: 'POST', body, role });
  }
  put<T>(path: string, body: unknown) { return this.request<T>(path, { method: 'PUT', body }); }
}

import { inject } from '@angular/core';
import { CanActivateFn, Router, Routes } from '@angular/router';
import { Api } from './core/api';

export const adminGuard: CanActivateFn = async (_route, state) => {
  const api = inject(Api);
  const router = inject(Router);
  try { if (await api.adminToken()) return true; } catch { /* Login presents connection recovery. */ }
  return router.createUrlTree(['/admin/login'], { queryParams: { next: state.url } });
};

const info = () => import('./features/public/info').then(m => m.Info);
const participant = () => import('./features/participant/participant').then(m => m.Participant);

export const routes: Routes = [
  { path: '', pathMatch: 'full', title: 'Soul Challenge | Discover the person within', loadComponent: () => import('./features/public/landing').then(m => m.Landing) },
  { path: 'privacy', title: 'Privacy | Soul Challenge', loadComponent: info, data: { page: 'privacy' } },
  { path: 'terms', title: 'Terms | Soul Challenge', loadComponent: info, data: { page: 'terms' } },
  { path: 'help', title: 'Help | Soul Challenge', loadComponent: info, data: { page: 'help' } },
  { path: 'join', title: 'Join | Soul Challenge', loadComponent: participant },
  { path: 'join/:invitationToken', title: 'Join | Soul Challenge', loadComponent: participant },
  { path: 'challenge', title: 'Reflection | Soul Challenge', loadComponent: participant },
  { path: 'challenge/completed', title: 'Completed | Soul Challenge', loadComponent: participant },
  { path: 'challenge/results', title: 'Results | Soul Challenge', loadComponent: participant },
  { path: 'admin/login', title: 'Administrator login | Soul Challenge', loadComponent: () => import('./features/public/login').then(m => m.Login) },
  { path: 'admin', canActivate: [adminGuard], loadChildren: () => import('./features/admin/admin.routes').then(m => m.adminRoutes) },
  { path: 'not-found', title: 'Page unavailable | Soul Challenge', loadComponent: info, data: { page: 'not-found' } },
  { path: '**', redirectTo: 'not-found' },
];

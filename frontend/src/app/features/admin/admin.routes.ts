import { Routes } from '@angular/router';

const library = () => import('./library').then(m => m.Library);
export const adminRoutes: Routes = [{
  path: '', loadComponent: () => import('./shell').then(m => m.AdminShell), children: [
    { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
    { path: 'dashboard', title: 'Dashboard | Soul Challenge', loadComponent: () => import('./dashboard').then(m => m.DashboardPage) },
    { path: 'challenges/create', title: 'Create challenge | Soul Challenge', loadComponent: () => import('./create').then(m => m.Create) },
    { path: 'challenges/:id/live', title: 'Live session | Soul Challenge', loadComponent: () => import('./challenge').then(m => m.ChallengePage), data: { live: true } },
    { path: 'challenges/:id/report', title: 'Report | Soul Challenge', loadComponent: () => import('./report').then(m => m.Report) },
    { path: 'challenges/:id', title: 'Challenge | Soul Challenge', loadComponent: () => import('./challenge').then(m => m.ChallengePage) },
    { path: 'challenges', title: 'Challenges | Soul Challenge', loadComponent: () => import('./challenge-table').then(m => m.ChallengesPage) },
    { path: 'reports', title: 'Reports | Soul Challenge', loadComponent: library, data: { page: 'reports' } },
    { path: 'question-bank/create', title: 'New question | Soul Challenge', loadComponent: () => import('./question-editor').then(m => m.QuestionEditor) },
    { path: 'question-bank/:id/edit', title: 'Edit question | Soul Challenge', loadComponent: () => import('./question-editor').then(m => m.QuestionEditor) },
    { path: 'question-bank', title: 'Question bank | Soul Challenge', loadComponent: library, data: { page: 'questions' } },
    { path: 'templates', title: 'Templates | Soul Challenge', loadComponent: library, data: { page: 'templates' } },
    { path: 'settings', title: 'Settings | Soul Challenge', loadComponent: library, data: { page: 'settings' } },
    { path: 'security', title: 'Security | Soul Challenge', loadComponent: library, data: { page: 'security' } },
    { path: 'audit-logs', title: 'Audit log | Soul Challenge', loadComponent: library, data: { page: 'audit' } },
  ],
}];

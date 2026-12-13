import { A11yModule } from '@angular/cdk/a11y';
import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { LucideActivity as Activity, LucideBookOpenCheck as BookOpenCheck, LucideClipboardList as ClipboardList, LucideFileChartColumnIncreasing as FileBarChart2, LucideHistory as History, LucideLayoutDashboard as LayoutDashboard, LucideLayoutTemplate as LayoutTemplate, LucideLogOut as LogOut, LucideMenu as Menu, LucidePlus as Plus, LucideSettings2 as Settings2, LucideShieldCheck as ShieldCheck, LucideX as X } from '@lucide/angular';
import { LucideDynamicIcon } from '@lucide/angular';
import { Api, ApiError, errorText } from '../../core/api';
import { Brand } from '../../shared/brand';

@Component({ imports: [A11yModule, RouterOutlet, RouterLink, RouterLinkActive, Brand, LucideDynamicIcon], templateUrl: './shell.html', styleUrl: './shell.scss' })
export class AdminShell {
  readonly api = inject(Api);
  private readonly router = inject(Router);
  readonly open = signal(false);
  readonly error = signal('');
  readonly icons = { Activity, LogOut, Menu, Plus, X };
  readonly management = [
    { title: 'Overview', path: 'dashboard', icon: LayoutDashboard },
    { title: 'Challenges', path: 'challenges', icon: ClipboardList },
    { title: 'Reports', path: 'reports', icon: FileBarChart2 },
    { title: 'Question bank', path: 'question-bank', icon: BookOpenCheck },
    { title: 'Templates', path: 'templates', icon: LayoutTemplate },
  ];
  readonly configuration = [
    { title: 'Settings', path: 'settings', icon: Settings2 },
    { title: 'Security', path: 'security', icon: ShieldCheck },
    { title: 'Audit log', path: 'audit-logs', icon: History },
  ];
  async logout() {
    this.error.set('');
    try {
      await this.api.post('auth/logout');
      this.api.clearAdmin();
      await this.router.navigate(['/admin/login'], {replaceUrl: true});
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) {
        this.api.clearAdmin();
        await this.router.navigate(['/admin/login'], {replaceUrl: true});
      } else this.error.set(errorText(error));
    }
  }
}

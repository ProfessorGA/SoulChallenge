import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { ChartConfiguration } from 'chart.js';
import { LucideActivity as Activity, LucideCalendarDays as CalendarDays, LucideCircleCheck as CheckCircle2, LucideClipboardList as ClipboardList, LucideClock3 as Clock3, LucideFileClock as FileClock, LucideDynamicIcon, LucidePlus as Plus, LucideRefreshCw as RefreshCw, LucideSend as Send, LucideWifi as Wifi } from '@lucide/angular';
import { Api, errorText } from '../../core/api';
import { Dashboard, label } from '../../core/models';
import { Realtime } from '../../core/realtime';
import { Chart } from '../../shared/chart';
import { ChallengeTable } from './challenge-table';
import { AiPanel } from './ai-panel';

@Component({ imports: [RouterLink, ChallengeTable, Chart, LucideDynamicIcon, AiPanel], templateUrl: './dashboard.html', styleUrl: './dashboard.scss' })
export class DashboardPage {
  private readonly api = inject(Api);
  readonly details = signal<Dashboard | null>(null);
  readonly error = signal('');
  readonly busy = signal(false);
  readonly reload = signal(0);
  readonly icons = { Plus, RefreshCw };
  readonly label = label;
  readonly tiles = [
    { key: 'total', title: 'Total challenges', icon: ClipboardList },
    { key: 'waiting', title: 'Waiting to join', icon: CalendarDays },
    { key: 'online', title: 'Online now', icon: Wifi },
    { key: 'active', title: 'Active assessments', icon: Activity },
    { key: 'submitted', title: 'Submitted', icon: Send },
    { key: 'awaitingReview', title: 'Awaiting review', icon: FileClock },
    { key: 'completed', title: 'Completed', icon: CheckCircle2 },
    { key: 'expired', title: 'Expired invitations', icon: Clock3 },
  ] as const;
  readonly palette = ['#b8fa76', '#22c78a', '#4ca9ff', '#e7c76a', '#784f42', '#5a8163', '#3979d6'];
  readonly activity = computed<ChartConfiguration>(() => ({
    type: 'line',
    data: { labels: this.details()?.daily.map(row => row.date.slice(5)), datasets: [{
      label: 'Challenges created', data: this.details()?.daily.map(row => row.count) ?? [], borderColor: this.palette[0],
      pointBackgroundColor: this.palette[0], backgroundColor: '#b8fa7622', fill: true, tension: .32,
    }] },
    options: { maintainAspectRatio: false, plugins: { legend: { display: false } }, scales: {
      x: { grid: { color: '#1d2d23' }, ticks: { color: '#9cac9d' } },
      y: { beginAtZero: true, grid: { color: '#23332a' }, ticks: { color: '#9cac9d', precision: 0 } },
    } },
  }));
  readonly statusChart = computed<ChartConfiguration>(() => ({
    type: 'doughnut', data: { labels: this.details()?.distribution.map(row => label(row.status)), datasets: [{
      data: this.details()?.distribution.map(row => row.count) ?? [], backgroundColor: this.palette, borderColor: '#101813', borderWidth: 2,
    }] },
    options: { maintainAspectRatio: false, plugins: { legend: { display: false } }, cutout: '69%' },
  }));
  readonly coverageChart = computed<ChartConfiguration>(() => ({
    type: 'bar', data: { labels: this.details()?.coverage.map(row => label(row.status)), datasets: [{
      label: 'Responses', data: this.details()?.coverage.map(row => row.count) ?? [], backgroundColor: this.palette, borderRadius: 5,
    }] },
    options: { indexAxis: 'y', maintainAspectRatio: false, plugins: { legend: { display: false } }, scales: {
      x: { beginAtZero: true, ticks: { color: '#a3b1a8', precision: 0 }, grid: { color: '#23332a' } }, y: { ticks: { color: '#a3b1a8' } },
    } },
  }));
  private timer?: ReturnType<typeof setTimeout>;
  private readonly realtime = new Realtime(this.api, 'admin', () => {
    clearTimeout(this.timer);
    this.timer = setTimeout(() => { void this.refresh(); }, 400);
  }, 'dashboard');

  constructor() {
    const fallback = setInterval(() => { if (!this.realtime.online()) void this.refresh(); }, 12000);
    inject(DestroyRef).onDestroy(() => { clearTimeout(this.timer); clearInterval(fallback); this.realtime.stop(); });
    void this.refresh();
    void this.realtime.start();
  }

  async refresh() {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try { this.details.set(await this.api.get<Dashboard>('admin/dashboard')); this.reload.update(value => value + 1); }
    catch (error) { this.error.set(errorText(error)); }
    finally { this.busy.set(false); }
  }
}

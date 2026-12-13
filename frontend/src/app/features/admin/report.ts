import { DatePipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import type { ChartConfiguration } from 'chart.js';
import { LucideArrowLeft as ArrowLeft, LucideCircleCheck as CheckCircle2, LucideDownload as Download, LucideEye as Eye, LucideFileText as FileText, LucideDynamicIcon, LucidePrinter as Printer, LucideRefreshCw as RefreshCw } from '@lucide/angular';
import { Api, ApiError, errorText } from '../../core/api';
import { ReportView, label } from '../../core/models';
import { Realtime } from '../../core/realtime';
import { Chart } from '../../shared/chart';

@Component({ imports: [RouterLink, ReactiveFormsModule, DatePipe, LucideDynamicIcon, Chart], templateUrl: './report.html', styleUrl: './report.scss' })
export class Report {
  private readonly api = inject(Api);
  private readonly fb = inject(FormBuilder).nonNullable;
  readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id')!;
  readonly data = signal<ReportView | null>(null);
  readonly pending = signal(false);
  readonly error = signal('');
  readonly message = signal('');
  readonly busy = signal(false);
  readonly note = this.fb.control('', [Validators.required, Validators.maxLength(3000)]);
  readonly duration = this.fb.control(60, [Validators.required, Validators.min(15), Validators.max(600)]);
  readonly revealRemaining = signal(0);
  readonly label = label;
  readonly icons = { ArrowLeft, CheckCircle2, Download, Eye, FileText, Printer, RefreshCw };
  readonly hasIndices = computed(() => this.data()?.report.content.dimensions.some(value => value.index != null) ?? false);
  readonly radar = computed<ChartConfiguration>(() => ({
    type: 'radar',
    data: { labels: this.data()?.report.content.dimensions.map(value => label(value.category)), datasets: [{
      label: 'Questionnaire index', data: this.data()?.report.content.dimensions.map(value => value.index) ?? [],
      borderColor: '#b8fa76', backgroundColor: '#b8fa7622', borderWidth: 2, pointBackgroundColor: '#b8fa76', spanGaps: false,
    }] },
    options: { maintainAspectRatio: false, plugins: { legend: { display: false } }, scales: {
      r: { min: 0, max: 100, grid: { color: '#405248' }, angleLines: { color: '#354a3c' }, ticks: { display: false },
        pointLabels: { color: '#c8d4c7', font: { size: 10 } } },
    } },
  }));
  readonly bars = computed<ChartConfiguration>(() => ({
    type: 'bar', data: { labels: this.data()?.report.content.dimensions.filter(dimension => dimension.presented).map(value => label(value.category)),
      datasets: [{ label: 'Answered', data: this.data()?.report.content.dimensions.filter(dimension => dimension.presented).map(value => value.answered) ?? [], backgroundColor: '#22c78a', borderRadius: 4 },
        { label: 'Presented', data: this.data()?.report.content.dimensions.filter(dimension => dimension.presented).map(value => value.presented) ?? [], backgroundColor: '#3979d6', borderRadius: 4 }] },
    options: { maintainAspectRatio: false, indexAxis: 'y', plugins: { legend: { labels: { color: '#cad8ce' } } }, scales: {
      x: { beginAtZero: true, grid: { color: '#405248' }, ticks: { precision: 0, color: '#c8d4c7' } },
      y: { ticks: { color: '#c8d4c7' }, grid: { display: false } } } },
  }));
  private live = new Realtime(this.api, 'admin', () => { void this.load(); }, this.id);
  private epoch = 0;
  private operation = 0;
  private hadDuration = false;

  constructor() {
    const clock = setInterval(() => {
      const reveal = this.data()?.reveal;
      if (reveal?.active && reveal.expiresAt) {
        this.revealRemaining.set(Math.max(0, Math.ceil((Date.parse(reveal.expiresAt) - Date.parse(reveal.serverTime) - (performance.now() - this.epoch)) / 1000)));
      } else this.revealRemaining.set(0);
    }, 300);
    const poll = setInterval(() => { if (this.pending() || !this.live.online()) void this.load(); }, 4000);
    inject(DestroyRef).onDestroy(() => { clearInterval(clock); clearInterval(poll); this.live.stop(); });
    void this.load();
    void this.live.start();
  }

  async load() {
    const operation = ++this.operation;
    try {
      const data = await this.api.get<ReportView>('admin/reports/' + this.id);
      if (operation !== this.operation) return;
      this.epoch = performance.now();
      this.data.set(data);
      this.pending.set(false);
      this.error.set('');
      if (!this.hadDuration) { this.duration.setValue(data.challenge.revealSeconds); this.hadDuration = true; }
    } catch (error) {
      if (operation !== this.operation) return;
      if (error instanceof ApiError && error.status === 404) this.pending.set(true);
      else this.error.set(errorText(error));
    }
  }

  async act(action: 'analyse' | 'notes' | 'review' | 'reveal' | 'revoke-reveal', body?: unknown) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const path = ['reveal', 'revoke-reveal'].includes(action) ? 'admin/challenges/' : 'admin/reports/';
      await this.api.post(path + this.id + '/' + action, body);
      if (action === 'notes') { this.note.reset(); this.message.set('Review note saved.'); }
      if (action === 'review') this.message.set('Review decision saved.');
      if (action === 'reveal') this.message.set('Participant result access is open.');
      if (action === 'revoke-reveal') this.message.set('Participant result access revoked.');
      await this.load();
    } catch (error) { this.error.set(errorText(error)); }
    finally { this.busy.set(false); }
  }

  async pdf() {
    try {
      const file = await this.api.request<Blob>('admin/reports/' + this.id + '/pdf', { binary: true });
      const url = URL.createObjectURL(file);
      const link = document.createElement('a');
      link.href = url;
      link.download = 'SoulChallenge_Report_SC-' + this.data()?.challenge.createdAt.slice(0, 4) + '-' + this.id.slice(0, 8) + '.pdf';
      link.click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (error) { this.error.set(errorText(error)); }
  }

  print() { window.print(); }
}

import { DatePipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import type { ChartConfiguration } from 'chart.js';
import { LucideArrowLeft as ArrowLeft, LucideCircleCheck as CheckCircle2, LucideDownload as Download, LucideEye as Eye, LucideFileText as FileText, LucideDynamicIcon, LucidePrinter as Printer, LucideRefreshCw as RefreshCw } from '@lucide/angular';
import { Api, ApiError, errorText } from '../../core/api';
import { Language, ReportView, label } from '../../core/models';
import { Realtime } from '../../core/realtime';
import { Chart } from '../../shared/chart';
import { LanguageSwitch } from '../../shared/language-switch';
import { SummaryView, dimensionName } from '../../shared/summary-view';

@Component({ imports: [RouterLink, ReactiveFormsModule, DatePipe, LucideDynamicIcon, Chart, LanguageSwitch, SummaryView], templateUrl: './report.html', styleUrl: './report.scss' })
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
  readonly language = signal<Language>('en');
  readonly draft = computed(() => this.data()?.revisions.find(item => item.id === this.data()?.report.draftRevisionId));
  readonly commentary = this.fb.group({
    en: ['', [Validators.required, Validators.maxLength(3000)]],
    ml: ['', [Validators.required, Validators.maxLength(3000)]],
  });
  private lastDraft = '';
  readonly duration = this.fb.control(60, [Validators.required, Validators.min(15), Validators.max(600)]);
  readonly revealRemaining = signal(0);
  readonly label = label;
  readonly icons = { ArrowLeft, CheckCircle2, Download, Eye, FileText, Printer, RefreshCw };
  readonly evidence = computed(() => Object.fromEntries((this.data()?.report.content.evidence ?? []).map(item => [item.reference, item])));
  readonly dimensionRows = computed(() => {
    const content = this.data()?.report.content;
    return content?.soulSummary?.coverage.map(row => ({ ...row, name: dimensionName(row.dimension, this.language()) })) ??
      content?.dimensions.filter(d => d.presented).map(row => ({ ...row, name: label(row.category) })) ?? [];
  });
  readonly bars = computed<ChartConfiguration>(() => ({
    type: 'bar', data: { labels: this.dimensionRows().map(value => value.name),
      datasets: [{ label: 'Answered', data: this.dimensionRows().map(value => value.answered), backgroundColor: '#22c78a', borderRadius: 4 },
        { label: 'Presented', data: this.dimensionRows().map(value => value.presented), backgroundColor: '#3979d6', borderRadius: 4 }] },
    options: { maintainAspectRatio: false, indexAxis: 'y', plugins: { legend: { labels: { color: '#cad8ce' } } }, scales: {
      x: { beginAtZero: true, grid: { color: '#405248' }, ticks: { precision: 0, color: '#c8d4c7' } },
      y: { ticks: { color: '#c8d4c7' }, grid: { display: false } } } },
  }));
  readonly prioritiesChart = computed<ChartConfiguration>(() => {
    const entries = this.data()?.report.content.soulSummary?.priorities.slice(0, 8) ?? [];
    return {
      type: 'bar', data: { labels: entries.map(p => p.label[this.language()]),
        datasets: [{ label: 'Answered items', data: entries.map(p => p.items), backgroundColor: '#22c78a', borderRadius: 4 }] },
      options: { maintainAspectRatio: false, indexAxis: 'y', plugins: { legend: { display: false } },
        scales: { x: { beginAtZero: true, max: this.data()?.report.content.answered || 1, ticks: { precision: 0, color: '#c8d4c7' } },
          y: { ticks: { color: '#c8d4c7' } } } },
    };
  });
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
      if (data.report.draftRevisionId && this.lastDraft !== data.report.draftRevisionId) {
        this.lastDraft = data.report.draftRevisionId;
        const commentary = data.revisions.find(item => item.id === this.lastDraft)?.commentary;
        this.commentary.reset({ en: commentary?.en ?? '', ml: commentary?.ml ?? '' });
      }
      this.pending.set(false);
      this.error.set('');
      if (!this.hadDuration) { this.duration.setValue(data.challenge.revealSeconds); this.hadDuration = true; }
    } catch (error) {
      if (operation !== this.operation) return;
      if (error instanceof ApiError && error.status === 404) this.pending.set(true);
      else this.error.set(errorText(error));
    }
  }

  async act(action: 'analyse' | 'notes' | 'review' | 'reveal' | 'revoke-reveal' | 'commentary', body?: unknown) {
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
      if (action === 'commentary') this.message.set('New draft revision saved. Review it before approving.');
      await this.load();
    } catch (error) { this.error.set(errorText(error)); }
    finally { this.busy.set(false); }
  }

  async pdf(language: Language = 'en') {
    try {
      const file = await this.api.request<Blob>('admin/reports/' + this.id + '/pdf?language=' + language, { binary: true });
      const url = URL.createObjectURL(file);
      const link = document.createElement('a');
      link.href = url;
      link.download = 'SoulChallenge_Report_SC-' + this.data()?.challenge.createdAt.slice(0, 4) + '-' + this.id.slice(0, 8) + '-' + language + '.pdf';
      link.click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (error) { this.error.set(errorText(error)); }
  }

  print() { window.print(); }
}

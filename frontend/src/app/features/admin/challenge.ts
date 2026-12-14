import { DatePipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideActivity as Activity, LucideArrowLeft as ArrowLeft, LucideArrowRight as ArrowRight, LucideClipboard as Clipboard, LucideFileText as FileText, LucideDynamicIcon, LucideRadio as Radio, LucideRefreshCw as RefreshCw, LucideShieldCheck as ShieldCheck } from '@lucide/angular';
import { Api, errorText } from '../../core/api';
import { ChallengeDetail, Invitation, Language, label } from '../../core/models';
import { Realtime } from '../../core/realtime';
import { copyLink, secondsRemaining } from '../../core/interaction';
import { LanguageSwitch } from '../../shared/language-switch';
import { SummaryView } from '../../shared/summary-view';


@Component({ imports: [RouterLink, DatePipe, LucideDynamicIcon, LanguageSwitch, SummaryView], templateUrl: './challenge.html',
  styles: ['.details-grid{display:grid;grid-template-columns:1.25fr 1fr;gap:12px}.wide{grid-column:1/-1}.detail-stats{display:grid;grid-template-columns:repeat(auto-fit,minmax(120px,1fr));gap:12px}.detail-stats div{display:grid;padding:10px;border:1px solid var(--line);border-radius:8px}.detail-stats strong{font:650 22px var(--display);color:var(--lime)}.live-answer{padding:12px 0;border-bottom:1px solid var(--line)}@media(max-width:700px){.details-grid{grid-template-columns:1fr}}'] })
export class ChallengePage {
  private readonly api = inject(Api);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  readonly id = this.route.snapshot.paramMap.get('id')!;
  readonly liveMode = !!this.route.snapshot.data['live'];
  readonly details = signal<ChallengeDetail | null>(null);
  readonly invite = signal(this.api.invitations.get(this.id) ?? '');
  readonly error = signal('');
  readonly message = signal('');
  readonly busy = signal(false);
  readonly time = signal(0);
  readonly elapsed = signal(0);
  readonly paused = signal(false);
  readonly previewLanguage = signal<Language>('en');
  readonly label = label;
  readonly icons = { Activity, ArrowLeft, ArrowRight, Clipboard, FileText, Radio, RefreshCw, ShieldCheck };
  private operation = 0;
  private base = performance.now();
  private refreshTimer?: ReturnType<typeof setTimeout>;
  private readonly realtime = new Realtime(this.api, 'admin', event => {
    if (event === 'ConsentUpdated') {
      this.operation++;
      this.details.update(value => value ? {...value, answers: [], currentQuestion: undefined, preliminary: undefined, preliminaryAi: undefined} : null);
    }
    clearTimeout(this.refreshTimer);
    this.refreshTimer = setTimeout(() => void this.load(), 180);
  }, this.id);
  readonly online = this.realtime.online;

  constructor() {
    const tick = setInterval(() => {
      const data = this.details();
      if (data) {
        const delta = performance.now() - this.base;
        if (data.currentDeadline) this.time.set(secondsRemaining(data.currentDeadline, data.serverTime, delta));
        this.elapsed.set(data.elapsedSeconds + (data.challenge.status === 'InProgress' ? Math.floor(delta / 1000) : 0));
      }
    }, 250);
    const poll = setInterval(() => { void this.load(); }, 5000);
    inject(DestroyRef).onDestroy(() => { clearInterval(tick); clearInterval(poll); clearTimeout(this.refreshTimer); this.realtime.stop(); });
    void this.load();
    void this.realtime.start();
  }

  async load() {
    const run = ++this.operation;
    try {
      const data = await this.api.get<ChallengeDetail>('admin/challenges/' + this.id + (this.liveMode ? '/live' : ''));
      if (run !== this.operation) return;
      this.base = performance.now();
      this.details.set(data);
      if (!['WaitingForParticipant', 'Expired'].includes(data.challenge.status)) {
        this.invite.set('');
        this.api.invitations.delete(this.id);
      }
      this.error.set('');
    } catch (error) { if (run === this.operation) this.error.set(errorText(error)); }
  }

  async action(name: string) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.message.set('');
    try {
      const path = 'admin/challenges/' + this.id;
      if (name === 'delete') {
        await this.api.request(path, { method: 'DELETE' });
        this.api.invitations.delete(this.id);
        await this.router.navigate(['/admin/challenges']);
      } else {
        const answer = await this.api.post<Partial<Invitation>>(path + '/' + name);
        if (answer.invitationUrl) {
          this.invite.set(answer.invitationUrl);
          this.api.invitations.set(this.id, answer.invitationUrl);
          this.message.set('New invitation created.');
        }
        await this.load();
      }
    } catch (error) { this.error.set(errorText(error)); }
    finally { this.busy.set(false); }
  }

  async copy() {
    try { await copyLink(this.invite()); this.message.set('Invitation link copied.'); }
    catch (error) { this.error.set(errorText(error)); }
  }
}

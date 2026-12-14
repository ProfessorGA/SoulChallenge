import { Location } from '@angular/common';
import { CdkDrag, CdkDragHandle, CdkDropList, moveItemInArray } from '@angular/cdk/drag-drop';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { LucideArrowDown as ArrowDown, LucideArrowLeft as ArrowLeft, LucideArrowRight as ArrowRight, LucideArrowUp as ArrowUp, LucideCheck as Check, LucideCircleCheck as CheckCircle2, LucideClock3 as Clock3, LucideEye as Eye, LucideGripVertical as Grip, LucideLanguages as Languages, LucideLockKeyhole as LockKeyhole, LucideDynamicIcon, LucideShieldCheck as ShieldCheck, LucideWifiOff as WifiOff } from '@lucide/angular';
import { Api, ApiError, errorText, recoveryToken } from '../../core/api';
import { Language, Question, QuestionType, Results, Session, TimingMode, completeStages, label, terminalStages } from '../../core/models';
import { Localization, malayalamFormat } from '../../core/localization';
import { Realtime } from '../../core/realtime';
import { Brand } from '../../shared/brand';
import { LanguageSwitch } from '../../shared/language-switch';
import { SummaryView } from '../../shared/summary-view';

import { movePriority, secondsRemaining, toggleMultiple } from '../../core/interaction';

@Component({ imports: [Brand, LanguageSwitch, SummaryView, RouterLink, ReactiveFormsModule, LucideDynamicIcon, CdkDrag, CdkDragHandle, CdkDropList], templateUrl: './participant.html', styleUrl: './participant.scss' })
export class Participant {
  private readonly api = inject(Api);
  private readonly route = inject(ActivatedRoute);
  private readonly location = inject(Location);
  private readonly destroy = inject(DestroyRef);
  private readonly fb = inject(FormBuilder).nonNullable;
  readonly locale = inject(Localization);
  readonly t = this.locale.text;
  readonly changingLanguage = signal(false);
  readonly timing = this.fb.control<TimingMode>('Standard');
  readonly invitationEntry = this.route.snapshot.routeConfig?.path?.startsWith('join') === true;
  readonly icons = { ArrowDown, ArrowLeft, ArrowRight, ArrowUp, Check, CheckCircle2, Clock3, Eye, Grip, Languages, LockKeyhole, ShieldCheck, WifiOff };
  readonly label = label;
  readonly state = signal<Session | null>(null);
  readonly results = signal<Results | null>(null);
  readonly busy = signal(false);
  readonly loading = signal(true);
  readonly connected = signal(false);
  readonly selected = signal<string[]>([]);
  readonly error = signal('');
  readonly flash = signal('');
  readonly expiration = signal(0);
  readonly questionTime = signal(0);
  readonly canAnswerTime = computed(() => this.state()?.question?.timed === false || this.questionTime() > 0);
  readonly prefsOpen = signal(false);
  readonly exitOpen = signal(false);
  readonly required = this.fb.group({adult: [false, Validators.requiredTrue], participate: [false, Validators.requiredTrue], shareSubmitted: [false, Validators.requiredTrue], live: [false], ai: [false]});
  readonly prefs = this.fb.group({ live: [false], ai: [false] });
  readonly accommodation = this.fb.control(0);
  readonly done = computed(() => completeStages.includes(this.state()?.status as never));
  readonly ended = computed(() => terminalStages.includes(this.state()?.status as never));
  readonly selectedValid = computed(() => {
    const question = this.state()?.question;
    return !!question && (question.type === 'PriorityRanking' ? this.selected().length === question.options.length : this.selected().length > 0);
  });
  readonly rankOptions = computed(() => {
    const q = this.state()?.question;
    return this.selected().map(id => q?.options.find(option => option.id === id)).filter(option => !!option);
  });

  private readonly realtime = new Realtime(this.api, 'participant', event => {
    if (event === 'ResultAccessRevoked' || event === 'ResultAccessExpired') this.clearResults();
    if (event === 'QuestionTimedOut') this.flash.set(this.t('The previous response window ended.', 'മുമ്പത്തെ ചോദ്യത്തിനുള്ള സമയം അവസാനിച്ചു.'));
    void this.sync();
  });
  readonly live = this.realtime.online;
  private lastUpdate = 0;
  private lastReveal = 0;
  private resultAttempt = '';
  private resultVersion = 0;
  private resultRequest?: AbortController;
  private fetching = false;
  private disposed = false;
  private nextSync = 0;

  constructor() {
    const tick = setInterval(() => this.tick(), 240);
    this.destroy.onDestroy(() => { this.disposed = true; clearInterval(tick); this.resultRequest?.abort(); this.realtime.stop(); });
    void this.enter();
  }

  async enter() {
    this.loading.set(true);
    this.error.set('');
    try {
      const invitationToken = this.route.snapshot.paramMap.get('invitationToken') ?? this.route.snapshot.fragment;
      const path = this.location.path();
      if (invitationToken && (path === '/join' || path.startsWith('/join/'))) {
        const key = 'soul.join.recovery';
        let recoveryKey = sessionStorage.getItem(key);
        if (!recoveryKey) {
          recoveryKey = recoveryToken();
          sessionStorage.setItem(key, recoveryKey);
        }
        const joined = await this.api.post<{ token: string }>('participant/join', { invitationToken, recoveryKey, language: this.locale.language() }, 'public');
        this.api.setParticipant(joined.token);
        sessionStorage.removeItem(key);
        this.location.replaceState('/challenge');
      }
      await this.sync();
      if (this.state() && !this.disposed) void this.realtime.start();
    } catch (error) { this.error.set(this.t(errorText(error), 'സെഷൻ തുറക്കാനായില്ല. വീണ്ടും ശ്രമിക്കുക.')); }
    finally { this.loading.set(false); }
  }

  private async sync() {
    if (this.disposed || this.fetching || !this.api.participantToken()) return;
    this.fetching = true;
    try {
      this.accept(await this.api.get<Session>('participant/session', 'participant'));
      this.connected.set(true);
      if (this.error() === this.t('Connection interrupted. Reconnecting…','ബന്ധം തടസ്സപ്പെട്ടു. വീണ്ടും ബന്ധിപ്പിക്കുന്നു…')) this.error.set('');
    } catch (error) {
      if (this.disposed) return;
      this.connected.set(false);
      if (error instanceof ApiError && error.status === 401) {
        this.api.clearParticipant();
        this.clearResults();
        this.state.set(null);
        this.error.set(this.t('This session is unavailable. Resume from your original browser tab, or start a new challenge from home.',
          'ഈ സെഷൻ ലഭ്യമല്ല. നേരത്തേ ഉപയോഗിച്ച ടാബിൽ തുടരുകയോ ഹോം പേജിൽനിന്ന് പുതിയത് തുടങ്ങുകയോ ചെയ്യുക.'));
      } else this.error.set(this.state() ? this.t('Connection interrupted. Reconnecting…','ബന്ധം തടസ്സപ്പെട്ടു. വീണ്ടും ബന്ധിപ്പിക്കുന്നു…') :
        this.t(errorText(error),'ബന്ധിപ്പിക്കാനായില്ല. വീണ്ടും ശ്രമിക്കുക.'));
    } finally { this.fetching = false; this.nextSync = performance.now() + (this.live() ? 5000 : 1800); }
  }

  private accept(data: Session) {
    if (this.disposed || data.revision < (this.state()?.revision ?? 0)) return;
    const old = this.state();
    if (data.question?.id !== old?.question?.id) {
      this.selected.set(data.question?.type === 'PriorityRanking' ? data.question.options.map(option => option.id) : []);
    }
    this.lastUpdate = performance.now();
    if (data.language && !this.changingLanguage()) this.locale.set(data.language);
    this.state.set(data);
    if (data.question?.timed !== false && data.question) this.questionTime.set(secondsRemaining(data.question.deadline, data.serverTime, 0));
    if (!data.revealExpiresAt) {
      this.clearResults();
      this.resultAttempt = '';
    } else if (this.resultAttempt !== data.revealExpiresAt) {
      this.resultAttempt = data.revealExpiresAt;
      void this.loadResults();
    }
    if (this.done() && !this.results() && this.location.path() !== '/challenge/completed') this.location.replaceState('/challenge/completed');
    else if (!this.done() && this.location.path() !== '/challenge') this.location.replaceState('/challenge');
  }

  private async loadResults() {
    const revision = ++this.resultVersion;
    this.resultRequest?.abort();
    const request = new AbortController();
    this.resultRequest = request;
    try {
      const result = await this.api.request<Results>('participant/results', {role: 'participant', signal: request.signal});
      if (this.disposed || revision !== this.resultVersion) return;
      this.lastReveal = performance.now();
      this.expiration.set(secondsRemaining(result.expiresAt, result.serverTime, 0));
      if (this.expiration() > 0) {
        this.results.set(result);
        this.location.replaceState('/challenge/results');
      }
    } catch (error) {
      if (!request.signal.aborted && (!(error instanceof ApiError) || error.status !== 403)) {
        this.resultAttempt = '';
      }
    } finally {
      if (this.resultRequest === request) this.resultRequest = undefined;
    }
  }

  private clearResults() {
    this.resultRequest?.abort();
    this.resultVersion++;
    this.results.set(null);
    this.expiration.set(0);
    if (this.location.path() === '/challenge/results' && this.done()) this.location.replaceState('/challenge/completed');
  }

  private tick() {
    const now = performance.now();
    const state = this.state();
    const results = this.results();
    if (results) {
      const remaining = secondsRemaining(results.expiresAt, results.serverTime, now - this.lastReveal);
      this.expiration.set(remaining);
      if (!remaining) this.clearResults();
    }
    if (!state) return;
    if (state.question && state.question.timed !== false) {
      const remaining = secondsRemaining(state.question.deadline, state.serverTime, now - this.lastUpdate);
      this.questionTime.set(remaining);
      if (remaining === 0 && now >= this.nextSync - 1000) void this.sync();
    }
    if (now >= this.nextSync) void this.sync();
  }

  format(type: QuestionType) { return this.t(label(type), malayalamFormat(type)); }

  async switchLanguage(language: Language) {
    if (this.changingLanguage() || this.locale.language() === language) return;
    this.locale.set(language);
    if (!this.state()) return;
    this.changingLanguage.set(true);
    try {
      const state = await this.api.post<Session>('participant/language', { language, questionId: this.state()?.question?.id }, 'participant');
      this.accept(state);
    } catch (error) {
      this.locale.set(this.state()?.language ?? 'en');
      this.error.set(this.t(errorText(error), 'ഭാഷാ ക്രമീകരണം മാറ്റാനായില്ല. വീണ്ടും ശ്രമിക്കുക.'));
    } finally { this.changingLanguage.set(false); }
  }

  async perform(action: string, body?: unknown) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.flash.set('');
    try {
      this.accept(await this.api.post<Session>('participant/' + action, body, 'participant'));
      this.connected.set(true);
      if (action === 'deletion-request') this.flash.set(this.t('Your deletion request has been recorded.','ഡാറ്റ ഇല്ലാതാക്കാനുള്ള അപേക്ഷ രേഖപ്പെടുത്തി.'));
      if (action === 'preferences') { this.prefsOpen.set(false); this.flash.set(this.t('Sharing preferences updated.','പങ്കിടൽ ക്രമീകരണങ്ങൾ പുതുക്കി.')); }
      if (action === 'withdraw') this.exitOpen.set(false);
    } catch (error) { this.error.set(this.t(errorText(error),'ഈ നടപടി പൂർത്തിയാക്കാനായില്ല. വീണ്ടും ശ്രമിക്കുക.')); }
    finally { this.busy.set(false); }
  }

  saveConsent() {
    if (this.required.valid) void this.perform('consent', {...this.required.getRawValue(), version: '1.0'});
  }

  toggleOption(question: Question, id: string) {
    if (question.type !== 'MultipleSelection') this.selected.set([id]);
    else this.selected.update(values => toggleMultiple(question.options, values, id, question.maxSelections));
  }

  reorder(index: number, delta: number) { this.selected.update(values => movePriority(values, index, delta)); }

  dropRank(from: number, to: number) {
    if (from === to || this.busy() || !this.canAnswerTime()) return;
    this.selected.update(values => {
      const reordered = [...values];
      moveItemInArray(reordered, from, to);
      return reordered;
    });
  }

  openPrefs() {
    const consent = this.state()?.consent;
    this.prefs.setValue({ live: !this.done() && !!consent?.live, ai: !!consent?.ai });
    this.prefsOpen.update(value => !value);
  }
}

import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideArrowLeft as ArrowLeft, LucideArrowRight as ArrowRight, LucideClipboard as Clipboard, LucideDynamicIcon, LucideQrCode as QrCode, LucideShare2 as Share2 } from '@lucide/angular';
import QRCode from 'qrcode';
import { Api, errorText } from '../../core/api';
import { Invitation, Settings, Template } from '../../core/models';

import { copyLink } from '../../core/interaction';

@Component({ imports: [RouterLink, ReactiveFormsModule, DatePipe, LucideDynamicIcon], templateUrl: './create.html',
  styles: ['.create-panel { max-width:840px } .qr { background:#fff; padding:8px; border-radius:9px; width:160px; height:160px } .invite-grid { display:flex; align-items:start; flex-wrap:wrap; gap:18px } .invite-copy { flex:1; min-width:min(100%,240px) }'] })
export class Create {
  private readonly api = inject(Api);
  private legacyCount = 15;
  readonly form = inject(FormBuilder).nonNullable.group({
    participantName: ['', [Validators.required, Validators.maxLength(80)]], title: ['', Validators.maxLength(120)],
    bankVersion: ['3.0.0'], templateId: [''], questionCount: [30, [Validators.required, Validators.min(5), Validators.max(30)]],
    questionSeconds: [30, [Validators.required, Validators.min(30), Validators.max(180)]],
    invitationHours: [24, [Validators.required, Validators.min(1), Validators.max(168)]],
    revealSeconds: [60, [Validators.required, Validators.min(15), Validators.max(600)]], adaptive: [true],
  });
  readonly templates = signal<Template[]>([]);
  readonly invitation = signal<Invitation | null>(null);
  readonly qr = signal('');
  readonly error = signal('');
  readonly message = signal('');
  readonly ready = signal(false);
  readonly busy = signal(false);
  readonly shareAvailable = typeof navigator.share === 'function';
  readonly icons = { ArrowLeft, ArrowRight, Clipboard, QrCode, Share2 };

  constructor() {
    this.form.controls.bankVersion.valueChanges.subscribe(version =>
      this.form.controls.questionCount.setValue(version === '3.0.0' ? 30 : this.legacyCount));
    void this.load();
  }

  async load() {
    try {
      const [templates, settings] = await Promise.all([this.api.get<Template[]>('admin/templates'), this.api.get<Settings>('admin/settings')]);
      this.templates.set(templates.filter(template => template.active));
      this.legacyCount = settings.defaultQuestionCount;
      this.form.patchValue({ questionSeconds: settings.defaultQuestionSeconds,
        revealSeconds: settings.defaultRevealDurationSeconds });
      this.ready.set(true);
    } catch (error) { this.error.set(errorText(error)); }
  }

  async create() {
    if (this.busy() || this.form.invalid) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const data = this.form.getRawValue();
      const isV3 = data.bankVersion === '3.0.0';
      const invite = await this.api.post<Invitation>('admin/challenges', {...data, questionCount: isV3 ? 30 : data.questionCount,
        questionSeconds: isV3 ? 30 : data.questionSeconds, templateId: data.templateId || null, title: data.title || null});
      this.api.invitations.set(invite.id, invite.invitationUrl);
      this.invitation.set(invite);
      this.qr.set(await QRCode.toDataURL(invite.invitationUrl, { margin: 1, width: 320, errorCorrectionLevel: 'M' }));
    } catch (error) { this.error.set(errorText(error)); }
    finally { this.busy.set(false); }
  }

  async share(invite: Invitation, native: boolean) {
    this.error.set('');
    try {
      if (native && this.shareAvailable) await navigator.share({ title: 'Soul Challenge invitation', url: invite.invitationUrl });
      else { await copyLink(invite.invitationUrl); this.message.set('Invitation link copied.'); }
    } catch (error) { if (!(error instanceof DOMException && error.name === 'AbortError')) this.error.set(errorText(error)); }
  }
}

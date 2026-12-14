import { Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideArrowLeft as ArrowLeft, LucideDynamicIcon, LucidePlus as Plus, LucideTrash2 as Trash2 } from '@lucide/angular';
import { Api, errorText } from '../../core/api';
import { BankOption, BankQuestion, Category, Difficulty, QuestionType, difficulties, evidenceTags, label, legacyCategories, questionTypes, v2Categories } from '../../core/models';

@Component({ imports: [ReactiveFormsModule, RouterLink, LucideDynamicIcon], templateUrl: './question-editor.html',
  styles: ['.editor{max-width:970px}.options-editor{display:grid;gap:9px}.option-editor{padding:12px;border:1px solid var(--line);border-radius:8px}.option-heading{justify-content:space-between}'] })
export class QuestionEditor {
  private readonly api = inject(Api);
  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly router = inject(Router);
  readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id');
  readonly difficulties = difficulties;
  readonly tags = evidenceTags;
  readonly label = label;
  readonly icons = { ArrowLeft, Plus, Trash2 };
  readonly row = signal<BankQuestion | null>(null);
  readonly historical = signal<BankQuestion | null>(null);
  readonly bankVersion = computed(() => this.row()?.bankVersion ?? (this.id ? '1.0.0' : '2.0.0'));
  readonly v2 = computed(() => this.bankVersion() === '2.0.0');
  readonly categories = computed(() => this.v2() ? v2Categories : legacyCategories);
  readonly types = computed(() => questionTypes.filter(type => this.v2() ? type !== 'Likert' : type !== 'Reflection'));
  readonly error = signal('');
  readonly busy = signal(false);
  readonly message = signal('');
  readonly translatedText = this.fb.control('', [Validators.required, Validators.maxLength(900)]);
  readonly translationReviewed = this.fb.control(false);
  readonly options = this.fb.array([this.option('A'), this.option('B')]);
  readonly form = this.fb.group({
    code: ['', Validators.pattern(/^[A-Za-z0-9-]{2,48}$/)], text: ['', [Validators.required, Validators.maxLength(900)]],
    category: this.fb.control<Category>('HonestyAndCredit'), type: this.fb.control<QuestionType>('SingleChoice'),
    difficulty: this.fb.control<Difficulty>('Introductory'), group: ['', Validators.maxLength(80)],
    related: [''], themes: [''], neutralContext: [false], maxSelections: [3, [Validators.required, Validators.min(1), Validators.max(8)]],
    active: [true], finalReflection: [false], options: this.options,
  });

  constructor() { if (this.id) void this.load(); }
  private option(id: string, item?: BankOption) {
    return this.fb.group({
      id: [id, Validators.required], text: [item?.text ?? '', [Validators.required, Validators.maxLength(280)]],
      theme: [item?.theme ?? '', Validators.maxLength(80)],
      index: this.fb.control<number | null>(item?.index ?? null, [Validators.min(0), Validators.max(100)]),
      branch: this.fb.control<Category | null>(item?.branch ?? null),
      tag: this.fb.control<string | null>(item?.tag ?? null), exclusive: [item?.exclusive ?? false],
      malayalam: [item?.malayalam ?? '', Validators.maxLength(360)],
    });
  }
  add() {
    const id = [...'ABCDEFGH'].find(letter => this.options.controls.every(item => item.value.id !== letter));
    if (this.options.length < 8 && id) this.options.push(this.option(id));
  }
  remove(index: number) { if (this.options.length > 2) this.options.removeAt(index); }

  async load() {
    try {
      const row = await this.api.get<BankQuestion>('admin/questions/' + this.id);
      this.row.set(row);
      const q = row.definition;
      this.translatedText.setValue(q.v3?.malayalam ?? '');
      this.translationReviewed.setValue(q.v3?.translationStatus === 'Reviewed');
      this.form.patchValue({...q, code: row.code, active: row.active, group: q.group ?? '',
        related: q.relatedIds?.join(', ') ?? '', themes: q.themes?.join(', ') ?? ''});
      this.options.clear();
      for (const item of q.options) this.options.push(this.option(item.id, item));
    } catch (error) { this.error.set(errorText(error)); }
  }

  async showVersion(version: number) {
    this.error.set('');
    try { this.historical.set(await this.api.get<BankQuestion>('admin/questions/' + this.id + '?version=' + version)); }
    catch (error) { this.error.set(errorText(error)); }
  }

  async save() {
    if (this.form.invalid || this.busy()) return;
    const form = this.form.getRawValue();
    if ((form.type === 'Likert' && form.options.length !== 5) || (form.type === 'YesNo' && form.options.length !== (this.v2() ? 3 : 2)) ||
      (form.type === 'MultipleSelection' && form.maxSelections > form.options.length)) {
      this.error.set('The option count does not match this question format.');
      return;
    }
    this.busy.set(true);
    this.error.set('');
    try {
      const { code, active, related, themes, ...definition } = form;
      const isV2 = this.v2();
      const body = { code: code || null, active, bankVersion: this.bankVersion(), expectedVersion: this.row()?.version ?? null,
        definition: {...definition, group: definition.group.trim() || null,
          relatedIds: related.split(',').map(value => value.trim()).filter(Boolean), themes: themes.split(',').map(value => value.trim()).filter(Boolean),
          neutralContext: isV2 && definition.category === 'ContextAndConsistency' && definition.neutralContext,
          finalReflection: isV2 ? definition.type === 'Reflection' : definition.finalReflection,
          options: definition.options.map(item => isV2 ? {...item, index: null, branch: null,
            tag: item.exclusive ? null : item.tag, theme: item.exclusive ? 'No listed priority selected' : item.tag ?? ''} : item) } };
      if (this.id) await this.api.put('admin/questions/' + this.id, body);
      else await this.api.post('admin/questions', body);
      await this.router.navigate(['/admin/question-bank']);
    } catch (error) { this.error.set(errorText(error)); }
    finally { this.busy.set(false); }
  }

  async saveTranslation() {
    const row = this.row();
    if (!row?.definition.v3 || this.translatedText.invalid || this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.message.set('');
    try {
      const options = Object.fromEntries(this.options.getRawValue().map(option => [option.id, option.malayalam]));
      await this.api.put('admin/questions/' + row.code + '/translation', {
        expectedVersion: row.version, text: this.translatedText.value, options, reviewed: this.translationReviewed.value,
      });
      await this.load();
      this.message.set('Translation saved as a new question version.');
    } catch (error) { this.error.set(errorText(error)); }
    finally { this.busy.set(false); }
  }

  async retire() {
    if (this.busy()) return;
    this.busy.set(true);
    try {
      await this.api.request('admin/questions/' + this.id, { method: 'DELETE' });
      await this.router.navigate(['/admin/question-bank']);
    } catch (error) { this.error.set(errorText(error)); }
    finally { this.busy.set(false); }
  }
}

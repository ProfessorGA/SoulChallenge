import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideArrowRight as ArrowRight, LucideDynamicIcon, LucidePlus as Plus, LucideRefreshCw as RefreshCw } from '@lucide/angular';
import { Api, errorText, query } from '../../core/api';
import { AuditEntry, BankQuestion, Category, Page, ReportRow, SelectionPreview, Settings, Template, categories, label } from '../../core/models';

const pages: Record<string, {title: string; description: string}> = {
  reports: { title: 'Reports', description: 'Open submitted reflections and manage confidential review.' },
  questions: { title: 'Question bank', description: 'Browse the scenarios and publish versioned updates.' },
  templates: { title: 'Templates', description: 'Set which values a questionnaire should prioritize when coverage allows.' },
  settings: { title: 'Settings', description: 'Configure the defaults used for new challenges and interpretation.' },
  security: { title: 'Security', description: 'Manage the administrator password and authenticator.' },
  audit: { title: 'Audit log', description: 'Review administrative and assessment activity.' },
};

@Component({ imports: [DatePipe, RouterLink, ReactiveFormsModule, FormsModule, LucideDynamicIcon], templateUrl: './library.html',
  styles: ['.library-list h3{margin-bottom:5px}.filterbar{display:grid;grid-template-columns:2fr 1fr 1fr auto;gap:10px}.template-row{display:flex;justify-content:space-between;gap:12px;align-items:center;flex-wrap:wrap}.library-form{max-width:790px}.settings-fields{margin-bottom:7px}.focus{display:grid;grid-template-columns:repeat(auto-fit,minmax(180px,1fr));gap:0 8px}@media(max-width:700px){.filterbar{grid-template-columns:1fr}}'] })
export class Library {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;
  readonly page = inject(ActivatedRoute).snapshot.data['page'] as string;
  readonly info = pages[this.page];
  readonly icons = { ArrowRight, Plus, RefreshCw };
  readonly label = label;
  readonly categories = categories;
  readonly loading = signal(true);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly message = signal('');
  readonly result = signal<Page<BankQuestion | ReportRow | AuditEntry> | null>(null);
  readonly templates = signal<Template[]>([]);
  readonly editing = signal<string | null>(null);
  readonly showTemplate = signal(false);
  readonly authenticatorKey = signal('');
  readonly focus = signal<Category[]>([]);
  readonly selection = signal<SelectionPreview | null>(null);
  search = '';
  category = '';
  bankVersion = '3.0.0';
  private loadOperation = 0;

  readonly template = this.fb.group({name: ['', [Validators.required, Validators.maxLength(100)]],
    description: ['', Validators.maxLength(500)], active: [true]});
  readonly settings = this.fb.group({
    defaultQuestionCount: [15, [Validators.required, Validators.min(5), Validators.max(25)]],
    defaultQuestionSeconds: [30, [Validators.required, Validators.min(30), Validators.max(180)]],
    defaultRevealDurationSeconds: [60, [Validators.required, Validators.min(15), Validators.max(600)]],
    minimumIndexResponses: [2, [Validators.required, Validators.min(2), Validators.max(8)]],
  });
  readonly password = this.fb.group({ currentPassword: ['', Validators.required],
    newPassword: ['', [Validators.required, Validators.minLength(14), Validators.maxLength(256)]] });
  readonly totp = this.fb.control('', [Validators.required, Validators.pattern(/^[0-9]{6}$/)]);

  constructor() { void this.load(1); }

  report(row: BankQuestion | ReportRow | AuditEntry) { return row as ReportRow; }
  question(row: BankQuestion | ReportRow | AuditEntry) { return row as BankQuestion; }
  audit(row: BankQuestion | ReportRow | AuditEntry) { return row as AuditEntry; }

  async load(page: number) {
    const operation = ++this.loadOperation;
    this.loading.set(true);
    this.error.set('');
    try {
      switch (this.page) {
        case 'reports': case 'questions': case 'audit': {
          const path = this.page === 'audit' ? 'audit-logs' : this.page;
          const result = await this.api.get<Page<BankQuestion | ReportRow | AuditEntry>>('admin/' + path +
            query({ page, search: this.page === 'questions' ? this.search : null,
              category: this.page === 'questions' ? this.category : null,
              bankVersion: this.page === 'questions' ? this.bankVersion : null }));
          if (this.loadOperation === operation) this.result.set(result);
          break;
        }
        case 'templates': this.templates.set(await this.api.get<Template[]>('admin/templates')); break;
        case 'settings': this.settings.patchValue(await this.api.get<Settings>('admin/settings')); break;
      }
    } catch (error) { if (this.loadOperation === operation) this.error.set(errorText(error)); }
    finally { if (this.loadOperation === operation) this.loading.set(false); }
  }

  preview(templateId?: string) {
    this.selection.set(null);
    void this.save(async () => {
      this.selection.set(await this.api.get<SelectionPreview>('admin/questions/preview' + query({
        templateId, bankVersion: this.page === 'questions' && this.bankVersion === '2.0.0' ? '2.0.0' : '3.0.0',
      })));
      return '';
    });
  }

  editTemplate(row?: Template) {
    this.editing.set(row?.id ?? null);
    this.template.setValue({name: row?.name ?? '', description: row?.description ?? '', active: row?.active ?? true});
    this.focus.set(row?.focus ?? []);
    this.showTemplate.set(true);
  }

  toggleFocus(category: Category) {
    this.focus.update(list => list.includes(category) ? list.filter(value => value !== category) : [...list, category]);
  }

  saveTemplate() {
    if (this.template.invalid) return;
    void this.save(async () => {
      const body = {...this.template.getRawValue(), focus: this.focus()};
      if (this.editing()) await this.api.put('admin/templates/' + this.editing(), body);
      else await this.api.post('admin/templates', body);
      this.showTemplate.set(false);
      await this.load(1);
      return 'Template saved.';
    });
  }

  saveSettings() {
    if (this.settings.valid) void this.save(async () => {
      await this.api.put('admin/settings', this.settings.getRawValue());
      return 'Defaults saved.';
    });
  }

  changePassword() {
    if (this.password.valid) void this.save(async () => {
      await this.api.post('auth/change-password', this.password.getRawValue());
      await this.signInAgain();
      return '';
    });
  }

  setupTotp() {
    void this.save(async () => {
      const result = await this.api.post<{key: string}>('auth/totp/setup');
      this.authenticatorKey.set(result.key);
      return '';
    });
  }

  enableTotp() {
    if (this.totp.valid) void this.save(async () => {
      await this.api.post('auth/totp/enable', {code: this.totp.value});
      await this.signInAgain();
      return '';
    });
  }

  private async signInAgain() {
    this.api.clearAdmin();
    await this.router.navigate(['/admin/login'], {replaceUrl: true});
  }

  private async save(operation: () => Promise<string>) {
    if (this.busy()) return;
    this.error.set('');
    this.message.set('');
    this.busy.set(true);
    try { this.message.set(await operation()); }
    catch (error) { this.error.set(errorText(error)); }
    finally { this.busy.set(false); }
  }
}

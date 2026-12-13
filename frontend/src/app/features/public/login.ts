import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideArrowLeft as ArrowLeft, LucideArrowRight as ArrowRight, LucideLockKeyhole as LockKeyhole, LucideDynamicIcon } from '@lucide/angular';
import { Api, errorText } from '../../core/api';
import { Tokens } from '../../core/models';
import { Brand } from '../../shared/brand';

@Component({ imports: [ReactiveFormsModule, RouterLink, Brand, LucideDynamicIcon], templateUrl: './login.html' })
export class Login {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  readonly form = inject(FormBuilder).nonNullable.group({
    username: ['', [Validators.required, Validators.maxLength(128)]],
    password: ['', [Validators.required, Validators.maxLength(256)]],
    totp: ['', [Validators.pattern(/^([0-9]{6})?$/)]],
  });
  readonly icons = { ArrowLeft, ArrowRight, LockKeyhole };
  readonly busy = signal(false);
  readonly error = signal('');
  readonly showCode = signal(false);

  async submit() {
    if (this.form.invalid || this.busy()) return;
    this.error.set('');
    this.busy.set(true);
    try {
      const data = this.form.getRawValue();
      this.api.saveAdmin(await this.api.post<Tokens>('auth/login', {...data, totp: data.totp || null}, 'public'));
      const next = this.route.snapshot.queryParamMap.get('next');
      await this.router.navigateByUrl(next?.startsWith('/admin/') && !next.startsWith('/admin/login') ? next : '/admin/dashboard', { replaceUrl: true });
    } catch (error) { this.error.set(errorText(error)); }
    finally { this.busy.set(false); }
  }
}

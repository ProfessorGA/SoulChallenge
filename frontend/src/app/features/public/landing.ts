import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LucideArrowDown as ArrowDown, LucideArrowDownRight as ArrowDownRight, LucideArrowRight as ArrowRight, LucideCompass as Compass, LucideFingerprint as Fingerprint, LucideLockKeyhole as LockKeyhole, LucideDynamicIcon, LucideShieldCheck as ShieldCheck } from '@lucide/angular';
import { Api, ApiError, errorText, recoveryToken } from '../../core/api';
import { Brand } from '../../shared/brand';

const enrollmentRecoveryKey = 'soul.enrollment.recovery';

@Component({ imports: [RouterLink, ReactiveFormsModule, Brand, LucideDynamicIcon], templateUrl: './landing.html', styleUrl: './landing.scss' })
export class Landing {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;
  readonly busy = signal(false);
  readonly error = signal('');
  readonly canResume = !!this.api.participantToken();
  readonly form = this.fb.group({
    participantName: ['', [Validators.required, Validators.maxLength(80), Validators.pattern(/\S/)]],
    accommodationSeconds: [30],
    consent: this.fb.group({
      adult: [false, Validators.requiredTrue],
      participate: [false, Validators.requiredTrue],
      shareSubmitted: [false, Validators.requiredTrue],
      version: ['1.0'],
    }),
  });
  readonly icons = { ArrowDown, ArrowDownRight, ArrowRight, Compass, Fingerprint, LockKeyhole, ShieldCheck };
  readonly steps = [
    { icon: Compass, title: 'Start your challenge', text: 'Enter a display name and confirm your consent, or open an invitation shared privately by an administrator.' },
    { icon: Fingerprint, title: 'Consider real dilemmas', text: 'Work through hypothetical situations that explore trust, boundaries, and the priorities behind your decisions.' },
    { icon: ShieldCheck, title: 'Make time to reflect', text: 'Finish the challenge and return if your administrator opens private access to your reviewed results.' },
  ];

  async start() {
    if (this.busy()) return;
    if (this.form.invalid) {
      this.error.set('Enter a display name and confirm all three consent statements to start.');
      return;
    }
    this.error.set('');
    this.busy.set(true);
    try {
      const recoveryKey = sessionStorage.getItem(enrollmentRecoveryKey) ?? recoveryToken();
      sessionStorage.setItem(enrollmentRecoveryKey, recoveryKey);
      const data = this.form.getRawValue();
      const joined = await this.api.post<{ token: string }>('participant/enroll', {
        ...data, participantName: data.participantName.trim(), recoveryKey, consent: { ...data.consent, live: false, ai: false },
      }, 'public');
      this.api.setParticipant(joined.token);
      sessionStorage.removeItem(enrollmentRecoveryKey);
      await this.router.navigate(['/challenge'], { replaceUrl: true });
    } catch (error) {
      if (error instanceof ApiError && error.status === 410) sessionStorage.removeItem(enrollmentRecoveryKey);
      this.error.set(errorText(error));
    } finally { this.busy.set(false); }
  }
}

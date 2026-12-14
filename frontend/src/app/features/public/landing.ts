import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { LucideArrowDown as ArrowDown, LucideArrowDownRight as ArrowDownRight, LucideArrowRight as ArrowRight, LucideCompass as Compass, LucideFingerprint as Fingerprint, LucideLockKeyhole as LockKeyhole, LucideDynamicIcon, LucideShieldCheck as ShieldCheck } from '@lucide/angular';
import { Api, ApiError, errorText, recoveryToken } from '../../core/api';
import { Localization } from '../../core/localization';
import { TimingMode } from '../../core/models';
import { Brand } from '../../shared/brand';
import { LanguageSwitch } from '../../shared/language-switch';

const enrollmentRecoveryKey = 'soul.enrollment.recovery';

@Component({ imports: [RouterLink, ReactiveFormsModule, Brand, LanguageSwitch, LucideDynamicIcon], templateUrl: './landing.html', styleUrl: './landing.scss' })
export class Landing {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder).nonNullable;
  readonly locale = inject(Localization);
  readonly t = this.locale.text;
  readonly busy = signal(false);
  readonly error = signal('');
  readonly canResume = !!this.api.participantToken();
  readonly form = this.fb.group({
    participantName: ['', [Validators.required, Validators.maxLength(80), Validators.pattern(/\S/)]],
    timingMode: this.fb.control<TimingMode>('Standard'),
    consent: this.fb.group({
      adult: [false, Validators.requiredTrue],
      participate: [false, Validators.requiredTrue],
      shareSubmitted: [false, Validators.requiredTrue],
      version: ['1.0'],
    }),
  });
  readonly icons = { ArrowDown, ArrowDownRight, ArrowRight, Compass, Fingerprint, LockKeyhole, ShieldCheck };
  readonly steps = [
    { icon: Compass, title: ['Start your challenge','നിങ്ങളുടെ ചലഞ്ച് തുടങ്ങുക'], text: ['Enter a display name and confirm your consent, or open your invitation.','പ്രദർശന നാമം നൽകി സമ്മതിക്കുക, അല്ലെങ്കിൽ ക്ഷണം തുറക്കുക.'] },
    { icon: Fingerprint, title: ['Consider everyday choices','ദൈനംദിന തീരുമാനങ്ങൾ ആലോചിക്കുക'], text: ['Explore trust, boundaries and other priorities through hypothetical situations.','സാങ്കൽപ്പിക സാഹചര്യങ്ങളിലൂടെ വിശ്വാസം, പരിധികൾ, മുൻഗണനകൾ എന്നിവ ആലോചിക്കുക.'] },
    { icon: ShieldCheck, title: ['Make time to reflect','ചിന്തിക്കാൻ സമയം കണ്ടെത്തുക'], text: ['Complete the challenge and return when your administrator shares your reviewed summary.','ചലഞ്ച് പൂർത്തിയാക്കി അഡ്മിൻ പരിശോധിച്ച സംഗ്രഹം പങ്കിടുമ്പോൾ വീണ്ടും വരിക.'] },
  ];

  async start() {
    if (this.busy()) return;
    if (this.form.invalid) {
      this.error.set(this.t('Enter a display name and confirm all three consent statements to start.','തുടങ്ങാൻ ഒരു പ്രദർശന നാമം നൽകുകയും മൂന്ന് സമ്മത പ്രസ്താവനകളും അംഗീകരിക്കുകയും ചെയ്യുക.'));
      return;
    }
    this.error.set('');
    this.busy.set(true);
    try {
      const recoveryKey = sessionStorage.getItem(enrollmentRecoveryKey) ?? recoveryToken();
      sessionStorage.setItem(enrollmentRecoveryKey, recoveryKey);
      const data = this.form.getRawValue();
      const joined = await this.api.post<{ token: string }>('participant/enroll', {
        ...data, participantName: data.participantName.trim(), recoveryKey, language: this.locale.language(),
        consent: { ...data.consent, live: false, ai: false },
      }, 'public');
      this.api.setParticipant(joined.token);
      sessionStorage.removeItem(enrollmentRecoveryKey);
      await this.router.navigate(['/challenge'], { replaceUrl: true });
    } catch (error) {
      if (error instanceof ApiError && error.status === 410) sessionStorage.removeItem(enrollmentRecoveryKey);
      this.error.set(this.t(errorText(error),'ചലഞ്ച് തുടങ്ങാനായില്ല. വീണ്ടും ശ്രമിക്കുക.'));
    } finally { this.busy.set(false); }
  }
}

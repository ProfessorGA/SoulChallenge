import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { LucideArrowDown as ArrowDown, LucideArrowDownRight as ArrowDownRight, LucideArrowRight as ArrowRight, LucideCompass as Compass, LucideFingerprint as Fingerprint, LucideLockKeyhole as LockKeyhole, LucideDynamicIcon, LucideShieldCheck as ShieldCheck } from '@lucide/angular';
import { Brand } from '../../shared/brand';

@Component({ imports: [RouterLink, Brand, LucideDynamicIcon], templateUrl: './landing.html', styleUrl: './landing.scss' })
export class Landing {
  readonly icons = { ArrowDown, ArrowDownRight, ArrowRight, Compass, Fingerprint, LockKeyhole, ShieldCheck };
  readonly steps = [
    { icon: Compass, title: 'Enter by invitation', text: 'Open the private link shared by your administrator and choose which optional permissions to enable.' },
    { icon: Fingerprint, title: 'Consider real dilemmas', text: 'Work through hypothetical situations that explore trust, boundaries, and the priorities behind your decisions.' },
    { icon: ShieldCheck, title: 'Make time to reflect', text: 'Finish the challenge and return if your administrator opens private access to your reviewed results.' },
  ];
}

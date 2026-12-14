import { Component, input, output } from '@angular/core';
import { Language } from '../core/models';

@Component({
  selector: 'sc-language-switch',
  template: `
    <div role="group" aria-label="Language" class="language-switch">
      <button type="button" lang="en" [disabled]="disabled()" [attr.aria-pressed]="language() === 'en'" (click)="changeLanguage.emit('en')">English</button>
      <button type="button" lang="ml" [disabled]="disabled()" [attr.aria-pressed]="language() === 'ml'" (click)="changeLanguage.emit('ml')">മലയാളം</button>
    </div>
  `,
  styles: ['.language-switch{display:inline-flex;padding:3px;gap:2px;background:#14201b;border:1px solid var(--line);border-radius:9px}.language-switch button{color:var(--muted);line-height:1.4;padding:5px 9px;border:0;border-radius:6px;background:none;cursor:pointer;font-size:.79rem}.language-switch button[aria-pressed=true]{background:#243a29;color:var(--lime)}.language-switch button:disabled{cursor:wait}'],
})
export class LanguageSwitch {
  readonly language = input.required<Language>();
  readonly disabled = input(false);
  readonly changeLanguage = output<Language>();
}

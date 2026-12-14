import { Injectable, signal } from '@angular/core';
import { BilingualText, Language, QuestionType } from './models';

const storageKey = 'soul.language';
const malayalamFormats: Record<QuestionType, string> = {
  SingleChoice: 'ഒരു ഉത്തരം', YesNo: 'അതെ, അല്ല, സാഹചര്യത്തെ ആശ്രയിക്കും',
  MultipleSelection: 'ഒന്നിലധികം ഉത്തരങ്ങൾ', SituationalJudgement: 'സാഹചര്യത്തിലെ തീരുമാനം',
  Likert: 'യോജിപ്പിന്റെ അളവ്', PriorityRanking: 'മുൻഗണനാക്രമം', Reflection: 'സ്വയം ചിന്തിക്കുക',
};
export const malayalamFormat = (format: QuestionType) => malayalamFormats[format];

@Injectable({ providedIn: 'root' })
export class Localization {
  private readonly current = signal<Language>(localStorage.getItem(storageKey) === 'ml' ? 'ml' : 'en');
  readonly language = this.current.asReadonly();
  readonly text = (en: string, ml: string) => this.current() === 'ml' ? ml : en;
  readonly localized = (text: BilingualText) => text[this.current()];

  set(language: Language) {
    this.current.set(language);
    localStorage.setItem(storageKey, language);
  }
}

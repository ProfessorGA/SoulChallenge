import { Component, input } from '@angular/core';
import { BilingualText, Language, SoulSummary } from '../core/models';

const dimensions: Record<string, BilingualText> = {
  HonestyIntegrity: { en: 'Honesty and integrity', ml: 'സത്യസന്ധതയും നിഷ്ഠയും' },
  LoyaltyCommitment: { en: 'Loyalty and commitment', ml: 'വിശ്വസ്തതയും പ്രതിബദ്ധതയും' },
  TrustTransparency: { en: 'Trust and transparency', ml: 'വിശ്വാസവും തുറന്ന സമീപനവും' },
  SelfControlDecisions: { en: 'Self-control and decisions', ml: 'ആത്മനിയന്ത്രണവും തീരുമാനങ്ങളും' },
  EmotionalMaturity: { en: 'Emotional maturity', ml: 'വൈകാരിക പക്വത' },
  EmpathyRespect: { en: 'Empathy and respect', ml: 'സഹാനുഭൂതിയും ബഹുമാനവും' },
  Accountability: { en: 'Accountability', ml: 'ഉത്തരവാദിത്തം ഏറ്റെടുക്കൽ' },
  RelationshipValues: { en: 'Relationship values', ml: 'ബന്ധങ്ങളിലെ മൂല്യങ്ങൾ' },
};
export const dimensionName = (key: string, language: Language) => dimensions[key]?.[language] ?? key;

@Component({
  selector: 'sc-summary-view',
  template: `
    <article class="summary stack" [attr.lang]="language()">
      <header class="stack summary-intro">
        <h2>{{read(summary().title)}}</h2>
        <p class="lead">{{read(summary().executive)}}</p>
      </header>
      @if (summary().coverage.length) {
        <section class="stack" aria-labelledby="summary-coverage">
          <h3 id="summary-coverage">{{t('Dimension coverage', 'വിഷയങ്ങൾക്കുള്ള ഉത്തരങ്ങൾ')}}</h3>
          <div class="summary-counts">
            @for (row of summary().coverage; track row.dimension) {
              <div><b>{{dimension(row.dimension)}}</b><span>{{row.answered}} / {{row.presented}}</span></div>
            }
          </div>
        </section>
      }
      @if (summary().priorities.length) {
        <section class="stack">
          <h3>{{t('Expressed priorities','പ്രകടിപ്പിച്ച മുൻഗണനകൾ')}}</h3>
          <ul class="priority-list">
            @for (priority of summary().priorities.slice(0, 8); track priority.priority) {
              <li><span>{{read(priority.label)}}</span><small>{{priority.items}} {{t('answers','ഉത്തരങ്ങൾ')}} · {{priority.contexts}} {{t('settings','സാഹചര്യങ്ങൾ')}}</small></li>
            }
          </ul>
        </section>
      }
      @for (section of sections(); track section.title.en) {
        @if (section.findings.length) {
          <section class="stack">
            <h3>{{read(section.title)}}</h3>
            @for (item of section.findings; track $index) {
              <div class="summary-finding"><p>{{read(item.text)}}</p>
                @if (item.references.length) { <small class="muted">{{item.references.join(' · ')}}</small> }
              </div>
            }
          </section>
        }
      }
      <section class="stack">
        <h3>{{t('Overall conclusion','മൊത്തത്തിലുള്ള നിഗമനം')}}</h3>
        <p>{{read(summary().conclusion)}}</p>
        @if (commentary(); as note) {
          <h3>{{t('Administrator commentary','അഡ്മിന്റെ അഭിപ്രായം')}}</h3><p class="commentary">{{read(note)}}</p>
        }
        <small class="muted">{{read(summary().limitation)}}</small>
      </section>
    </article>
  `,
  styles: [`
    .summary{gap:22px}.summary h2,.summary h3,.summary p{margin:0}.summary p,.summary small{line-height:1.65}
    .summary-counts{display:grid;grid-template-columns:repeat(auto-fit,minmax(140px,1fr));gap:8px}
    .summary-counts div,.summary-finding{border:1px solid var(--line);border-radius:8px;padding:10px;overflow-wrap:anywhere}
    .summary-counts span,.summary-counts b{display:block}.summary-counts span{color:var(--lime)}
    .priority-list{list-style:none;margin:0;padding:0}.priority-list li{display:flex;flex-wrap:wrap;justify-content:space-between;gap:3px 14px;padding:6px 0;border-bottom:1px solid var(--line)}
    .priority-list small{color:var(--muted)}.commentary{white-space:pre-wrap;overflow-wrap:anywhere}
  `],
})
export class SummaryView {
  readonly summary = input.required<SoulSummary>();
  readonly language = input.required<Language>();
  readonly commentary = input<BilingualText>();
  readonly dimension = (key: string) => dimensionName(key, this.language());
  t(en: string, ml: string) { return this.language() === 'ml' ? ml : en; }
  read(text: BilingualText) { return text[this.language()]; }
  sections() {
    const value = this.summary();
    return [
      { title: { en: 'Dimension findings', ml: 'വിഷയം തിരിച്ചുള്ള നിരീക്ഷണങ്ങൾ' }, findings: value.dimensions.filter(x => x.kind !== 'LimitedEvidence') },
      { title: { en: 'Expressed strengths', ml: 'പ്രകടമായ ഗുണങ്ങൾ' }, findings: value.strengths },
      { title: { en: 'Choices across contexts', ml: 'വ്യത്യസ്ത സാഹചര്യങ്ങളിലെ തിരഞ്ഞെടുപ്പുകൾ' }, findings: value.comparisons },
      { title: { en: 'Areas for clarification', ml: 'കൂടുതൽ വ്യക്തത വേണ്ട വിഷയങ്ങൾ' }, findings: value.clarifications },
      { title: { en: 'Questions for reflection', ml: 'ചിന്തിക്കാനുള്ള ചോദ്യങ്ങൾ' }, findings: value.reflections },
    ];
  }
}

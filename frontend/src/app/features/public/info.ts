import { Component, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Brand } from '../../shared/brand';
import { Localization } from '../../core/localization';
import { LanguageSwitch } from '../../shared/language-switch';

const pages: Record<string, {title: string; sections: {title: string; body: string}[]}> = {
  privacy: { title: 'Privacy notice', sections: [
    { title: 'What we collect', body: 'You enter a display name when starting from the homepage. For an invitation, your administrator supplies it. We store the display name, consent choices, question and answer records, session activity, and report. Participants can start without creating an account.' },
    { title: 'Who can see your responses', body: 'The administrator can review submitted responses with your required consent. Optional live sharing reveals confirmed answers as the challenge progresses. You can change optional permissions during the challenge.' },
    { title: 'Optional external processing', body: 'External AI is disabled by default. If enabled for this installation and you consent, the provider receives allowlisted anonymous coverage and priority counts with temporary reference numbers. Your name, answers, report, and invitation details stay within Soul Challenge.' },
    { title: 'Result access and retention', body: 'V3 summaries are shown after an administrator approves them and opens temporary access. Existing V2 homepage sessions can still show a quick summary. Records stay in the service until deleted. Hosting backups may retain copies according to the operator’s backup policy.' },
    { title: 'Your choices', body: 'You can skip questions, withdraw before submitting, or request deletion from your challenge page while your session is active. If someone invited you, you can also contact that person to request deletion or ask how the service is operated.' },
    { title: 'Browser and hosting', body: 'This app stores scoped session credentials in this browser tab. Infrastructure providers may process technical connection information to deliver the service.' },
  ]},
  terms: { title: 'Terms of participation', sections: [
    { title: 'Eligibility and consent', body: 'Soul Challenge is a voluntary reflection experience for adults aged 18 or older. Review the privacy notice before you start. If you receive an invitation, keep that link private.' },
    { title: 'Interpretation', body: 'The questionnaire explores preferences in hypothetical scenarios. It has no established clinical or predictive validity. Use the material for voluntary reflection and conversation.' },
    { title: 'Respectful use', body: 'Use invited participants’ information with care. Avoid using an assessment to make employment, healthcare, or other consequential decisions about a person.' },
  ]},
  help: { title: 'Help', sections: [
    { title: 'Starting from the homepage', body: 'Choose Start the challenge, enter a display name, and confirm the consent statements. Begin answering opens the first question. Use the same browser tab to resume your session.' },
    { title: 'Opening your invitation', body: 'Open the invitation in the browser tab you plan to use. If it has expired or was opened in another browser, contact the person who invited you.' },
    { title: 'Connection problems', body: 'Return to the same tab or refresh it. Question deadlines continue on the server. Once connected, the page will recover your current position.' },
    { title: 'Timing and privacy', body: 'You can choose an extended response window before starting. Your challenge page has controls for optional sharing, withdrawal, and deletion requests.' },
  ]},
  'not-found': { title: 'Page unavailable', sections: [{title: 'Find your way back', body: 'Return home or check the invitation that brought you here.'}] },
};

const malayalam = {
  privacy: { title: 'സ്വകാര്യതാ അറിയിപ്പ്', sections: [
    { title: 'ഞങ്ങൾ ശേഖരിക്കുന്ന വിവരങ്ങൾ', body: 'ഹോം പേജിൽനിന്ന് തുടങ്ങുമ്പോൾ ഒരു പ്രദർശന നാമം നൽകണം. ക്ഷണത്തിലൂടെ ചേരുമ്പോൾ അഡ്മിനാണ് ആ പേര് നൽകുന്നത്. പേര്, സമ്മതം, ചോദ്യങ്ങളും ഉത്തരങ്ങളും, സെഷൻ പ്രവർത്തനം, റിപ്പോർട്ട് എന്നിവ സൂക്ഷിക്കും. പങ്കെടുക്കാൻ അക്കൗണ്ട് സൃഷ്ടിക്കേണ്ടതില്ല.' },
    { title: 'നിങ്ങളുടെ ഉത്തരങ്ങൾ ആർക്കൊക്കെ കാണാം?', body: 'സമ്മതം നൽകിയാൽ സമർപ്പിച്ച ഉത്തരങ്ങൾ അഡ്മിന് പരിശോധിക്കാം. തത്സമയ പങ്കിടൽ പ്രത്യേകം അനുവദിച്ചാൽ ഉറപ്പിച്ച ഉത്തരങ്ങൾ വിലയിരുത്തലിനിടെ കാണാം. ഐച്ഛിക അനുമതികൾ ചലഞ്ചിനിടെ മാറ്റാം.' },
    { title: 'ഐച്ഛിക ബാഹ്യ AI ഉപയോഗം', body: 'ബാഹ്യ AI സാധാരണയായി പ്രവർത്തനരഹിതമാണ്. അത് പ്രവർത്തനക്ഷമമാണെങ്കിൽ നിങ്ങളുടെ പ്രത്യേക സമ്മതത്തോടെ മാത്രമേ ഉപയോഗിക്കൂ. അപ്പോൾ വ്യക്തിയെ തിരിച്ചറിയാനാകാത്ത ഉത്തരക്കണക്കുകൾ, മുൻഗണനകളുടെ എണ്ണം, താൽക്കാലിക സൂചനാനമ്പറുകൾ എന്നിവ മാത്രം നൽകും. പേര്, ഉത്തരങ്ങൾ, റിപ്പോർട്ട്, ക്ഷണവിവരങ്ങൾ എന്നിവ Soul Challenge-ൽത്തന്നെ തുടരും.' },
    { title: 'ഫലവും രേഖകൾ സൂക്ഷിക്കുന്ന കാലവും', body: 'V3 സംഗ്രഹത്തിന് അഡ്മിൻ അംഗീകാരം നൽകി താൽക്കാലിക പ്രവേശനം തുറക്കുമ്പോഴാണ് അത് കാണാനാകുക. നിലവിലുള്ള V2 ഹോം പേജ് സെഷനുകളിൽ വേഗത്തിലുള്ള സംഗ്രഹം തുടർന്നും കാണാം. ഇല്ലാതാക്കുന്നതുവരെ രേഖകൾ സേവനത്തിൽ തുടരും. സേവനം നടത്തുന്നവരുടെ നയം അനുസരിച്ച് ബാക്കപ്പ് പകർപ്പുകൾ ശേഷിക്കാം.' },
    { title: 'നിങ്ങളുടെ തിരഞ്ഞെടുപ്പുകൾ', body: 'ചോദ്യങ്ങൾ ഒഴിവാക്കുകയോ, സമർപ്പിക്കുന്നതിനു മുമ്പ് പിന്മാറുകയോ, സെഷൻ സജീവമായിരിക്കുമ്പോൾ ചലഞ്ച് പേജിൽനിന്ന് ഡാറ്റ ഇല്ലാതാക്കാൻ അപേക്ഷിക്കുകയോ ചെയ്യാം. ക്ഷണിച്ച വ്യക്തിയോടും വിവരങ്ങൾ ചോദിക്കുകയോ ഇല്ലാതാക്കാൻ ആവശ്യപ്പെടുകയോ ചെയ്യാം.' },
    { title: 'ബ്രൗസറും ഹോസ്റ്റിംഗും', body: 'ഈ സെഷനുള്ള പ്രവേശനവിവരങ്ങൾ ഈ ബ്രൗസർ ടാബിൽ സൂക്ഷിക്കും. സേവനം ലഭ്യമാക്കാൻ ഹോസ്റ്റിംഗ് ദാതാക്കൾക്ക് സാങ്കേതിക കണക്ഷൻ വിവരങ്ങൾ ഉപയോഗിക്കാം.' },
  ] },
  terms: { title: 'പങ്കെടുക്കുന്നതിനുള്ള നിബന്ധനകൾ', sections: [
    { title: 'യോഗ്യതയും സമ്മതവും', body: '18 വയസ്സോ അതിൽ കൂടുതലോ ഉള്ളവർക്ക് സ്വമേധയാ പങ്കെടുക്കാം. തുടങ്ങുന്നതിനു മുമ്പ് സ്വകാര്യതാ അറിയിപ്പ് വായിക്കുക. ലഭിച്ച ക്ഷണ ലിങ്ക് സ്വകാര്യമായി സൂക്ഷിക്കുക.' },
    { title: 'വിലയിരുത്തൽ എങ്ങനെ വായിക്കണം', body: 'സാങ്കൽപ്പിക സാഹചര്യങ്ങളിലെ മുൻഗണനകൾ ആലോചിക്കാൻ ചോദ്യങ്ങൾ സഹായിക്കും. ഇതിന് ശാസ്ത്രീയമായി സ്ഥാപിച്ച രോഗനിർണയമോ പ്രവചനശേഷിയോ ഇല്ല. സ്വമേധയാ നടത്തുന്ന സംഭാഷണങ്ങൾക്കും ചിന്തകൾക്കും ഉപയോഗിക്കാം.' },
    { title: 'ബഹുമാനപൂർവമായ ഉപയോഗം', body: 'പങ്കാളികളുടെ വിവരങ്ങൾ ശ്രദ്ധയോടെ കൈകാര്യം ചെയ്യുക. തൊഴിൽ, ആരോഗ്യപരിചരണം, മറ്റ് നിർണായക അവസരങ്ങൾ എന്നിവ സംബന്ധിച്ച തീരുമാനങ്ങൾക്ക് ഈ വിലയിരുത്തൽ ഉപയോഗിക്കുന്നത് ഒഴിവാക്കുക.' },
  ] },
  help: { title: 'സഹായം', sections: [
    { title: 'ഹോം പേജിൽനിന്ന് തുടങ്ങുക', body: 'ചലഞ്ച് തുടങ്ങുക എന്ന ബട്ടൺ അമർത്തി പേര് നൽകുകയും സമ്മതിക്കുകയും ചെയ്യുക. തുടർന്ന് ആദ്യ ചോദ്യം തുറക്കും. സെഷൻ തുടരാൻ അതേ ബ്രൗസർ ടാബ് ഉപയോഗിക്കുക.' },
    { title: 'ക്ഷണം തുറക്കുക', body: 'പങ്കെടുക്കാൻ ഉപയോഗിക്കാനിരിക്കുന്ന ബ്രൗസർ ടാബിൽ ക്ഷണം തുറക്കുക. ലിങ്കിന്റെ സമയം കഴിഞ്ഞാലോ മറ്റൊരു ബ്രൗസറിൽ തുറന്നാലോ ക്ഷണിച്ച വ്യക്തിയെ ബന്ധപ്പെടുക.' },
    { title: 'ബന്ധം നഷ്ടപ്പെട്ടാൽ', body: 'അതേ ടാബിലേക്ക് മടങ്ങുകയോ പേജ് പുതുക്കുകയോ ചെയ്യുക. സമയപരിധി സെർവറിൽ തുടരുന്നു. വീണ്ടും ബന്ധിപ്പിച്ചാൽ ഇപ്പോഴത്തെ ചോദ്യത്തിലേക്ക് മടങ്ങാം.' },
    { title: 'സമയവും സ്വകാര്യതയും', body: 'തുടങ്ങുന്നതിനു മുമ്പ് കൂടുതൽ സമയമുള്ള ക്രമീകരണം തിരഞ്ഞെടുക്കാം. ചലഞ്ച് പേജിൽ പങ്കിടൽ, പിന്മാറ്റം, ഡാറ്റ ഇല്ലാതാക്കാനുള്ള അപേക്ഷ എന്നിവ നിയന്ത്രിക്കാം.' },
  ] },
  'not-found': { title: 'പേജ് ലഭ്യമല്ല', sections: [{ title: 'തിരിച്ചുപോകുക', body: 'ഹോം പേജിലേക്ക് മടങ്ങുകയോ ക്ഷണ ലിങ്ക് പരിശോധിക്കുകയോ ചെയ്യുക.' }] },
};

@Component({ imports: [RouterLink, Brand, LanguageSwitch], template: `
  <header class="public-header"><div class="public-inner"><sc-brand /><sc-language-switch [language]="locale.language()" (changeLanguage)="locale.set($event)" />
    <a class="text-link" routerLink="/">{{locale.text('Back to home','ഹോം പേജിലേക്ക്')}}</a></div></header>
  <main class="info-main" [attr.lang]="locale.language()"><p class="overline">Soul Challenge</p><h1>{{page().title}}</h1>
    @for (section of page().sections; track section.title) { <section><h2>{{section.title}}</h2><p>{{section.body}}</p></section> }
    <div class="actions"><a class="button button-outline" routerLink="/privacy">{{locale.text('Privacy','സ്വകാര്യത')}}</a><a class="button button-outline" routerLink="/terms">{{locale.text('Terms','നിബന്ധനകൾ')}}</a><a class="button button-outline" routerLink="/help">{{locale.text('Help','സഹായം')}}</a></div>
  </main>` })
export class Info {
  readonly locale = inject(Localization);
  private readonly key = (inject(ActivatedRoute).snapshot.data['page'] ?? 'not-found') as keyof typeof malayalam;
  page() {
    const collection = this.locale.language() === 'ml' ? malayalam : pages;
    return collection[this.key] ?? collection['not-found'];
  }
}

import { Component, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Brand } from '../../shared/brand';

const pages: Record<string, {title: string; sections: {title: string; body: string}[]}> = {
  privacy: { title: 'Privacy notice', sections: [
    { title: 'What we collect', body: 'You enter a display name when starting from the homepage. For an invitation, your administrator supplies it. We store the display name, consent choices, question and answer records, session activity, and report. Participants can start without creating an account.' },
    { title: 'Who can see your responses', body: 'The administrator can review submitted responses with your required consent. Optional live sharing reveals confirmed answers as the challenge progresses. You can change optional permissions during the challenge.' },
    { title: 'Optional external processing', body: 'External AI is disabled by default. If enabled for this installation and you consent, the provider receives only category-level response coverage and anonymous reference numbers. Your name, answers, report, and invitation details stay within Soul Challenge.' },
    { title: 'Result access and retention', body: 'If you start from the homepage, your browser session can show a quick summary of your submitted choices. Administrators can grant or revoke temporary access to reviewed results. Records stay in the service until deleted. Hosting backups may retain copies according to the operator’s backup policy.' },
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

@Component({ imports: [RouterLink, Brand], template: `
  <header class="public-header"><div class="public-inner"><sc-brand /><a class="text-link" routerLink="/">Back to home</a></div></header>
  <main class="info-main"><p class="overline">Soul Challenge</p><h1>{{page.title}}</h1>
    @for (section of page.sections; track section.title) { <section><h2>{{section.title}}</h2><p>{{section.body}}</p></section> }
    <div class="actions"><a class="button button-outline" routerLink="/privacy">Privacy</a><a class="button button-outline" routerLink="/terms">Terms</a><a class="button button-outline" routerLink="/help">Help</a></div>
  </main>` })
export class Info {
  readonly page = pages[inject(ActivatedRoute).snapshot.data['page']] ?? pages['not-found'];
}

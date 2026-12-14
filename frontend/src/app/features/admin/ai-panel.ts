import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, errorText } from '../../core/api';
import { AiStatus, label } from '../../core/models';

@Component({
  selector: 'sc-ai-panel',
  imports: [FormsModule],
  template: `
    <section class="panel stack">
      <h2>Analysis services</h2>
      <p><span class="badge good">Local deterministic analysis active</span></p>
      @if (status(); as data) {
        <div class="actions"><h3>AI assistance</h3><span class="badge">{{label(data.status)}}</span></div>
        <p class="muted">{{data.used}} / {{data.maximum}} outbound requests today. External assistance uses separate participant consent.</p>
        @if (data.providers.length && data.allowed) {
          <label class="field">Configured provider<select [(ngModel)]="provider">
            @for (p of data.providers; track p) { <option [value]="p">{{p === 'gemini' ? 'Gemini' : 'OpenAI-compatible'}}</option> }
          </select></label>
          <div class="actions">
            <button class="button button-outline" type="button" [disabled]="busy()" (click)="configure(!data.enabled)">{{data.enabled ? 'Disable AI Assistance' : 'Enable AI Assistance'}}</button>
            @if (data.enabled && provider !== data.provider) {
              <button class="button button-outline" type="button" [disabled]="busy()" (click)="configure(true)">Save provider</button>
            }
            <button class="button button-outline" type="button" [disabled]="busy() || !data.enabled" (click)="probe()">Test with synthetic data</button>
          </div>
        } @else {
          <p class="muted">Availability depends on the deployment’s provider configuration and permission for external processing.</p>
        }
      }
      @if (error()) { <p class="notice error" role="alert">{{error()}}</p> }
    </section>
  `,
})
export class AiPanel {
  private readonly api = inject(Api);
  readonly status = signal<AiStatus | null>(null);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly label = label;
  provider = '';

  constructor() { void this.run(() => this.api.get<AiStatus>('admin/ai')); }

  configure(enabled: boolean) {
    void this.run(() => this.api.put<AiStatus>('admin/ai', { enabled, provider: this.provider || null }));
  }

  probe() { void this.run(() => this.api.post<AiStatus>('admin/ai/test')); }

  private async run(task: () => Promise<AiStatus>) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const data = await task();
      this.status.set(data);
      this.provider = data.providers.includes(data.provider ?? '') ? data.provider! : data.providers[0] ?? '';
    } catch (error) { this.error.set(errorText(error)); }
    finally { this.busy.set(false); }
  }
}

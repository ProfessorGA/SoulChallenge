import { DatePipe } from '@angular/common';
import { Component, effect, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { LucideArrowLeft as ArrowLeft, LucideArrowRight as ArrowRight, LucidePlus as Plus, LucideRefreshCw as RefreshCw, LucideSearch as Search, LucideDynamicIcon } from '@lucide/angular';
import { Api, errorText, query } from '../../core/api';
import { Challenge, Page, label, stages } from '../../core/models';

@Component({ selector: 'sc-challenge-table', imports: [RouterLink, DatePipe, FormsModule, LucideDynamicIcon],
  templateUrl: './challenge-table.html', styles: ['.filters { display:grid; gap:8px; grid-template-columns: minmax(160px,2fr) repeat(2,minmax(130px,1fr)) auto; } @media(max-width:650px){.filters {grid-template-columns:1fr 1fr}.filter-search{grid-column:1/-1}}'] })
export class ChallengeTable {
  private readonly api = inject(Api);
  readonly compact = input(false);
  readonly reload = input(0);
  readonly initialStatus = input('');
  readonly data = signal<Page<Challenge> | null>(null);
  readonly error = signal('');
  readonly loading = signal(true);
  readonly icons = { ArrowLeft, ArrowRight, RefreshCw, Search };
  readonly stages = stages;
  readonly label = label;
  search = '';
  status = '';
  sort = '';
  private operation = 0;

  constructor() {
    effect(() => { this.status = this.initialStatus(); void this.load(1); });
    effect(() => { if (this.reload()) void this.load(this.data()?.page ?? 1); });
  }

  async load(page: number) {
    const operation = ++this.operation;
    this.error.set('');
    this.loading.set(true);
    try {
      const items = await this.api.get<Page<Challenge>>('admin/challenges' + query({ search: this.search, status: this.status, sort: this.sort,
        page, size: this.compact() ? 5 : 20 }));
      if (this.operation === operation) this.data.set(items);
    } catch (error) { if (this.operation === operation) this.error.set(errorText(error)); }
    finally { if (this.operation === operation) this.loading.set(false); }
  }
}

@Component({ imports: [ChallengeTable, RouterLink, LucideDynamicIcon], template: `
  <div class="page-heading"><div><p class="overline">Workspace</p><h1>Challenges</h1><p>Find an invitation or review a participant’s current progress.</p></div>
    <a class="button button-primary" routerLink="/admin/challenges/create"><svg class="icon" [lucideIcon]="plus" [size]="18" aria-hidden="true"></svg> New challenge</a></div>
  <section class="panel stack"><div class="actions"><a class="button button-outline" routerLink="/admin/challenges">All challenges</a>
    <a class="button button-outline" routerLink="/admin/challenges" [queryParams]="{status: 'InProgress'}">Active</a>
    <a class="button button-outline" routerLink="/admin/challenges" [queryParams]="{status: 'Completed'}">Completed</a></div>
    <sc-challenge-table [initialStatus]="status()" /></section>` })
export class ChallengesPage {
  readonly plus = Plus;
  readonly status = signal('');
  constructor() { inject(ActivatedRoute).queryParamMap.subscribe(params => this.status.set(params.get('status') ?? '')); }
}

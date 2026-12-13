import { Component, ElementRef, effect, input, viewChild } from '@angular/core';
import type { ChartConfiguration } from 'chart.js';

@Component({
  selector: 'sc-chart',
  template: '<div class="chart-wrap"><canvas #graph role="img" [attr.aria-label]="description()">{{description()}}</canvas></div>',
  styles: ['.chart-wrap { height: var(--chart-height, 235px); min-width:0; position:relative; }'],
})
export class Chart {
  readonly config = input.required<ChartConfiguration>();
  readonly description = input.required<string>();
  readonly canvas = viewChild<ElementRef<HTMLCanvasElement>>('graph');

  constructor() {
    effect(onCleanup => {
      const config = this.config();
      const canvas = this.canvas()?.nativeElement;
      if (!canvas) return;
      let stopped = false;
      let clear: (() => void) | undefined;
      void import('chart.js/auto').then(({ default: Renderer }) => {
        if (stopped) return;
        const chart = new Renderer(canvas, config);
        clear = () => chart.destroy();
      });
      onCleanup(() => { stopped = true; clear?.(); });
    });
  }
}

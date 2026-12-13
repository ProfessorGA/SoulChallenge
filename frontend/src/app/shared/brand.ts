import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({ selector: 'sc-brand', imports: [RouterLink],
  template: '<a class="brand" routerLink="/" aria-label="Soul Challenge home"><img src="/assets/emblem.svg" alt="" width="33" height="33"><span>SOUL <b>CHALLENGE</b></span></a>' })
export class Brand {}

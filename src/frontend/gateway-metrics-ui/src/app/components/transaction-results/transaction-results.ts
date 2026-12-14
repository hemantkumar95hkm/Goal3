import { DatePipe } from '@angular/common';
import { Component, Input } from '@angular/core';
import { AskResponse } from '../../models';

@Component({
  selector: 'app-transaction-results',
  imports: [DatePipe],
  templateUrl: './transaction-results.html',
})
export class TransactionResults {
  @Input({ required: true }) response!: AskResponse;

  currency(value: number | null, code: string): string {
    return value === null
      ? '—'
      : new Intl.NumberFormat(undefined, { style: 'currency', currency: code }).format(value);
  }
}

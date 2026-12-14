import { Component, EventEmitter, Input, Output } from '@angular/core';
import { TransactionDimensions } from '../../models';

export interface SelectedTransactionDimension {
  field: string;
  value: string;
}

@Component({
  selector: 'app-transaction-catalog',
  templateUrl: './transaction-catalog.html',
})
export class TransactionCatalog {
  @Input() dimensions: TransactionDimensions | null = null;
  @Input() search = '';
  @Output() searchChange = new EventEmitter<string>();
  @Output() close = new EventEmitter<void>();
  @Output() selectValue = new EventEmitter<SelectedTransactionDimension>();

  get groups(): { label: string; field: string; values: string[] }[] {
    if (!this.dimensions) return [];
    return [
      { label: 'Transaction type', field: 'transaction type', values: this.dimensions.transactionTypes },
      { label: 'Transaction subtype', field: 'transaction subtype', values: this.dimensions.transactionSubTypes },
      { label: 'Tax jurisdiction', field: 'tax jurisdiction', values: this.dimensions.taxJurisdictions },
      { label: 'Tax type', field: 'tax type', values: this.dimensions.taxTypes },
      { label: 'Status', field: 'status', values: this.dimensions.statuses },
      { label: 'Currency', field: 'currency', values: this.dimensions.currencies },
    ];
  }

  filterValues(values: string[]): string[] {
    const term = this.search.trim().toLowerCase();
    return term ? values.filter((value) => value.toLowerCase().includes(term)) : values;
  }

  get visibleCount(): number {
    return this.groups.reduce((count, group) => count + this.filterValues(group.values).length, 0);
  }
}

import { Component, OnInit, inject } from '@angular/core';
import { AskPanel } from './components/ask-panel/ask-panel';
import { TransactionCatalog } from './components/transaction-catalog/transaction-catalog';
import { TransactionResults } from './components/transaction-results/transaction-results';
import { UsageSummary } from './components/usage-summary/usage-summary';
import { PaymentTransactionsStore } from './state/payment-transactions.store';

@Component({
  imports: [AskPanel, TransactionCatalog, TransactionResults, UsageSummary],
  selector: 'app-root',
  styleUrl: './app.css',
  templateUrl: './app.html',
})
export class App implements OnInit {
  protected readonly store = inject(PaymentTransactionsStore);

  ngOnInit(): void {
    this.store.initialize();
  }

  protected selectDimension(selection: { field: string; value: string }): void {
    this.store.question.set(
      `Show payment transactions where ${selection.field} is ${selection.value} over the last 30 days`,
    );
    this.store.showCatalog.set(false);
  }
}

import { Injectable, inject, signal } from '@angular/core';
import { AskResponse, TransactionDimensions, UsageSummary } from '../models';
import { PaymentTransactionsApiService } from '../services/payment-transactions-api';

@Injectable({ providedIn: 'root' })
export class PaymentTransactionsStore {
  private readonly api = inject(PaymentTransactionsApiService);

  readonly question = signal('');
  readonly answer = signal<AskResponse | null>(null);
  readonly dimensions = signal<TransactionDimensions | null>(null);
  readonly usage = signal<UsageSummary | null>(null);
  readonly loading = signal(false);
  readonly apiOnline = signal(false);
  readonly error = signal('');
  readonly showCatalog = signal(false);
  readonly dimensionSearch = signal('');

  initialize(): void {
    this.api.health().subscribe({
      next: () => this.apiOnline.set(true),
      error: () => this.apiOnline.set(false),
    });
    this.api.getDimensions().subscribe({
      next: (dimensions) => this.dimensions.set(dimensions),
      error: () => this.dimensions.set(null),
    });
    this.refreshUsage();
  }

  ask(question: string): void {
    if (!question.trim() || this.loading()) {
      return;
    }

    this.loading.set(true);
    this.error.set('');
    this.answer.set(null);
    this.api.ask(question.trim()).subscribe({
      next: (answer) => {
        this.answer.set(answer);
        this.loading.set(false);
        this.refreshUsage();
      },
      error: (error: unknown) => {
        this.error.set(this.getErrorMessage(error));
        this.loading.set(false);
        this.refreshUsage();
      },
    });
  }

  refreshUsage(): void {
    this.api.getUsage().subscribe({
      next: (usage) => this.usage.set(usage),
      error: () => this.usage.set(null),
    });
  }

  toggleCatalog(): void {
    this.showCatalog.update((show) => !show);
  }

  private getErrorMessage(error: unknown): string {
    const response = error as {
      error?: { detail?: string; title?: string; error?: string };
      message?: string;
      status?: number;
    };

    if (response.status === 503) {
      return 'Gemini is not configured. Set Gemini:ApiKey using .NET user-secrets, then restart the backend.';
    }

    return response.error?.detail ?? response.error?.error ?? response.error?.title
      ?? response.message ?? 'The request could not be completed. Check that the .NET API is running.';
  }
}

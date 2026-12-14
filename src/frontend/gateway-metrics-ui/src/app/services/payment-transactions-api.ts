import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { AskResponse, TransactionDimensions, UsageSummary } from '../models';

@Injectable({ providedIn: 'root' })
export class PaymentTransactionsApiService {
  private readonly http = inject(HttpClient);

  health(): Observable<{ status: string }> {
    return this.http.get<{ status: string }>('/api/health');
  }

  getDimensions(): Observable<TransactionDimensions> {
    return this.http.get<TransactionDimensions>('/api/transactions/dimensions');
  }

  getUsage(): Observable<UsageSummary> {
    return this.http.get<UsageSummary>('/api/usage');
  }

  ask(question: string): Observable<AskResponse> {
    return this.http.post<AskResponse>('/api/ask', { question });
  }
}

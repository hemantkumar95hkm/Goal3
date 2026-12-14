export interface AskResponse {
  question: string;
  summary: string;
  intent: string;
  result: PaymentTransactionQueryResult | null;
  dimensions: TransactionDimensions | null;
  toolsCalled: string[];
  assumptions: string[];
  isSimulatedData: boolean;
}

export interface PaymentTransaction {
  transactionId: string;
  transactionDate: string;
  transactionType: string;
  transactionSubType: string;
  taxJurisdiction: string;
  taxType: string;
  taxPeriod: string;
  currency: string;
  grossAmount: number;
  taxAmount: number;
  netAmount: number;
  status: string;
  settlementDate: string | null;
  reference: string;
}

export interface TransactionGroup {
  label: string;
  transactionCount: number;
  value: number | null;
}

export interface PaymentTransactionQueryResult {
  startDate: string;
  endDate: string;
  currency: string;
  amountField: string;
  aggregation: string;
  groupBy: string;
  totalMatched: number;
  totalValue: number | null;
  groups: TransactionGroup[];
  transactions: PaymentTransaction[];
  transactionsTruncated: boolean;
}

export interface TransactionDimensions {
  transactionTypes: string[];
  transactionSubTypes: string[];
  taxJurisdictions: string[];
  taxTypes: string[];
  statuses: string[];
  currencies: string[];
  groupByFields: string[];
  amountFields: string[];
  aggregations: string[];
}

export interface UsageSummary {
  totalCallsLast30Days: number;
  activeDaysLast30Days: number;
  distinctToolsLast30Days: number;
  distinctQueryScopesLast30Days: number;
  callsByTool: { toolName: string; calls: number }[];
}

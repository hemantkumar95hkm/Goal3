import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { App } from './app';
import { PaymentTransactionsApiService } from './services/payment-transactions-api';

describe('App', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [
        {
          provide: PaymentTransactionsApiService,
          useValue: {
            health: () => of({ status: 'ok' }),
            getDimensions: () =>
              of({
                transactionTypes: [],
                transactionSubTypes: [],
                taxJurisdictions: [],
                taxTypes: [],
                statuses: [],
                currencies: [],
                groupByFields: [],
                amountFields: [],
                aggregations: [],
              }),
            getUsage: () =>
              of({
                totalCallsLast30Days: 0,
                activeDaysLast30Days: 0,
                distinctToolsLast30Days: 0,
                distinctQueryScopesLast30Days: 0,
                callsByTool: [],
              }),
            ask: () =>
              of({
                question: '',
                summary: '',
                intent: 'unsupported',
                dimensions: null,
                result: null,
                toolsCalled: [],
                assumptions: [],
                isSimulatedData: true,
              }),
          } satisfies Pick<PaymentTransactionsApiService, 'health' | 'getDimensions' | 'getUsage' | 'ask'>,
        },
      ],
    }).compileComponents();
  });

  it('should create the app', () => {
    const fixture = TestBed.createComponent(App);
    const app = fixture.componentInstance;
    expect(app).toBeTruthy();
  });

  it('should render the payment transaction heading', async () => {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    await fixture.whenStable();
    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.querySelector('h1')?.textContent).toContain('Explore payment transactions');
  });
});

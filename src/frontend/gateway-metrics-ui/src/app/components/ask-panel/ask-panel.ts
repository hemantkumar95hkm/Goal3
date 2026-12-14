import { Component, EventEmitter, Input, Output } from '@angular/core';

@Component({
  selector: 'app-ask-panel',
  templateUrl: './ask-panel.html',
})
export class AskPanel {
  @Input() question = '';
  @Input() loading = false;
  @Input() error = '';

  @Output() questionChange = new EventEmitter<string>();
  @Output() ask = new EventEmitter<void>();
  @Output() selectPrompt = new EventEmitter<string>();

  readonly prompts = [
    'Show completed tax payments in US-CA last quarter',
    'Total gross amount by transaction subtype for the last 90 days',
    'List failed transactions above 50000 USD this year',
    'Show pending VAT remittances for GB',
    'How many refunds were completed in the last 30 days?',
    'Show corporate income tax payments grouped by jurisdiction',
    'What transaction types and statuses are available?',
  ];
}

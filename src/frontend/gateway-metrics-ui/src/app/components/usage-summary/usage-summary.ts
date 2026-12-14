import { Component, Input } from '@angular/core';
import { UsageSummary as UsageSummaryModel } from '../../models';

@Component({
  selector: 'app-usage-summary',
  templateUrl: './usage-summary.html',
})
export class UsageSummary {
  @Input() usage: UsageSummaryModel | null = null;
}

import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { CompareTab } from '../../models/benchmark.models';

@Component({
  selector: 'app-site-header',
  templateUrl: './site-header.component.html',
  styleUrl: './site-header.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SiteHeaderComponent {
  readonly activeTab = input.required<CompareTab>();
  readonly canAddGpu = input<boolean>(false);
  readonly shareNotice = input<string | null>(null);

  readonly tabChange = output<CompareTab>();
  readonly gamesClick = output<void>();
  readonly searchClick = output<void>();
  readonly shareClick = output<void>();
}

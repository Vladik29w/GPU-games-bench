import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { BenchmarkCellDto } from '../../models/benchmark.models';
import {
  buildProofTooltip,
  formatUpscalerTech,
  formatWarningFlag,
  formatWarningShortLabel,
  getSafeProofUrl,
  isUltraQualityGroupedAsQuality,
  shouldShowTechBadge,
} from '../../utils/benchmark-formatters';

@Component({
  selector: 'td[appBenchmarkCell]',
  templateUrl: './benchmark-cell.component.html',
  styleUrl: './benchmark-cell.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    class: 'bench-cell',
    '[class.leader]': 'leader()',
    '[class.missing]': '!cell()',
  },
})
export class BenchmarkCellComponent {
  readonly cell = input<BenchmarkCellDto | null>(null);
  readonly leader = input<boolean>(false);
  readonly rowUpscalerMode = input<string | null>(null);
  readonly gameTitle = input.required<string>();
  readonly gpuName = input.required<string>();

  protected readonly showTechBadge = computed(() => {
    const c = this.cell();
    return c ? shouldShowTechBadge(c) : false;
  });

  protected readonly techBadgeText = computed(() => {
    const c = this.cell();
    return c ? formatUpscalerTech(c.upscalerTech) : '';
  });

  protected readonly isGroupedUltraQuality = computed(() =>
    isUltraQualityGroupedAsQuality(this.rowUpscalerMode(), this.cell()),
  );

  protected readonly techBadgeTooltip = computed(() => {
    const c = this.cell();
    if (!c || !this.isGroupedUltraQuality()) {
      return null;
    }
    return `${formatUpscalerTech(c.upscalerTech)} Ultra Quality (grouped with Quality)`;
  });

  protected readonly techKey = computed(() => this.cell()?.upscalerTech.toLowerCase() ?? '');

  protected readonly warningTitle = computed(() => {
    const flag = this.cell()?.warningFlag;
    return flag ? formatWarningFlag(flag) : '';
  });

  protected readonly warningDisplay = computed(() => {
    const c = this.cell();
    if (!c?.warningFlag) {
      return '';
    }
    if (shouldShowTechBadge(c)) {
      return '⚠';
    }
    const shortLabel = formatWarningShortLabel(c.warningFlag);
    return shortLabel ? `⚠ ${shortLabel}` : '⚠';
  });

  protected readonly proofUrl = computed(() => {
    const c = this.cell();
    return c ? getSafeProofUrl(c.youtubeUrl) : null;
  });

  protected readonly proofTooltip = computed(() => {
    const c = this.cell();
    return c ? buildProofTooltip(c) : '';
  });

  protected readonly proofAriaLabel = computed(() => {
    const c = this.cell();
    if (!c) {
      return '';
    }
    return `Watch YouTube benchmark for ${this.gameTitle()} on ${this.gpuName()} at ${c.timestampSec} seconds`;
  });
}

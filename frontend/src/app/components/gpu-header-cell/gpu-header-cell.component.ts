import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { GpuDto, VendorKey } from '../../models/benchmark.models';
import { formatGpuHeaderSubtitle, normalizeVendor } from '../../utils/benchmark-formatters';

interface VendorLogoMeta {
  src: string;
  srcset: string;
  width: number;
  height: number;
}

const VENDOR_LOGOS: Partial<Record<VendorKey, VendorLogoMeta>> = {
  nvidia: {
    src: '/logos/nvidia-logo.png',
    srcset: '/logos/nvidia-logo.png 1x, /logos/nvidia-logo-2x.png 2x',
    width: 38,
    height: 28,
  },
  amd: {
    src: '/logos/amd-logo.png',
    srcset: '/logos/amd-logo.png 1x, /logos/amd-logo-2x.png 2x',
    width: 63,
    height: 15,
  },
  intel: {
    src: '/logos/intel-logo.png',
    srcset: '/logos/intel-logo.png 1x, /logos/intel-logo-2x.png 2x',
    width: 49,
    height: 19,
  },
};

@Component({
  selector: 'th[appGpuHeaderCell]',
  templateUrl: './gpu-header-cell.component.html',
  styleUrl: './gpu-header-cell.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    scope: 'col',
    class: 'gpu-header-cell',
    '[attr.data-vendor]': 'vendorKey()',
  },
})
export class GpuHeaderCellComponent {
  readonly gpu = input.required<GpuDto>();

  readonly remove = output<string>();

  protected readonly vendorKey = computed<VendorKey>(() => normalizeVendor(this.gpu().vendor));
  protected readonly logo = computed<VendorLogoMeta | null>(
    () => VENDOR_LOGOS[this.vendorKey()] ?? null,
  );
  protected readonly subtitle = computed(() => formatGpuHeaderSubtitle(this.gpu()));
}

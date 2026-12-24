import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  PLATFORM_ID,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import {
  AvailableFiltersDto,
  BenchmarkCellDto,
  CompareFilters,
  CompareRowDto,
  CompareTab,
  GameDto,
  GpuDto,
  MAX_COMPARE_GPUS,
  VendorKey,
} from '../../models/benchmark.models';
import {
  SpecKey,
  formatFrameGen,
  formatSelectedCount,
  formatSettingsSubtitle,
  formatSpecValue,
  formatUpscalePill,
  formatVramSpec,
  hasGroupedUltraQualityCell,
  isBestSpecValue,
  isLeaderCell,
  normalizeVendor,
} from '../../utils/benchmark-formatters';
import { BenchmarkCellComponent } from '../benchmark-cell/benchmark-cell.component';
import { FilterBarComponent } from '../filter-bar/filter-bar.component';
import { GpuHeaderCellComponent } from '../gpu-header-cell/gpu-header-cell.component';
import { GpuPickerComponent } from '../gpu-picker/gpu-picker.component';

interface SpecRowDef {
  key: SpecKey;
  label: string;
  getValue: (gpu: GpuDto) => string;
}

const SPEC_ROWS: readonly SpecRowDef[] = [
  { key: 'vendor', label: 'Vendor', getValue: (gpu) => formatSpecValue(gpu.vendor) },
  { key: 'vram', label: 'VRAM / Memory Type', getValue: (gpu) => formatVramSpec(gpu) },
  {
    key: 'bus',
    label: 'Memory Bus',
    getValue: (gpu) => formatSpecValue(gpu.busWidthBit, 'bit'),
  },
  {
    key: 'boost',
    label: 'Boost Clock',
    getValue: (gpu) => formatSpecValue(gpu.boostClockMhz, 'MHz'),
  },
  { key: 'tdp', label: 'TDP', getValue: (gpu) => formatSpecValue(gpu.tdpW, 'W') },
];

@Component({
  selector: 'app-compare-table',
  imports: [GpuHeaderCellComponent, BenchmarkCellComponent, GpuPickerComponent, FilterBarComponent],
  templateUrl: './compare-table.component.html',
  styleUrl: './compare-table.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CompareTableComponent {
  private readonly platformId = inject(PLATFORM_ID);
  private readonly destroyRef = inject(DestroyRef);
  private readonly isBrowser = isPlatformBrowser(this.platformId);

  private readonly gpuPicker = viewChild(GpuPickerComponent);
  private readonly filterBar = viewChild(FilterBarComponent);
  private readonly tablistEl = viewChild<ElementRef<HTMLElement>>('tablistEl');
  private readonly tabBenchmarksEl = viewChild<ElementRef<HTMLButtonElement>>('tabBenchmarks');
  private readonly tabSpecsEl = viewChild<ElementRef<HTMLButtonElement>>('tabSpecs');

  private pillRafId: number | null = null;
  private tabResizeObserver: ResizeObserver | null = null;
  private destroyed = false;

  readonly allGpus = input.required<readonly GpuDto[]>();
  readonly allGames = input.required<readonly GameDto[]>();
  readonly selectedGpus = input.required<readonly GpuDto[]>();
  readonly selectedSlugs = input.required<readonly string[]>();
  readonly maxGpus = input<number>(MAX_COMPARE_GPUS);
  readonly activeTab = input.required<CompareTab>();
  readonly filters = input.required<CompareFilters>();
  readonly availableFilters = input<AvailableFiltersDto | null>(null);
  readonly rows = input.required<readonly CompareRowDto[]>();
  readonly loadingCompare = input<boolean>(false);
  readonly compareError = input<string | null>(null);
  readonly hasFilters = input<boolean>(false);
  readonly canClearCorner = input<boolean>(false);

  readonly tabChange = output<CompareTab>();
  readonly addGpu = output<string>();
  readonly removeGpu = output<string>();
  readonly clearAll = output<void>();
  readonly restoreDefaults = output<void>();
  readonly retryCompare = output<void>();
  readonly filtersChange = output<Partial<CompareFilters>>();
  readonly resetFilters = output<void>();

  protected readonly specRows = SPEC_ROWS;
  protected readonly columnCount = computed(() => this.selectedGpus().length + 2);
  protected readonly hasUltraQualityFootnote = computed(() =>
    hasGroupedUltraQualityCell(this.rows(), this.selectedSlugs()),
  );
  protected readonly pillLeft = signal(0);
  protected readonly pillWidth = signal(0);
  protected readonly pillReady = signal(false);
  protected readonly pillAnimated = signal(false);

  protected readonly formatSelectedCount = formatSelectedCount;
  protected readonly formatSettingsSubtitle = formatSettingsSubtitle;
  protected readonly formatFrameGen = formatFrameGen;

  constructor() {
    this.destroyRef.onDestroy(() => {
      this.destroyed = true;
      if (this.pillRafId !== null && typeof cancelAnimationFrame !== 'undefined') {
        cancelAnimationFrame(this.pillRafId);
      }
      this.tabResizeObserver?.disconnect();
    });

    if (this.isBrowser) {
      effect(() => {
        const tab = this.activeTab();
        const tablist = this.tablistEl()?.nativeElement;
        const benchBtn = this.tabBenchmarksEl()?.nativeElement;
        const specsBtn = this.tabSpecsEl()?.nativeElement;
        if (!tablist || !benchBtn || !specsBtn) {
          return;
        }
        this.ensureTabObserver(tablist);
        const activeBtn = tab === 'specs' ? specsBtn : benchBtn;
        this.updatePillPosition(activeBtn);
      });

      document.fonts?.ready.then(() => {
        if (!this.destroyed) {
          this.syncActivePill();
        }
      });
    }
  }

  private ensureTabObserver(tablist: HTMLElement): void {
    if (this.tabResizeObserver || typeof ResizeObserver === 'undefined') {
      return;
    }
    this.tabResizeObserver = new ResizeObserver(() => {
      if (!this.destroyed) {
        this.syncActivePill();
      }
    });
    this.tabResizeObserver.observe(tablist);
  }

  private syncActivePill(): void {
    const activeBtn =
      this.activeTab() === 'specs'
        ? this.tabSpecsEl()?.nativeElement
        : this.tabBenchmarksEl()?.nativeElement;
    if (activeBtn) {
      this.updatePillPosition(activeBtn);
    }
  }

  private updatePillPosition(activeBtn: HTMLButtonElement): void {
    if (activeBtn.offsetWidth <= 0) {
      return;
    }
    this.pillLeft.set(activeBtn.offsetLeft);
    this.pillWidth.set(activeBtn.offsetWidth);
    if (!this.pillReady()) {
      this.pillReady.set(true);
      if (typeof requestAnimationFrame !== 'undefined') {
        this.pillRafId = requestAnimationFrame(() => {
          this.pillRafId = null;
          if (!this.destroyed) {
            this.pillAnimated.set(true);
          }
        });
      } else {
        this.pillAnimated.set(true);
      }
    }
  }

  openGpuSearch(): void {
    this.gpuPicker()?.openPanel();
  }

  openGamesFilter(): void {
    this.filterBar()?.openGameMenu();
  }

  protected onTabKeydown(event: KeyboardEvent): void {
    if (
      event.key !== 'ArrowLeft' &&
      event.key !== 'ArrowRight' &&
      event.key !== 'Home' &&
      event.key !== 'End'
    ) {
      return;
    }
    event.preventDefault();
    const order: CompareTab[] = ['benchmarks', 'specs'];
    const currentIdx = order.indexOf(this.activeTab());
    let nextTab: CompareTab = this.activeTab();
    if (event.key === 'Home') {
      nextTab = order[0];
    } else if (event.key === 'End') {
      nextTab = order[order.length - 1];
    } else {
      const delta = event.key === 'ArrowRight' ? 1 : -1;
      nextTab = order[(currentIdx + delta + order.length) % order.length];
    }
    const tablist = event.currentTarget as HTMLElement | null;
    this.tabChange.emit(nextTab);
    if (this.isBrowser) {
      queueMicrotask(() => {
        tablist?.querySelector<HTMLButtonElement>(`#tab-${nextTab}`)?.focus();
      });
    }
  }

  protected vendorKey(vendor: string): VendorKey {
    return normalizeVendor(vendor);
  }

  protected getCell(row: CompareRowDto, slug: string): BenchmarkCellDto | null {
    return row.resultsByGpu[slug] ?? null;
  }

  protected isLeader(row: CompareRowDto, cell: BenchmarkCellDto | null): boolean {
    return isLeaderCell(row, cell, this.selectedSlugs());
  }

  protected isBestSpec(key: SpecKey, gpu: GpuDto): boolean {
    return isBestSpecValue(key, gpu, this.selectedGpus());
  }

  protected getUpscalePill(row: CompareRowDto): string | null {
    return formatUpscalePill(row);
  }

  protected trackRow(row: CompareRowDto): string {
    return [
      row.gameSlug,
      row.resolution,
      row.preset,
      row.upscalerMode,
      row.rtLevel,
      row.frameGenMode,
    ].join('|');
  }
}

import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DOCUMENT,
  DestroyRef,
  ElementRef,
  PLATFORM_ID,
  afterNextRender,
  computed,
  inject,
  input,
  linkedSignal,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { GpuDto, MAX_COMPARE_GPUS, VendorKey } from '../../models/benchmark.models';
import { filterAvailableGpus, normalizeVendor } from '../../utils/benchmark-formatters';

interface VendorChip {
  readonly value: VendorKey | 'all';
  readonly label: string;
}

const VENDOR_CHIPS: readonly VendorChip[] = [
  { value: 'all', label: 'All' },
  { value: 'nvidia', label: 'NVIDIA' },
  { value: 'amd', label: 'AMD' },
  { value: 'intel', label: 'Intel' },
];

const nextIdByDoc = new WeakMap<Document, number>();

function allocateInstanceId(doc: Document): number {
  const next = (nextIdByDoc.get(doc) ?? 0) + 1;
  nextIdByDoc.set(doc, next);
  return next;
}

@Component({
  selector: 'app-gpu-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './gpu-picker.component.html',
  styleUrl: './gpu-picker.component.scss',
})
export class GpuPickerComponent {
  private readonly platformId = inject(PLATFORM_ID);
  private readonly document = inject(DOCUMENT);
  private readonly destroyRef = inject(DestroyRef);
  private readonly hostRef = inject<ElementRef<HTMLElement>>(ElementRef);

  private readonly instanceId = allocateInstanceId(this.document);
  private fallbackListenersAbort: AbortController | null = null;

  readonly allGpus = input.required<readonly GpuDto[]>();
  readonly selectedSlugs = input.required<readonly string[]>();
  readonly maxGpus = input<number>(MAX_COMPARE_GPUS);
  readonly disabled = input<boolean>(false);
  readonly buttonLabel = input<string>('+ Add GPU');

  readonly gpuSelected = output<string>();

  protected readonly triggerButton = viewChild<ElementRef<HTMLButtonElement>>('triggerButton');
  protected readonly panelEl = viewChild<ElementRef<HTMLDivElement>>('panelEl');
  protected readonly searchInput = viewChild<ElementRef<HTMLInputElement>>('searchInput');

  protected readonly isBrowser = isPlatformBrowser(this.platformId);
  protected readonly supportsNativePopover = signal(false);

  protected readonly anchorName = `--gpu-picker-trigger-${this.instanceId}`;
  protected readonly panelId = `gpu-picker-panel-${this.instanceId}`;
  protected readonly searchId = `gpu-picker-search-${this.instanceId}`;
  protected readonly listboxId = `gpu-picker-listbox-${this.instanceId}`;

  protected readonly vendorChips = VENDOR_CHIPS;
  protected readonly isOpen = signal(false);
  protected readonly searchQuery = signal('');
  protected readonly vendorFilter = signal<VendorKey | 'all'>('all');

  protected readonly filteredGpus = computed(() =>
    filterAvailableGpus(
      this.allGpus(),
      this.selectedSlugs(),
      this.searchQuery(),
      this.vendorFilter(),
    ),
  );

  protected readonly activeIndex = linkedSignal<number, number>({
    source: () => this.filteredGpus().length,
    computation: (count, previous) => {
      if (count === 0) {
        return -1;
      }
      const prev = previous?.value ?? 0;
      if (prev < 0) {
        return 0;
      }
      return Math.min(prev, count - 1);
    },
  });

  protected readonly activeOptionId = computed(() => {
    const idx = this.activeIndex();
    return idx >= 0 && idx < this.filteredGpus().length ? this.optionId(idx) : null;
  });

  protected readonly isAtLimit = computed(() => this.selectedSlugs().length >= this.maxGpus());

  protected readonly hasAnyRemaining = computed(
    () => !this.isAtLimit() && this.allGpus().length > this.selectedSlugs().length,
  );

  protected readonly slotCaption = computed(() => {
    const count = this.selectedSlugs().length;
    if (count >= this.maxGpus()) {
      return `Max ${this.maxGpus()} GPUs`;
    }
    return `Slot ${count + 1} of ${this.maxGpus()}`;
  });

  protected readonly triggerAriaLabel = computed(() => {
    if (this.isAtLimit()) {
      return `Maximum of ${this.maxGpus()} GPUs selected`;
    }
    return this.hasAnyRemaining()
      ? 'Add GPU to comparison'
      : 'All available GPUs are already added';
  });

  protected readonly triggerText = computed(() => {
    if (this.isAtLimit()) {
      return 'Limit reached';
    }
    return this.hasAnyRemaining() ? this.buttonLabel() : 'All added';
  });

  constructor() {
    afterNextRender(() => {
      if (typeof HTMLElement !== 'undefined' && Object.hasOwn(HTMLElement.prototype, 'showPopover')) {
        this.supportsNativePopover.set(true);
      }
    });

    this.destroyRef.onDestroy(() => {
      this.detachFallbackListeners();
    });
  }

  openPanel(): void {
    if (this.disabled() || !this.hasAnyRemaining() || this.isOpen()) {
      if (this.isOpen()) {
        this.searchInput()?.nativeElement.focus();
      }
      return;
    }
    this.togglePanel();
  }

  protected optionId(index: number): string {
    return `gpu-opt-${this.instanceId}-${index}`;
  }

  protected vendorKey(vendor: string): VendorKey {
    return normalizeVendor(vendor);
  }

  protected togglePanel(): void {
    if (this.disabled() || !this.hasAnyRemaining()) {
      return;
    }

    if (this.supportsNativePopover()) {
      const panel = this.panelEl()?.nativeElement;
      if (!panel) {
        return;
      }
      try {
        if (panel.matches(':popover-open')) {
          panel.hidePopover();
        } else {
          panel.showPopover();
        }
      } catch {
        this.setFallbackOpen(!this.isOpen());
      }
      return;
    }

    this.setFallbackOpen(!this.isOpen());
  }

  protected onNativeToggle(event: Event): void {
    if (!this.supportsNativePopover()) {
      return;
    }
    const newState = (event as Event & { newState?: string }).newState;
    const opened = newState === 'open';
    this.isOpen.set(opened);
    if (opened) {
      this.prepareOpenState();
    }
  }

  protected onSearchInput(event: Event): void {
    const target = event.target as HTMLInputElement;
    this.searchQuery.set(target.value);
    this.activeIndex.set(this.filteredGpus().length > 0 ? 0 : -1);
  }

  protected setVendorFilter(vendor: VendorKey | 'all'): void {
    this.vendorFilter.set(vendor);
    this.activeIndex.set(this.filteredGpus().length > 0 ? 0 : -1);
  }

  protected onSearchKeydown(event: KeyboardEvent): void {
    const list = this.filteredGpus();
    if (event.key === 'ArrowDown') {
      event.preventDefault();
      if (list.length > 0) {
        const next = (this.activeIndex() + 1) % list.length;
        this.activeIndex.set(next);
        this.scrollOptionIntoView(next);
      }
    } else if (event.key === 'ArrowUp') {
      event.preventDefault();
      if (list.length > 0) {
        const current = this.activeIndex();
        const next = current <= 0 ? list.length - 1 : current - 1;
        this.activeIndex.set(next);
        this.scrollOptionIntoView(next);
      }
    } else if (event.key === 'Home') {
      event.preventDefault();
      if (list.length > 0) {
        this.activeIndex.set(0);
        this.scrollOptionIntoView(0);
      }
    } else if (event.key === 'End') {
      event.preventDefault();
      if (list.length > 0) {
        const last = list.length - 1;
        this.activeIndex.set(last);
        this.scrollOptionIntoView(last);
      }
    } else if (event.key === 'Enter') {
      event.preventDefault();
      const target = list[this.activeIndex()];
      if (target) {
        this.selectGpu(target.slug);
      }
    } else if (event.key === 'Escape' && !this.supportsNativePopover()) {
      event.preventDefault();
      this.closePanel(true);
    }
  }

  protected selectGpu(slug: string): void {
    this.gpuSelected.emit(slug);
    this.closePanel(true);
  }

  protected closePanel(restoreFocus = false): void {
    if (this.supportsNativePopover()) {
      const panel = this.panelEl()?.nativeElement;
      if (panel) {
        try {
          if (panel.matches(':popover-open')) {
            panel.hidePopover();
          }
        } catch {
          // Ignore invalid state if already hidden
        }
      }
    }
    this.detachFallbackListeners();
    this.isOpen.set(false);
    if (restoreFocus) {
      this.triggerButton()?.nativeElement.focus();
    }
  }

  private setFallbackOpen(nextOpen: boolean): void {
    this.isOpen.set(nextOpen);
    if (nextOpen) {
      this.attachFallbackListeners();
      this.prepareOpenState();
    } else {
      this.detachFallbackListeners();
    }
  }

  private attachFallbackListeners(): void {
    if (!this.isBrowser) {
      return;
    }
    this.detachFallbackListeners();
    const controller = new AbortController();
    this.fallbackListenersAbort = controller;

    this.document.addEventListener(
      'click',
      (event: MouseEvent) => {
        const target = event.target as Node | null;
        if (target && !this.hostRef.nativeElement.contains(target)) {
          this.closePanel(false);
        }
      },
      { signal: controller.signal },
    );

    this.document.addEventListener(
      'keydown',
      (event: KeyboardEvent) => {
        if (event.key === 'Escape') {
          this.closePanel(true);
        }
      },
      { signal: controller.signal },
    );
  }

  private detachFallbackListeners(): void {
    this.fallbackListenersAbort?.abort();
    this.fallbackListenersAbort = null;
  }

  private prepareOpenState(): void {
    this.searchQuery.set('');
    this.vendorFilter.set('all');
    this.activeIndex.set(this.filteredGpus().length > 0 ? 0 : -1);
    if (this.isBrowser) {
      queueMicrotask(() => {
        this.searchInput()?.nativeElement.focus();
      });
    }
  }

  private scrollOptionIntoView(index: number): void {
    if (!this.isBrowser || index < 0) {
      return;
    }
    const el = this.panelEl()?.nativeElement.querySelector<HTMLElement>(
      `#${this.optionId(index)}`,
    );
    if (el && typeof el.scrollIntoView === 'function') {
      el.scrollIntoView({ block: 'nearest' });
    }
  }
}

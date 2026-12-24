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
import {
  AvailableFiltersDto,
  CANONICAL_PRESETS,
  CANONICAL_RESOLUTIONS,
  CANONICAL_UPSCALER_MODES,
  CompareFilters,
  GameDto,
} from '../../models/benchmark.models';
import {
  formatPreset,
  formatResolution,
  formatUpscalerMode,
  hasActiveFilters,
  mergeFilterOptions,
} from '../../utils/benchmark-formatters';

interface GameOptionItem {
  readonly slug: string | null;
  readonly title: string;
  readonly releaseYear: number | null;
}

const nextIdByDoc = new WeakMap<Document, number>();

function allocateInstanceId(doc: Document): number {
  const next = (nextIdByDoc.get(doc) ?? 0) + 1;
  nextIdByDoc.set(doc, next);
  return next;
}

@Component({
  selector: 'app-filter-bar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './filter-bar.component.html',
  styleUrl: './filter-bar.component.scss',
})
export class FilterBarComponent {
  private readonly platformId = inject(PLATFORM_ID);
  private readonly document = inject(DOCUMENT);
  private readonly destroyRef = inject(DestroyRef);
  private readonly hostRef = inject<ElementRef<HTMLElement>>(ElementRef);

  private readonly instanceId = allocateInstanceId(this.document);
  private fallbackListenersAbort: AbortController | null = null;

  readonly games = input.required<readonly GameDto[]>();
  readonly availableFilters = input<AvailableFiltersDto | null>(null);
  readonly filters = input.required<CompareFilters>();

  readonly filtersChange = output<Partial<CompareFilters>>();
  readonly resetFilters = output<void>();

  protected readonly gamePanelEl = viewChild<ElementRef<HTMLDivElement>>('gamePanelEl');
  protected readonly gameSearchInput = viewChild<ElementRef<HTMLInputElement>>('gameSearchInput');
  protected readonly gameTriggerBtn = viewChild<ElementRef<HTMLButtonElement>>('gameTriggerBtn');

  protected readonly isBrowser = isPlatformBrowser(this.platformId);
  protected readonly supportsNativePopover = signal(false);

  protected readonly anchorName = `--game-filter-trigger-${this.instanceId}`;
  protected readonly gameLabelId = `filter-game-label-${this.instanceId}`;
  protected readonly gameValueId = `game-trigger-value-${this.instanceId}`;
  protected readonly panelId = `game-filter-panel-${this.instanceId}`;
  protected readonly searchId = `game-filter-search-${this.instanceId}`;
  protected readonly listboxId = `game-filter-listbox-${this.instanceId}`;

  protected readonly gameOpen = signal(false);
  protected readonly gameQuery = signal('');

  protected readonly resolutions = computed(() =>
    mergeFilterOptions(
      this.availableFilters()?.resolutions,
      this.filters().res,
      CANONICAL_RESOLUTIONS,
    ),
  );

  protected readonly presets = computed(() =>
    mergeFilterOptions(this.availableFilters()?.presets, this.filters().preset, CANONICAL_PRESETS),
  );

  protected readonly upscalerModes = computed(() =>
    mergeFilterOptions(
      this.availableFilters()?.upscalerModes,
      this.filters().upscalerMode,
      CANONICAL_UPSCALER_MODES,
    ),
  );

  protected readonly activeFiltersPresent = computed(() => hasActiveFilters(this.filters()));

  protected readonly selectedGameTitle = computed(() => {
    const slug = this.filters().game;
    if (!slug) {
      return 'All games';
    }
    return this.games().find((g) => g.slug === slug)?.title ?? slug;
  });

  protected readonly filteredGames = computed(() => {
    const q = this.gameQuery().trim().toLowerCase();
    const list = this.games();
    if (!q) {
      return list;
    }
    return list.filter(
      (g) => g.title.toLowerCase().includes(q) || g.slug.toLowerCase().includes(q),
    );
  });

  protected readonly gameOptions = computed<readonly GameOptionItem[]>(() => {
    const filtered = this.filteredGames().map((g) => ({
      slug: g.slug,
      title: g.title,
      releaseYear: g.releaseYear,
    }));
    if (this.gameQuery().trim()) {
      return filtered;
    }
    return [{ slug: null, title: 'All games', releaseYear: null }, ...filtered];
  });

  protected readonly activeGameIndex = linkedSignal<number, number>({
    source: () => this.gameOptions().length,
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

  protected readonly activeGameOptionId = computed(() => {
    const idx = this.activeGameIndex();
    return idx >= 0 && idx < this.gameOptions().length ? this.gameOptionId(idx) : null;
  });

  protected readonly formatResolution = formatResolution;
  protected readonly formatPreset = formatPreset;
  protected readonly formatUpscalerMode = formatUpscalerMode;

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

  openGameMenu(): void {
    if (!this.gameOpen()) {
      this.toggleGameMenu();
    } else {
      this.gameSearchInput()?.nativeElement.focus();
    }
  }

  protected gameOptionId(index: number): string {
    return `game-opt-${this.instanceId}-${index}`;
  }

  protected onSelectChange(key: 'res' | 'preset' | 'upscalerMode', event: Event): void {
    const value = (event.target as HTMLSelectElement).value.trim();
    this.filtersChange.emit({ [key]: value || null });
  }

  protected onToggleChange(key: 'rt' | 'fg' | 'completeOnly', event: Event): void {
    const checked = (event.target as HTMLInputElement).checked;
    this.filtersChange.emit({ [key]: checked });
  }

  protected toggleGameMenu(): void {
    if (this.supportsNativePopover()) {
      const panel = this.gamePanelEl()?.nativeElement;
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
        this.setFallbackOpen(!this.gameOpen());
      }
      return;
    }
    this.setFallbackOpen(!this.gameOpen());
  }

  protected onNativeGameToggle(event: Event): void {
    if (!this.supportsNativePopover()) {
      return;
    }
    const opened = (event as Event & { newState?: string }).newState === 'open';
    this.gameOpen.set(opened);
    if (opened) {
      this.prepareGameSearch();
    }
  }

  protected onGameSearch(event: Event): void {
    this.gameQuery.set((event.target as HTMLInputElement).value);
    this.activeGameIndex.set(this.gameOptions().length > 0 ? 0 : -1);
  }

  protected onGameSearchKeydown(event: KeyboardEvent): void {
    const options = this.gameOptions();
    if (event.key === 'ArrowDown') {
      event.preventDefault();
      if (options.length > 0) {
        const next = (this.activeGameIndex() + 1) % options.length;
        this.activeGameIndex.set(next);
        this.scrollOptionIntoView(next);
      }
    } else if (event.key === 'ArrowUp') {
      event.preventDefault();
      if (options.length > 0) {
        const current = this.activeGameIndex();
        const next = current <= 0 ? options.length - 1 : current - 1;
        this.activeGameIndex.set(next);
        this.scrollOptionIntoView(next);
      }
    } else if (event.key === 'Home') {
      event.preventDefault();
      if (options.length > 0) {
        this.activeGameIndex.set(0);
        this.scrollOptionIntoView(0);
      }
    } else if (event.key === 'End') {
      event.preventDefault();
      if (options.length > 0) {
        const last = options.length - 1;
        this.activeGameIndex.set(last);
        this.scrollOptionIntoView(last);
      }
    } else if (event.key === 'Enter') {
      event.preventDefault();
      const target = options[this.activeGameIndex()];
      if (target) {
        this.pickGame(target.slug);
      }
    } else if (event.key === 'Escape' && !this.supportsNativePopover()) {
      event.preventDefault();
      this.closeGameMenu(true);
    }
  }

  protected pickGame(slug: string | null): void {
    this.filtersChange.emit({ game: slug });
    this.closeGameMenu(true);
  }

  protected closeGameMenu(restoreFocus = false): void {
    if (this.supportsNativePopover()) {
      const panel = this.gamePanelEl()?.nativeElement;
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
    this.gameOpen.set(false);
    if (restoreFocus) {
      this.gameTriggerBtn()?.nativeElement.focus();
    }
  }

  private setFallbackOpen(next: boolean): void {
    this.gameOpen.set(next);
    if (next) {
      this.attachFallbackListeners();
      this.prepareGameSearch();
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
          this.closeGameMenu(false);
        }
      },
      { signal: controller.signal },
    );

    this.document.addEventListener(
      'keydown',
      (event: KeyboardEvent) => {
        if (event.key === 'Escape') {
          this.closeGameMenu(true);
        }
      },
      { signal: controller.signal },
    );
  }

  private detachFallbackListeners(): void {
    this.fallbackListenersAbort?.abort();
    this.fallbackListenersAbort = null;
  }

  private prepareGameSearch(): void {
    this.gameQuery.set('');
    const currentSlug = this.filters().game;
    const selectedIdx = this.gameOptions().findIndex((opt) => opt.slug === currentSlug);
    this.activeGameIndex.set(selectedIdx >= 0 ? selectedIdx : this.gameOptions().length > 0 ? 0 : -1);
    if (this.isBrowser) {
      queueMicrotask(() => {
        this.gameSearchInput()?.nativeElement.focus();
        this.scrollOptionIntoView(this.activeGameIndex());
      });
    }
  }

  private scrollOptionIntoView(index: number): void {
    if (!this.isBrowser || index < 0) {
      return;
    }
    const el = this.gamePanelEl()?.nativeElement.querySelector<HTMLElement>(
      `#${this.gameOptionId(index)}`,
    );
    if (el && typeof el.scrollIntoView === 'function') {
      el.scrollIntoView({ block: 'nearest' });
    }
  }
}

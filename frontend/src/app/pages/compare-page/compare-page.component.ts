import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  PLATFORM_ID,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Title } from '@angular/platform-browser';
import { ActivatedRoute, ParamMap, Router } from '@angular/router';
import { Subject, catchError, forkJoin, of, switchMap } from 'rxjs';
import { CompareTableComponent } from '../../components/compare-table/compare-table.component';
import { SiteFooterComponent } from '../../components/site-footer/site-footer.component';
import { SiteHeaderComponent } from '../../components/site-header/site-header.component';
import {
  CompareFilters,
  CompareResponseDto,
  CompareRowDto,
  CompareTab,
  EMPTY_FILTERS,
  GameDto,
  GpuDto,
  MAX_COMPARE_GPUS,
} from '../../models/benchmark.models';
import { GpuBenchApiService } from '../../services/gpu-bench-api.service';
import {
  filterCompareRows,
  filtersEqual,
  hasActiveFilters,
  parseGpuSlugsParam,
  parseTabParam,
  pickDefaultGpuSlugs,
} from '../../utils/benchmark-formatters';

interface CompareRequestPayload {
  slugs: string[];
  filters: CompareFilters;
}

@Component({
  selector: 'app-compare-page',
  imports: [SiteHeaderComponent, CompareTableComponent, SiteFooterComponent],
  templateUrl: './compare-page.component.html',
  styleUrl: './compare-page.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ComparePageComponent implements OnInit {
  private readonly platformId = inject(PLATFORM_ID);
  private readonly destroyRef = inject(DestroyRef);
  private readonly titleService = inject(Title);
  private readonly api = inject(GpuBenchApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  private readonly compareTable = viewChild(CompareTableComponent);

  private readonly compareTrigger$ = new Subject<CompareRequestPayload>();
  private lastCompareKey = '';
  private initialized = false;
  private copiedTimer: ReturnType<typeof setTimeout> | null = null;
  protected readonly isBrowser = isPlatformBrowser(this.platformId);

  protected readonly maxGpus = MAX_COMPARE_GPUS;
  protected readonly allGpus = signal<GpuDto[]>([]);
  protected readonly allGames = signal<GameDto[]>([]);
  protected readonly selectedSlugs = signal<string[]>([]);
  protected readonly activeTab = signal<CompareTab>('benchmarks');
  protected readonly filters = signal<CompareFilters>({ ...EMPTY_FILTERS });

  protected readonly compareData = signal<CompareResponseDto | null>(null);
  protected readonly loadingCatalog = signal(false);
  protected readonly loadingCompare = signal(false);
  protected readonly catalogError = signal<string | null>(null);
  protected readonly compareError = signal<string | null>(null);
  protected readonly shareNotice = signal<string | null>(null);

  protected readonly selectedGpus = computed<GpuDto[]>(() => {
    const slugs = this.selectedSlugs();
    if (slugs.length === 0) {
      return [];
    }
    const map = new Map<string, GpuDto>();
    for (const gpu of this.allGpus()) {
      map.set(gpu.slug, gpu);
    }
    for (const gpu of this.compareData()?.gpus ?? []) {
      map.set(gpu.slug, gpu);
    }
    return slugs
      .map((slug) => map.get(slug))
      .filter((gpu): gpu is GpuDto => gpu !== undefined);
  });

  protected readonly rows = computed<CompareRowDto[]>(() =>
    filterCompareRows(this.compareData()?.rows ?? [], this.filters(), this.selectedSlugs()),
  );
  protected readonly availableFilters = computed(
    () => this.compareData()?.availableFilters ?? null,
  );
  protected readonly hasFilters = computed(() => hasActiveFilters(this.filters()));
  protected readonly canAddGpu = computed(
    () =>
      !this.loadingCatalog() &&
      this.selectedSlugs().length < this.maxGpus &&
      this.allGpus().length > 0,
  );
  protected readonly canClearCorner = computed(
    () => this.selectedSlugs().length > 0 || this.hasFilters(),
  );

  constructor() {
    this.destroyRef.onDestroy(() => {
      if (this.copiedTimer !== null) {
        clearTimeout(this.copiedTimer);
      }
    });

    this.compareTrigger$
      .pipe(
        switchMap(({ slugs, filters }) => {
          if (slugs.length === 0) {
            this.loadingCompare.set(false);
            this.compareError.set(null);
            this.compareData.set(null);
            return of(null);
          }

          this.loadingCompare.set(true);
          this.compareError.set(null);

          return this.api.compare(slugs, filters).pipe(
            catchError((err: { status?: number }) => {
              this.loadingCompare.set(false);
              if (err?.status === 404) {
                this.compareData.set(null);
                this.compareError.set('Selected GPUs were not found in the database.');
              } else {
                this.compareError.set(
                  'Could not load benchmarks. Check that the API server is running.',
                );
              }
              return of(undefined);
            }),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((response) => {
        if (response === undefined) {
          return;
        }
        this.loadingCompare.set(false);
        this.compareData.set(response);
      });

    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe((paramMap) => {
      if (!this.initialized) {
        return;
      }
      this.applyQueryParams(
        paramMap.get('gpus'),
        paramMap.get('tab'),
        this.readFiltersFromQueryMap(paramMap),
        false,
      );
    });
  }

  ngOnInit(): void {
    const q = this.route.snapshot.queryParamMap;
    const initialTab = parseTabParam(q.get('tab'));
    this.activeTab.set(initialTab);
    this.titleService.setTitle('GPU Comparison — GPU Games Bench');
    this.filters.set(this.readFiltersFromQueryMap(q));

    if (this.isBrowser) {
      this.loadCatalog();
    }
  }

  protected loadCatalog(): void {
    this.loadingCatalog.set(true);
    this.catalogError.set(null);

    forkJoin({
      gpus: this.api.getGpus(),
      games: this.api.getGames().pipe(catchError(() => of([] as GameDto[]))),
    })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ gpus, games }) => {
          this.allGpus.set(gpus);
          this.allGames.set(games);
          this.loadingCatalog.set(false);

          const q = this.route.snapshot.queryParamMap;
          const parsedFilters = this.readFiltersFromQueryMap(q);
          const tab = parseTabParam(q.get('tab'));
          const hasGpusParam = q.has('gpus');

          this.initialized = true;

          if (!hasGpusParam) {
            const defaults = pickDefaultGpuSlugs(gpus);
            this.selectedSlugs.set(defaults);
            this.activeTab.set(tab);
            this.filters.set(parsedFilters);
            this.syncUrl(defaults, tab, parsedFilters, true);
            this.requestCompare(defaults, parsedFilters, true);
          } else {
            this.applyQueryParams(q.get('gpus'), q.get('tab'), parsedFilters, true);
          }
        },
        error: () => {
          this.loadingCatalog.set(false);
          this.catalogError.set(
            'Could not connect to the GPU Games Bench API. Make sure the backend is available at /api.',
          );
        },
      });
  }

  protected retryCompare(): void {
    this.requestCompare(this.selectedSlugs(), this.filters(), true);
  }

  protected setTab(tab: CompareTab): void {
    if (this.activeTab() === tab) {
      return;
    }
    this.activeTab.set(tab);
    this.syncUrl(this.selectedSlugs(), tab, this.filters(), false);
  }

  protected openGamesFilter(): void {
    this.setTab('benchmarks');
    if (this.isBrowser) {
      queueMicrotask(() => {
        this.compareTable()?.openGamesFilter();
      });
    }
  }

  protected openGpuSearch(): void {
    this.compareTable()?.openGpuSearch();
  }

  protected async shareComparison(): Promise<void> {
    if (!this.isBrowser) {
      return;
    }
    const url = window.location.href;
    let message = 'Copy link from address bar';
    try {
      await navigator.clipboard.writeText(url);
      message = 'Link copied';
    } catch {
      // Clipboard API may be unavailable outside secure contexts
    }
    this.shareNotice.set(message);
    if (this.copiedTimer !== null) {
      clearTimeout(this.copiedTimer);
    }
    this.copiedTimer = setTimeout(() => {
      this.shareNotice.set(null);
      this.copiedTimer = null;
    }, 2200);
  }

  protected addGpu(slug: string): void {
    const normalized = slug.trim().toLowerCase();
    const current = this.selectedSlugs();
    if (!normalized || current.includes(normalized) || current.length >= this.maxGpus) {
      return;
    }
    const next = [...current, normalized];
    this.selectedSlugs.set(next);
    this.syncUrl(next, this.activeTab(), this.filters(), false);
    this.requestCompare(next, this.filters());
  }

  protected removeGpu(slug: string): void {
    const next = this.selectedSlugs().filter((item) => item !== slug);
    this.selectedSlugs.set(next);
    this.syncUrl(next, this.activeTab(), this.filters(), false);
    this.requestCompare(next, this.filters());
  }

  protected clearAll(): void {
    const empty: CompareFilters = { ...EMPTY_FILTERS };
    this.selectedSlugs.set([]);
    this.filters.set(empty);
    this.compareData.set(null);
    this.compareError.set(null);
    this.lastCompareKey = '';
    this.syncUrl([], this.activeTab(), empty, false);
  }

  protected restoreDefaults(): void {
    const defaults = pickDefaultGpuSlugs(this.allGpus());
    this.selectedSlugs.set(defaults);
    this.syncUrl(defaults, this.activeTab(), this.filters(), false);
    this.requestCompare(defaults, this.filters(), true);
  }

  protected onFiltersChange(patch: Partial<CompareFilters>): void {
    const next: CompareFilters = {
      ...this.filters(),
      ...patch,
    };
    if (filtersEqual(next, this.filters())) {
      return;
    }
    this.filters.set(next);
    this.syncUrl(this.selectedSlugs(), this.activeTab(), next, false);
    this.requestCompare(this.selectedSlugs(), next);
  }

  protected resetFilters(): void {
    const empty: CompareFilters = { ...EMPTY_FILTERS };
    if (filtersEqual(empty, this.filters())) {
      return;
    }
    this.filters.set(empty);
    this.syncUrl(this.selectedSlugs(), this.activeTab(), empty, false);
    this.requestCompare(this.selectedSlugs(), empty);
  }

  private applyQueryParams(
    gpusParam: string | null,
    tabParam: string | null,
    parsedFilters: CompareFilters,
    forceFetch: boolean,
  ): void {
    const parsedSlugs = parseGpuSlugsParam(gpusParam);
    const known = new Set(this.allGpus().map((gpu) => gpu.slug));
    const resolvedSlugs =
      known.size > 0 ? parsedSlugs.filter((slug) => known.has(slug)) : parsedSlugs;
    const nextTab = parseTabParam(tabParam);

    this.activeTab.set(nextTab);
    this.filters.set(parsedFilters);
    this.selectedSlugs.set(resolvedSlugs);
    this.requestCompare(resolvedSlugs, parsedFilters, forceFetch);
  }

  private requestCompare(
    slugs: string[],
    filters: CompareFilters,
    force = false,
  ): void {
    const key = JSON.stringify({
      slugs,
      res: filters.res,
      preset: filters.preset,
      upscalerMode: filters.upscalerMode,
      game: filters.game,
    });
    if (!force && key === this.lastCompareKey) {
      return;
    }
    this.lastCompareKey = key;
    this.compareTrigger$.next({ slugs, filters });
  }

  private syncUrl(
    slugs: string[],
    tab: CompareTab,
    filters: CompareFilters,
    replaceUrl: boolean,
  ): void {
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: {
        gpus: slugs.length > 0 ? slugs.join(',') : null,
        tab,
        res: filters.res,
        preset: filters.preset,
        upscalerMode: filters.upscalerMode,
        rt: filters.rt ? null : 'off',
        fg: filters.fg ? 'on' : null,
        complete: filters.completeOnly ? 'on' : null,
        game: filters.game,
      },
      replaceUrl,
    });
  }

  private readFiltersFromQueryMap(q: ParamMap): CompareFilters {
    const rtParam = q.get('rt')?.trim().toLowerCase();
    const fgParam = q.get('fg')?.trim().toLowerCase();
    const completeParam = q.get('complete')?.trim().toLowerCase();

    return {
      res: this.cleanParam(q.get('res')),
      preset: this.cleanParam(q.get('preset')),
      upscalerMode: this.cleanParam(q.get('upscalerMode')),
      rt: rtParam !== 'off' && rtParam !== 'false',
      fg: fgParam === 'on' || fgParam === 'true',
      completeOnly: completeParam === 'on' || completeParam === 'true',
      game: this.cleanParam(q.get('game')),
    };
  }

  private cleanParam(value: string | null): string | null {
    const trimmed = value?.trim();
    return trimmed ? trimmed : null;
  }
}

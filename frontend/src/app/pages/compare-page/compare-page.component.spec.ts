import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { CompareResponseDto, GameDto, GpuDto } from '../../models/benchmark.models';
import { ComparePageComponent } from './compare-page.component';

const MOCK_GPUS: GpuDto[] = [
  {
    slug: 'arc-b580-12gb',
    name: 'Intel Arc B580',
    vendor: 'Intel',
    vramGb: 12,
    memoryType: 'GDDR6',
    busWidthBit: 192,
    boostClockMhz: null,
    tdpW: 190,
  },
  {
    slug: 'rtx-5060-8gb',
    name: 'NVIDIA RTX 5060',
    vendor: 'NVIDIA',
    vramGb: 8,
    memoryType: 'GDDR7',
    busWidthBit: 128,
    boostClockMhz: 2497,
    tdpW: 145,
  },
  {
    slug: 'rtx-4070-12gb',
    name: 'NVIDIA RTX 4070',
    vendor: 'NVIDIA',
    vramGb: 12,
    memoryType: 'GDDR6X',
    busWidthBit: 192,
    boostClockMhz: 2475,
    tdpW: 200,
  },
  {
    slug: 'rx-7800-xt-16gb',
    name: 'AMD Radeon RX 7800 XT',
    vendor: 'AMD',
    vramGb: 16,
    memoryType: 'GDDR6',
    busWidthBit: 256,
    boostClockMhz: 2430,
    tdpW: 263,
  },
];

const MOCK_GAMES: GameDto[] = [
  { slug: 'cyberpunk-2077', title: 'Cyberpunk 2077', releaseYear: 2020 },
];

const MOCK_COMPARE: CompareResponseDto = {
  gpus: [MOCK_GPUS[1], MOCK_GPUS[2], MOCK_GPUS[3]],
  availableFilters: {
    resolutions: ['1080p', '1440p'],
    presets: ['ultra'],
    upscalerModes: ['native', 'quality'],
    rtLevels: ['off', 'path_tracing'],
    frameGenModes: ['off', '2x'],
  },
  rows: [
    {
      gameSlug: 'cyberpunk-2077',
      gameTitle: 'Cyberpunk 2077',
      resolution: '1440p',
      preset: 'ultra',
      upscalerMode: 'quality',
      rtLevel: 'path_tracing',
      frameGenMode: '2x',
      bestAvgFps: 94,
      resultsByGpu: {
        'rtx-5060-8gb': null,
        'rtx-4070-12gb': {
          avgFps: 81,
          low1Pct: 62,
          upscalerTech: 'dlss',
          youtubeUrl: 'https://www.youtube.com/watch?v=vid1&t=45s',
          timestampSec: 45,
          channelName: 'Hardware Unboxed',
          publishedAt: '2026-02-01',
          sourceType: 'chart',
          testCpu: 'Ryzen 7 9800X3D',
          warningFlag: 'cpu_bottleneck',
        },
        'rx-7800-xt-16gb': {
          avgFps: 94,
          low1Pct: null,
          upscalerTech: 'fsr',
          youtubeUrl: 'https://www.youtube.com/watch?v=vid2&t=90s',
          timestampSec: 90,
          channelName: 'zWORMz Gaming',
          publishedAt: '2026-02-05',
          sourceType: 'overlay',
          testCpu: null,
          warningFlag: null,
        },
      },
    },
  ],
};

describe('ComparePageComponent', () => {
  let httpMock: HttpTestingController;
  let router: Router;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [ComparePageComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([{ path: '', component: ComparePageComponent }]),
      ],
    }).compileComponents();

    httpMock = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('auto-selects 3 preferred GPUs, highlights leader, renders badges and missing state', async () => {
    await router.navigateByUrl('/?fg=on');
    const fixture = TestBed.createComponent(ComparePageComponent);
    fixture.detectChanges();

    httpMock.expectOne('/api/gpus').flush(MOCK_GPUS);
    httpMock.expectOne('/api/games').flush(MOCK_GAMES);

    const compareReq = httpMock.expectOne(
      (r) =>
        r.url === '/api/compare' &&
        r.params.get('gpus') === 'rtx-5060-8gb,rtx-4070-12gb,rx-7800-xt-16gb',
    );
    compareReq.flush(MOCK_COMPARE);

    await fixture.whenStable();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    const headers = [...el.querySelectorAll('.gpu-name')].map((n) => n.textContent?.trim());
    expect(headers).toEqual(['NVIDIA RTX 5060', 'NVIDIA RTX 4070', 'AMD Radeon RX 7800 XT']);

    const logos = [...el.querySelectorAll<HTMLImageElement>('.gpu-card-top .vendor-logo')];
    expect(logos).toHaveLength(3);
    expect(logos.map((img) => img.getAttribute('alt'))).toEqual(['NVIDIA', 'NVIDIA', 'AMD']);
    expect(logos[0].getAttribute('src')).toBe('/logos/nvidia-logo.png');
    expect(logos[0].getAttribute('srcset')).toBe(
      '/logos/nvidia-logo.png 1x, /logos/nvidia-logo-2x.png 2x',
    );
    expect(logos[0].getAttribute('width')).toBe('38');
    expect(logos[0].getAttribute('height')).toBe('28');
    expect(logos[2].getAttribute('src')).toBe('/logos/amd-logo.png');

    expect(el.querySelector('.selected-count')?.textContent?.trim()).toBe('3 / 6 GPUs');
    expect(el.querySelector('.missing-text')?.textContent?.trim()).toBe('no data (yet)');
    expect(el.querySelectorAll('.bench-cell.leader')).toHaveLength(1);
    expect(el.querySelector('.bench-cell.leader .fps-avg')?.textContent?.trim()).toContain('94');

    const techBadges = [...el.querySelectorAll('.tech-badge')].map((n) => n.textContent?.trim());
    expect(techBadges).toEqual(['DLSS', 'FSR']);

    expect(el.querySelector('.warn-badge')).toBeTruthy();
    expect(el.querySelector('.upscale-pill')?.textContent?.trim()).toBe('Upscale: Quality');
    expect(el.querySelector('.pt-pill')?.textContent?.trim()).toBe('Path Tracing');
    expect(el.querySelector('.fg-pill')?.textContent?.trim()).toBe('FG 2x');

    const proofLink = el.querySelector('.proof-link') as HTMLAnchorElement;
    expect(proofLink.getAttribute('target')).toBe('_blank');
    expect(proofLink.getAttribute('rel')).toBe('noopener noreferrer');
    expect(proofLink.getAttribute('aria-label')).toContain('45 seconds');
    expect(proofLink.title).toContain('Hardware Unboxed');
    expect(proofLink.title).toContain('Ryzen 7 9800X3D');
    expect(proofLink.title).toContain('YouTube ?t=45s');
  });

  it('switches to specs tab, highlights best values, and renders em-dash for null specs', async () => {
    await router.navigateByUrl('/?gpus=rtx-5060-8gb,arc-b580-12gb&tab=benchmarks');

    const fixture = TestBed.createComponent(ComparePageComponent);
    fixture.detectChanges();

    httpMock.expectOne('/api/gpus').flush(MOCK_GPUS);
    httpMock.expectOne('/api/games').flush(MOCK_GAMES);
    httpMock
      .expectOne(
        (r) =>
          r.url === '/api/compare' && r.params.get('gpus') === 'rtx-5060-8gb,arc-b580-12gb',
      )
      .flush({ ...MOCK_COMPARE, gpus: [MOCK_GPUS[1], MOCK_GPUS[0]], rows: [] });

    await fixture.whenStable();
    fixture.detectChanges();

    const specsTab = fixture.nativeElement.querySelector('#tab-specs') as HTMLButtonElement;
    specsTab.click();
    await fixture.whenStable();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.hero-title')?.textContent?.trim()).toBe('GPU Comparison');
    expect(el.querySelector('.rows-badge')).toBeNull();
    expect(el.querySelector('.hero-subtitle')?.textContent?.trim()).toBe(
      'Side-by-side hardware specifications: memory, bus, clocks, and power',
    );
    const cardSubs = [...el.querySelectorAll('.gpu-sub')].map((n) => n.textContent?.trim());
    expect(cardSubs).toEqual(['8 GB GDDR7 · 145 W', '12 GB GDDR6 · 190 W']);

    const specValues = [...el.querySelectorAll('.spec-cell')].map((n) => n.textContent?.trim());
    expect(specValues).toEqual([
      'NVIDIA',
      'Intel',
      '8 GB GDDR7',
      '12 GB GDDR6',
      '128 bit',
      '192 bit',
      '2497 MHz',
      '—',
      '145 W',
      '190 W',
    ]);

    const bestValues = [...el.querySelectorAll('.spec-cell.best')].map((n) =>
      n.textContent?.trim(),
    );
    expect(bestValues).toEqual(['12 GB GDDR6', '192 bit', '145 W']);
  });

  it('renders error state and retries loading catalog when backend is unreachable', async () => {
    const fixture = TestBed.createComponent(ComparePageComponent);
    fixture.detectChanges();

    httpMock.expectOne('/api/gpus').error(new ProgressEvent('error'));
    const gamesReq = httpMock.expectOne('/api/games');
    expect(gamesReq.cancelled).toBe(true);

    await fixture.whenStable();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.error-card')).toBeTruthy();

    const retryBtn = el.querySelector('.error-card button') as HTMLButtonElement;
    retryBtn.click();

    httpMock.expectOne('/api/gpus').flush(MOCK_GPUS);
    httpMock.expectOne('/api/games').flush(MOCK_GAMES);
    httpMock.expectOne((r) => r.url === '/api/compare').flush(MOCK_COMPARE);

    await fixture.whenStable();
    fixture.detectChanges();

    expect(el.querySelector('.error-card')).toBeNull();
    expect(el.querySelectorAll('.gpu-name')).toHaveLength(3);
  });

  it('clears selected GPUs and filters via corner button', async () => {
    const fixture = TestBed.createComponent(ComparePageComponent);
    fixture.detectChanges();

    httpMock.expectOne('/api/gpus').flush(MOCK_GPUS);
    httpMock.expectOne('/api/games').flush(MOCK_GAMES);
    httpMock.expectOne((r) => r.url === '/api/compare').flush(MOCK_COMPARE);

    await fixture.whenStable();
    fixture.detectChanges();

    const clearBtn = fixture.nativeElement.querySelector('.clear-btn') as HTMLButtonElement;
    clearBtn.click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelectorAll('.gpu-name')).toHaveLength(0);
    expect(fixture.nativeElement.querySelector('.empty-box')).toBeTruthy();
  });

  it('adds a GPU from picker and refetches compare results', async () => {
    await router.navigateByUrl('/?gpus=rtx-5060-8gb,rtx-4070-12gb&tab=benchmarks');

    const fixture = TestBed.createComponent(ComparePageComponent);
    fixture.detectChanges();

    httpMock.expectOne('/api/gpus').flush(MOCK_GPUS);
    httpMock.expectOne('/api/games').flush(MOCK_GAMES);
    httpMock
      .expectOne(
        (r) =>
          r.url === '/api/compare' && r.params.get('gpus') === 'rtx-5060-8gb,rtx-4070-12gb',
      )
      .flush(MOCK_COMPARE);

    await fixture.whenStable();
    fixture.detectChanges();

    const addBtn = fixture.nativeElement.querySelector('.add-gpu-slot-btn') as HTMLButtonElement;
    addBtn.click();
    fixture.detectChanges();

    const search = fixture.nativeElement.querySelector('.search-input') as HTMLInputElement;
    search.value = 'B580';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    const option = fixture.nativeElement.querySelector('.gpu-option') as HTMLButtonElement;
    expect(option.textContent).toContain('Intel Arc B580');
    option.click();

    const req = httpMock.expectOne(
      (r) =>
        r.url === '/api/compare' &&
        r.params.get('gpus') === 'rtx-5060-8gb,rtx-4070-12gb,arc-b580-12gb',
    );
    req.flush(MOCK_COMPARE);

    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelectorAll('.gpu-name')).toHaveLength(3);
  });

  it('applies resolution filter and triggers updated compare request', async () => {
    const fixture = TestBed.createComponent(ComparePageComponent);
    fixture.detectChanges();

    httpMock.expectOne('/api/gpus').flush(MOCK_GPUS);
    httpMock.expectOne('/api/games').flush(MOCK_GAMES);
    httpMock.expectOne((r) => r.url === '/api/compare').flush(MOCK_COMPARE);

    await fixture.whenStable();
    fixture.detectChanges();

    const resSelect = fixture.nativeElement.querySelector(
      '#filter-res',
    ) as HTMLSelectElement;
    resSelect.value = '1440p';
    resSelect.dispatchEvent(new Event('change'));

    const req = httpMock.expectOne(
      (r) => r.url === '/api/compare' && r.params.get('res') === '1440p',
    );
    req.flush(MOCK_COMPARE);

    await fixture.whenStable();
    expect(router.url).toContain('res=1440p');
  });

  it('hides Frame Gen rows by default and toggles RT/PT and FG rows client-side', async () => {
    const fixture = TestBed.createComponent(ComparePageComponent);
    fixture.detectChanges();

    httpMock.expectOne('/api/gpus').flush(MOCK_GPUS);
    httpMock.expectOne('/api/games').flush(MOCK_GAMES);
    httpMock.expectOne((r) => r.url === '/api/compare').flush({
      ...MOCK_COMPARE,
      rows: [
        { ...MOCK_COMPARE.rows[0], rtLevel: 'off', frameGenMode: 'off' },
        { ...MOCK_COMPARE.rows[0], rtLevel: 'rt', frameGenMode: 'off' },
        { ...MOCK_COMPARE.rows[0], rtLevel: 'path_tracing', frameGenMode: 'off' },
        { ...MOCK_COMPARE.rows[0], rtLevel: 'off', frameGenMode: '2x' },
        { ...MOCK_COMPARE.rows[0], rtLevel: 'off', frameGenMode: '4x' },
        { ...MOCK_COMPARE.rows[0], rtLevel: 'off', frameGenMode: '6x' },
      ],
    });

    await fixture.whenStable();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    const rtSwitch = el.querySelector<HTMLInputElement>('#filter-rt')!;
    const fgSwitch = el.querySelector<HTMLInputElement>('#filter-fg')!;

    // Default: RT ON, FG OFF -> 3 rows (off, rt, path_tracing)
    expect(rtSwitch.checked).toBe(true);
    expect(fgSwitch.checked).toBe(false);
    expect(el.querySelectorAll('.data-row')).toHaveLength(3);
    expect(el.querySelectorAll('.fg-pill')).toHaveLength(0);

    // Enable FG -> shows 2x, 4x, 6x rows (6 total), no extra HTTP request
    fgSwitch.click();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelectorAll('.data-row')).toHaveLength(6);
    expect(el.querySelectorAll('.fg-pill')).toHaveLength(3);
    expect(router.url).toContain('fg=on');

    // Disable RT -> hides rt and path_tracing rows (4 remaining)
    rtSwitch.click();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelectorAll('.data-row')).toHaveLength(4);
    expect(el.querySelectorAll('.rt-pill')).toHaveLength(0);
    expect(el.querySelectorAll('.pt-pill')).toHaveLength(0);
    expect(router.url).toContain('rt=off');
  });

  it('filters to presets where all selected GPUs have data client-side', async () => {
    const fixture = TestBed.createComponent(ComparePageComponent);
    fixture.detectChanges();

    const fullResults = {
      'rtx-5060-8gb': MOCK_COMPARE.rows[0].resultsByGpu['rtx-4070-12gb']!,
      'rtx-4070-12gb': MOCK_COMPARE.rows[0].resultsByGpu['rtx-4070-12gb']!,
      'rx-7800-xt-16gb': MOCK_COMPARE.rows[0].resultsByGpu['rx-7800-xt-16gb']!,
    };

    httpMock.expectOne('/api/gpus').flush(MOCK_GPUS);
    httpMock.expectOne('/api/games').flush(MOCK_GAMES);
    httpMock.expectOne((r) => r.url === '/api/compare').flush({
      ...MOCK_COMPARE,
      rows: [
        { ...MOCK_COMPARE.rows[0], preset: 'ultra', rtLevel: 'off', frameGenMode: 'off' },
        {
          ...MOCK_COMPARE.rows[0],
          preset: 'high',
          rtLevel: 'off',
          frameGenMode: 'off',
          resultsByGpu: fullResults,
        },
      ],
    });

    await fixture.whenStable();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    const completeSwitch = el.querySelector<HTMLInputElement>('#filter-complete')!;
    expect(completeSwitch.checked).toBe(false);
    expect(el.querySelectorAll('.data-row')).toHaveLength(2);

    completeSwitch.click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(el.querySelectorAll('.data-row')).toHaveLength(1);
    expect(el.querySelector('.settings-line')?.textContent?.trim()).toBe('1440p High');
    expect(router.url).toContain('complete=on');
  });

  it('moves keyboard focus between tabs on ArrowRight/ArrowLeft/Home/End', async () => {
    const fixture = TestBed.createComponent(ComparePageComponent);
    fixture.detectChanges();

    httpMock.expectOne('/api/gpus').flush(MOCK_GPUS);
    httpMock.expectOne('/api/games').flush(MOCK_GAMES);
    httpMock.expectOne((r) => r.url === '/api/compare').flush(MOCK_COMPARE);

    await fixture.whenStable();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    const tablist = el.querySelector('.tablist') as HTMLElement;
    const benchTab = el.querySelector('#tab-benchmarks') as HTMLButtonElement;
    const specsTab = el.querySelector('#tab-specs') as HTMLButtonElement;

    benchTab.focus();
    tablist.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true }));
    await Promise.resolve();
    fixture.detectChanges();
    expect(document.activeElement).toBe(specsTab);
    expect(specsTab.getAttribute('aria-selected')).toBe('true');

    tablist.dispatchEvent(new KeyboardEvent('keydown', { key: 'Home', bubbles: true }));
    await Promise.resolve();
    fixture.detectChanges();
    expect(document.activeElement).toBe(benchTab);
    expect(benchTab.getAttribute('aria-selected')).toBe('true');
  });
});

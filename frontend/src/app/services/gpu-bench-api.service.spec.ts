import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { EMPTY_FILTERS } from '../models/benchmark.models';
import { GpuBenchApiService, buildCompareHttpParams } from './gpu-bench-api.service';

describe('GpuBenchApiService', () => {
  let service: GpuBenchApiService;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(GpuBenchApiService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('builds compare HttpParams omitting empty and client-side toggle filters', () => {
    const params = buildCompareHttpParams(['rtx-5060-8gb', 'rx-7800-xt-16gb'], {
      ...EMPTY_FILTERS,
      res: '1440p',
      upscalerMode: 'quality',
      rt: false,
      fg: true,
      game: 'cyberpunk-2077',
    });

    expect(params.get('gpus')).toBe('rtx-5060-8gb,rx-7800-xt-16gb');
    expect(params.get('res')).toBe('1440p');
    expect(params.get('upscalerMode')).toBe('quality');
    expect(params.get('game')).toBe('cyberpunk-2077');
    expect(params.has('preset')).toBe(false);
    expect(params.has('rt')).toBe(false);
    expect(params.has('fg')).toBe(false);
  });

  it('fetches GPUs from /api/gpus', () => {
    let resultCount = 0;
    service.getGpus().subscribe((gpus) => {
      resultCount = gpus.length;
    });

    const req = httpMock.expectOne('/api/gpus');
    expect(req.request.method).toBe('GET');
    req.flush([
      {
        slug: 'rtx-4070-12gb',
        name: 'RTX 4070',
        vendor: 'NVIDIA',
        vramGb: 12,
        memoryType: 'GDDR6X',
        busWidthBit: 192,
        boostClockMhz: 2475,
        tdpW: 200,
      },
    ]);
    expect(resultCount).toBe(1);
  });

  it('fetches games from /api/games', () => {
    let titles: string[] = [];
    service.getGames().subscribe((games) => {
      titles = games.map((g) => g.title);
    });

    const req = httpMock.expectOne('/api/games');
    expect(req.request.method).toBe('GET');
    req.flush([{ slug: 'cyberpunk-2077', title: 'Cyberpunk 2077', releaseYear: 2020 }]);
    expect(titles).toEqual(['Cyberpunk 2077']);
  });

  it('fetches compare response with query parameters', () => {
    let rowCount = 0;
    service
      .compare(['rtx-5060-8gb', 'rtx-4070-12gb'], {
        ...EMPTY_FILTERS,
        res: '1080p',
        rt: true,
        fg: true,
      })
      .subscribe((res) => {
        rowCount = res.rows.length;
      });

    const req = httpMock.expectOne(
      (r) =>
        r.url === '/api/compare' &&
        r.params.get('gpus') === 'rtx-5060-8gb,rtx-4070-12gb' &&
        r.params.get('res') === '1080p' &&
        !r.params.has('rt') &&
        !r.params.has('fg'),
    );
    expect(req.request.method).toBe('GET');
    req.flush({
      gpus: [],
      availableFilters: {
        resolutions: ['1080p'],
        presets: ['ultra'],
        upscalerModes: ['native'],
        rtLevels: ['rt'],
        frameGenModes: ['off'],
      },
      rows: [],
    });
    expect(rowCount).toBe(0);
  });
});

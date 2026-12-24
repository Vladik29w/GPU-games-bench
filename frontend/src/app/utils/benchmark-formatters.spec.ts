import { BenchmarkCellDto, CompareRowDto, GpuDto } from '../models/benchmark.models';
import {
  buildProofTooltip,
  filterAvailableGpus,
  filterCompareRows,
  formatGpuHeaderSubtitle,
  formatRowCount,
  formatSelectedCount,
  formatSettingsSubtitle,
  formatSpecValue,
  formatUpscalePill,
  formatVramSpec,
  formatWarningShortLabel,
  getSafeProofUrl,
  hasActiveFilters,
  hasGroupedUltraQualityCell,
  isBestSpecValue,
  isLeaderCell,
  isUltraQualityGroupedAsQuality,
  mergeFilterOptions,
  normalizeVendor,
  parseGpuSlugsParam,
  pickDefaultGpuSlugs,
  shouldShowTechBadge,
} from './benchmark-formatters';

function makeCell(overrides: Partial<BenchmarkCellDto> = {}): BenchmarkCellDto {
  return {
    avgFps: 80,
    low1Pct: 62,
    upscalerTech: 'native',
    youtubeUrl: 'https://www.youtube.com/watch?v=abc123&t=120s',
    timestampSec: 120,
    channelName: 'Hardware Unboxed',
    publishedAt: '2026-01-15',
    sourceType: 'chart',
    testCpu: 'Ryzen 7 9800X3D',
    warningFlag: null,
    ...overrides,
  };
}

function makeGpu(
  slug: string,
  name: string,
  vendor: string,
  vramGb: number,
  memoryType: string | null = 'GDDR6',
  overrides: Partial<GpuDto> = {},
): GpuDto {
  return {
    slug,
    name,
    vendor,
    vramGb,
    memoryType,
    busWidthBit: 192,
    boostClockMhz: 2475,
    tdpW: 200,
    ...overrides,
  };
}

describe('benchmark-formatters', () => {
  it('normalizes vendor keys', () => {
    expect(normalizeVendor('NVIDIA')).toBe('nvidia');
    expect(normalizeVendor('amd')).toBe('amd');
    expect(normalizeVendor('Intel')).toBe('intel');
    expect(normalizeVendor('Other')).toBe('other');
  });

  it('picks preferred default GPUs first and fills up to 3', () => {
    const gpus: GpuDto[] = [
      makeGpu('arc-b580-12gb', 'Intel Arc B580', 'Intel', 12),
      makeGpu('rx-7800-xt-16gb', 'AMD Radeon RX 7800 XT', 'AMD', 16),
      makeGpu('rtx-5060-8gb', 'NVIDIA RTX 5060', 'NVIDIA', 8, 'GDDR7'),
      makeGpu('rtx-4090-24gb', 'NVIDIA RTX 4090', 'NVIDIA', 24, 'GDDR6X'),
    ];

    expect(pickDefaultGpuSlugs(gpus)).toEqual([
      'rtx-5060-8gb',
      'rx-7800-xt-16gb',
      'arc-b580-12gb',
    ]);
  });

  it('falls back to first 3 GPUs when none of the preferred exist', () => {
    const gpus: GpuDto[] = [
      makeGpu('g1', 'GPU 1', 'AMD', 8),
      makeGpu('g2', 'GPU 2', 'Intel', 12),
      makeGpu('g3', 'GPU 3', 'NVIDIA', 16),
      makeGpu('g4', 'GPU 4', 'NVIDIA', 24),
    ];

    expect(pickDefaultGpuSlugs(gpus)).toEqual(['g1', 'g2', 'g3']);
  });

  it('parses and deduplicates gpu slugs query param', () => {
    expect(parseGpuSlugsParam(' rtx-5060-8gb, RTX-4070-12GB , rtx-5060-8gb, , ')).toEqual([
      'rtx-5060-8gb',
      'rtx-4070-12gb',
    ]);
    expect(parseGpuSlugsParam(null)).toEqual([]);
  });

  it('highlights leader only when >= 2 GPUs have results in row', () => {
    const singleRow: CompareRowDto = {
      gameSlug: 'cyberpunk-2077',
      gameTitle: 'Cyberpunk 2077',
      resolution: '1440p',
      preset: 'ultra',
      upscalerMode: 'native',
      rtLevel: 'off',
      frameGenMode: 'off',
      bestAvgFps: 90,
      resultsByGpu: {
        'rtx-4070-12gb': makeCell({ avgFps: 90 }),
        'rtx-5060-8gb': null,
      },
    };
    expect(isLeaderCell(singleRow, singleRow.resultsByGpu['rtx-4070-12gb'])).toBe(false);

    const compareRow: CompareRowDto = {
      ...singleRow,
      bestAvgFps: 95,
      resultsByGpu: {
        'rtx-4070-12gb': makeCell({ avgFps: 90 }),
        'rx-7800-xt-16gb': makeCell({ avgFps: 95 }),
        'rtx-5060-8gb': null,
      },
    };
    expect(isLeaderCell(compareRow, compareRow.resultsByGpu['rx-7800-xt-16gb'])).toBe(true);
    expect(isLeaderCell(compareRow, compareRow.resultsByGpu['rtx-4070-12gb'])).toBe(false);
    expect(isLeaderCell(compareRow, null)).toBe(false);
  });

  it('highlights best spec value (highest for VRAM/bus/boost, lowest for TDP)', () => {
    const g1 = makeGpu('g1', 'RTX 5060', 'NVIDIA', 8, 'GDDR7', {
      busWidthBit: 128,
      boostClockMhz: 2497,
      tdpW: 145,
    });
    const g2 = makeGpu('g2', 'RX 7800 XT', 'AMD', 16, 'GDDR6', {
      busWidthBit: 256,
      boostClockMhz: 2430,
      tdpW: 263,
    });
    expect(isBestSpecValue('vram', g2, [g1, g2])).toBe(true);
    expect(isBestSpecValue('vram', g1, [g1, g2])).toBe(false);
    expect(isBestSpecValue('bus', g2, [g1, g2])).toBe(true);
    expect(isBestSpecValue('boost', g1, [g1, g2])).toBe(true);
    expect(isBestSpecValue('tdp', g1, [g1, g2])).toBe(true);
    expect(isBestSpecValue('tdp', g2, [g1, g2])).toBe(false);
    expect(isBestSpecValue('vram', g1, [g1])).toBe(false);
  });

  it('merges dynamic filter options while preserving active value and canonical order', () => {
    expect(mergeFilterOptions(['4k', '1080p'], '1440p', ['1080p', '1440p', '4k'])).toEqual([
      '1080p',
      '1440p',
      '4k',
    ]);
  });

  it('filters available GPUs by search text, vendor, and VRAM while excluding selected', () => {
    const gpus: GpuDto[] = [
      makeGpu('rtx-4070-12gb', 'RTX 4070', 'NVIDIA', 12, 'GDDR6X'),
      makeGpu('rx-7800-xt-16gb', 'RX 7800 XT', 'AMD', 16, 'GDDR6'),
      makeGpu('arc-b580-12gb', 'Arc B580', 'Intel', 12, 'GDDR6'),
    ];

    expect(filterAvailableGpus(gpus, ['rtx-4070-12gb'], '12gb').map((g) => g.slug)).toEqual([
      'arc-b580-12gb',
    ]);
    expect(filterAvailableGpus(gpus, [], '', 'amd').map((g) => g.slug)).toEqual([
      'rx-7800-xt-16gb',
    ]);
  });

  it('formats settings subtitle, tooltips, tech badge, safe urls, and English specs', () => {
    const ptRow: CompareRowDto = {
      gameSlug: 'alan-wake-2',
      gameTitle: 'Alan Wake 2',
      resolution: '4k',
      preset: 'ultra',
      upscalerMode: 'quality',
      rtLevel: 'path_tracing',
      frameGenMode: '2x',
      bestAvgFps: 72,
      resultsByGpu: {},
    };
    const nativeRow: CompareRowDto = { ...ptRow, rtLevel: 'off', upscalerMode: 'native' };

    expect(formatSettingsSubtitle(ptRow)).toBe('4K Ultra');
    expect(formatSettingsSubtitle(nativeRow)).toBe('4K Ultra');
    expect(shouldShowTechBadge(makeCell({ upscalerTech: 'native' }))).toBe(false);
    expect(shouldShowTechBadge(makeCell({ upscalerTech: 'dlss' }))).toBe(true);
    expect(buildProofTooltip(makeCell({ warningFlag: 'cpu_bottleneck' }))).toBe(
      'Hardware Unboxed • 2026-01-15 • CPU: Ryzen 7 9800X3D • ⚠ Possible CPU bottleneck • YouTube ?t=120s',
    );
    expect(buildProofTooltip(makeCell({ warningFlag: 'vram_limit', testCpu: null }))).toBe(
      'Hardware Unboxed • 2026-01-15 • ⚠ VRAM capacity limit • YouTube ?t=120s',
    );
    expect(formatWarningShortLabel('vram_limit')).toBe('VRAM');
    expect(formatWarningShortLabel('cpu_bottleneck')).toBe('CPU');
    expect(getSafeProofUrl('javascript:alert(1)')).toBeNull();
    expect(getSafeProofUrl('https://www.youtube.com/watch?v=abc&t=12s')).toBe(
      'https://www.youtube.com/watch?v=abc&t=12s',
    );
    expect(formatSpecValue(null, 'W')).toBe('—');
    expect(formatSpecValue(200, 'W')).toBe('200 W');
    expect(formatVramSpec(makeGpu('g', 'G', 'NVIDIA', 12, null))).toBe('12 GB');
    expect(formatGpuHeaderSubtitle(makeGpu('g', 'G', 'NVIDIA', 12, 'GDDR6X', { tdpW: 200 }))).toBe(
      '12 GB GDDR6X · 200 W',
    );
    expect(formatGpuHeaderSubtitle(makeGpu('g', 'G', 'NVIDIA', 12, 'GDDR6X', { tdpW: null }))).toBe(
      '12 GB GDDR6X',
    );
    expect(formatSelectedCount(3)).toBe('3 / 6 GPUs');
    expect(formatRowCount(1)).toBe('1 row');
    expect(formatRowCount(7)).toBe('7 rows');
  });

  it('formats upscale pill label for non-native rows only', () => {
    const baseRow: CompareRowDto = {
      gameSlug: 'alan-wake-2',
      gameTitle: 'Alan Wake 2',
      resolution: '1440p',
      preset: 'high',
      upscalerMode: 'quality',
      rtLevel: 'off',
      frameGenMode: 'off',
      bestAvgFps: 80,
      resultsByGpu: {},
    };

    expect(formatUpscalePill({ ...baseRow, upscalerMode: 'native' })).toBeNull();
    expect(formatUpscalePill({ ...baseRow, upscalerMode: 'ultra_quality' })).toBe(
      'Upscale: Ultra Quality',
    );
    expect(formatUpscalePill(baseRow)).toBe('Upscale: Quality');
    expect(formatUpscalePill({ ...baseRow, upscalerMode: 'balanced' })).toBe(
      'Upscale: Balanced',
    );
  });

  it('filters RT/Path Tracing and Frame Gen rows according to toggle switches', () => {
    const base: CompareRowDto = {
      gameSlug: 'cyberpunk-2077',
      gameTitle: 'Cyberpunk 2077',
      resolution: '1440p',
      preset: 'ultra',
      upscalerMode: 'quality',
      rtLevel: 'off',
      frameGenMode: 'off',
      bestAvgFps: 80,
      resultsByGpu: {},
    };

    const rows: CompareRowDto[] = [
      { ...base, rtLevel: 'off', frameGenMode: 'off' },
      { ...base, rtLevel: 'rt', frameGenMode: 'off' },
      { ...base, rtLevel: 'path_tracing', frameGenMode: 'off' },
      { ...base, rtLevel: 'off', frameGenMode: '2x' },
      { ...base, rtLevel: 'rt', frameGenMode: '4x' },
      { ...base, rtLevel: 'path_tracing', frameGenMode: '6x' },
    ];

    // Default: RT ON, FG OFF -> hides 2x/4x/6x, shows off + rt + path_tracing
    const defaultFiltered = filterCompareRows(rows, { rt: true, fg: false, completeOnly: false });
    expect(defaultFiltered.map((r) => `${r.rtLevel}:${r.frameGenMode}`)).toEqual([
      'off:off',
      'rt:off',
      'path_tracing:off',
    ]);

    // Both ON -> shows everything
    expect(filterCompareRows(rows, { rt: true, fg: true, completeOnly: false })).toHaveLength(6);

    // RT OFF, FG OFF -> rasterized non-FG only
    expect(
      filterCompareRows(rows, { rt: false, fg: false, completeOnly: false }).map(
        (r) => `${r.rtLevel}:${r.frameGenMode}`,
      ),
    ).toEqual(['off:off']);

    // RT OFF, FG ON -> hides rt and path_tracing, keeps 2x
    expect(
      filterCompareRows(rows, { rt: false, fg: true, completeOnly: false }).map(
        (r) => `${r.rtLevel}:${r.frameGenMode}`,
      ),
    ).toEqual(['off:off', 'off:2x']);

    // completeOnly keeps only rows where all selected GPUs have results
    const coverageRows: CompareRowDto[] = [
      {
        ...base,
        resultsByGpu: {
          'rtx-4070-12gb': makeCell({ avgFps: 80 }),
          'rx-7800-xt-16gb': makeCell({ avgFps: 85 }),
        },
      },
      {
        ...base,
        preset: 'high',
        resultsByGpu: {
          'rtx-4070-12gb': makeCell({ avgFps: 95 }),
          'rx-7800-xt-16gb': null,
        },
      },
      {
        ...base,
        preset: 'medium',
        resultsByGpu: {
          'rtx-4070-12gb': makeCell({ avgFps: 110 }),
        },
      },
    ];
    expect(
      filterCompareRows(
        coverageRows,
        { rt: true, fg: true, completeOnly: true },
        ['rtx-4070-12gb', 'rx-7800-xt-16gb'],
      ).map((r) => r.preset),
    ).toEqual(['ultra']);

    expect(
      hasActiveFilters({
        res: null,
        preset: null,
        upscalerMode: null,
        rt: true,
        fg: false,
        completeOnly: false,
        game: null,
      }),
    ).toBe(false);
    expect(
      hasActiveFilters({
        res: null,
        preset: null,
        upscalerMode: null,
        rt: false,
        fg: false,
        completeOnly: false,
        game: null,
      }),
    ).toBe(true);
    expect(
      hasActiveFilters({
        res: null,
        preset: null,
        upscalerMode: null,
        rt: true,
        fg: true,
        completeOnly: false,
        game: null,
      }),
    ).toBe(true);
    expect(
      hasActiveFilters({
        res: null,
        preset: null,
        upscalerMode: null,
        rt: true,
        fg: false,
        completeOnly: true,
        game: null,
      }),
    ).toBe(true);
  });

  it('detects Ultra Quality cells grouped under Quality rows and includes preset in proof tooltip', () => {
    const dlssCell = makeCell({ upscalerTech: 'dlss', upscalerMode: 'quality' });
    const xessUqCell = makeCell({ upscalerTech: 'xess', upscalerMode: 'ultra_quality', testCpu: null });

    expect(isUltraQualityGroupedAsQuality('quality', dlssCell)).toBe(false);
    expect(isUltraQualityGroupedAsQuality('quality', xessUqCell)).toBe(true);
    expect(isUltraQualityGroupedAsQuality('ultra_quality', xessUqCell)).toBe(false);
    expect(isUltraQualityGroupedAsQuality('quality', makeCell({ upscalerTech: 'dlss' }))).toBe(false);

    const row: CompareRowDto = {
      gameSlug: 'cyberpunk-2077',
      gameTitle: 'Cyberpunk 2077',
      resolution: '1080p',
      preset: 'ultra',
      upscalerMode: 'quality',
      rtLevel: 'rt',
      frameGenMode: 'off',
      bestAvgFps: 73,
      resultsByGpu: {
        'rtx-4070-12gb': dlssCell,
        'arc-b580-12gb': xessUqCell,
      },
    };

    expect(hasGroupedUltraQualityCell([row], ['rtx-4070-12gb'])).toBe(false);
    expect(hasGroupedUltraQualityCell([row], ['rtx-4070-12gb', 'arc-b580-12gb'])).toBe(true);
    expect(buildProofTooltip(xessUqCell)).toBe(
      'Hardware Unboxed • 2026-01-15 • XeSS Ultra Quality • YouTube ?t=120s',
    );
  });
});

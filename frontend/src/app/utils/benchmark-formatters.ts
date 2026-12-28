import {
  BenchmarkCellDto,
  CompareFilters,
  CompareRowDto,
  CompareTab,
  DEFAULT_GPU_SLUGS,
  GpuDto,
  MAX_COMPARE_GPUS,
  VendorKey,
} from '../models/benchmark.models';

export type SpecKey = 'vendor' | 'vram' | 'bus' | 'boost' | 'tdp';

export function normalizeVendor(vendor: string | null | undefined): VendorKey {
  const normalized = vendor?.trim().toLowerCase() ?? '';
  if (normalized === 'nvidia') {
    return 'nvidia';
  }
  if (normalized === 'amd') {
    return 'amd';
  }
  if (normalized === 'intel') {
    return 'intel';
  }
  return 'other';
}

export function formatResolution(value: string): string {
  const normalized = value.trim().toLowerCase();
  return normalized === '4k' ? '4K' : normalized;
}

export function formatPreset(value: string): string {
  const labels: Record<string, string> = {
    low: 'Low',
    medium: 'Medium',
    high: 'High',
    ultra: 'Ultra',
    max: 'Max',
    custom: 'Custom',
  };
  const key = value.trim().toLowerCase();
  return labels[key] ?? value;
}

export function formatUpscalerMode(value: string): string {
  const labels: Record<string, string> = {
    native: 'Native',
    ultra_quality: 'Ultra Quality',
    quality: 'Quality',
    balanced: 'Balanced',
    performance: 'Performance',
    ultra_performance: 'Ultra Perf',
  };
  const key = value.trim().toLowerCase();
  return labels[key] ?? value;
}

export function formatUpscalerTech(value: string): string {
  const labels: Record<string, string> = {
    native: 'Native',
    dlss: 'DLSS',
    fsr: 'FSR',
    xess: 'XeSS',
    tsr: 'TSR',
  };
  const key = value.trim().toLowerCase();
  return labels[key] ?? value.toUpperCase();
}

export function formatRtLevel(value: string): string {
  const labels: Record<string, string> = {
    off: 'Off',
    rt: 'RT',
    path_tracing: 'Path Tracing',
  };
  const key = value.trim().toLowerCase();
  return labels[key] ?? value;
}

export function formatFrameGen(value: string): string {
  const key = value.trim().toLowerCase();
  return key === 'off' ? 'Off' : key;
}

export function formatWarningFlag(flag: string): string {
  const key = flag.trim().toLowerCase();
  const labels: Record<string, string> = {
    cpu_bottleneck: 'Possible CPU bottleneck',
    vram_limit: 'VRAM capacity limit',
    frame_gen_mixed: 'Frame Generation active',
    low_sample: 'Short test sample',
    non_standard_settings: 'Non-standard settings',
    driver_beta: 'Beta driver',
  };
  return labels[key] ?? flag.replaceAll('_', ' ');
}

export function formatWarningShortLabel(flag: string): string {
  const key = flag.trim().toLowerCase();
  if (key === 'vram_limit') {
    return 'VRAM';
  }
  if (key === 'cpu_bottleneck') {
    return 'CPU';
  }
  return '';
}

export function formatSettingsSubtitle(row: CompareRowDto): string {
  return `${formatResolution(row.resolution)} ${formatPreset(row.preset)}`;
}

export function formatUpscalePill(row: CompareRowDto): string | null {
  const modeKey = row.upscalerMode?.trim().toLowerCase() ?? '';
  if (!modeKey || modeKey === 'native') {
    return null;
  }

  return `Upscale: ${formatUpscalerMode(row.upscalerMode)}`;
}

export function shouldShowTechBadge(cell: BenchmarkCellDto): boolean {
  return cell.upscalerTech.trim().toLowerCase() !== 'native';
}

export function isUltraQualityGroupedAsQuality(
  rowUpscalerMode: string | null | undefined,
  cell: BenchmarkCellDto | null | undefined,
): boolean {
  if (!cell?.upscalerMode || !rowUpscalerMode) {
    return false;
  }
  return (
    rowUpscalerMode.trim().toLowerCase() === 'quality' &&
    cell.upscalerMode.trim().toLowerCase() === 'ultra_quality'
  );
}

export function hasGroupedUltraQualityCell(
  rows: readonly CompareRowDto[],
  visibleGpuSlugs?: readonly string[],
): boolean {
  for (const row of rows) {
    const keys = visibleGpuSlugs ?? Object.keys(row.resultsByGpu);
    for (const slug of keys) {
      if (isUltraQualityGroupedAsQuality(row.upscalerMode, row.resultsByGpu[slug])) {
        return true;
      }
    }
  }
  return false;
}

export function getSafeProofUrl(url: string | null | undefined): string | null {
  if (!url) {
    return null;
  }
  const trimmed = url.trim();
  if (trimmed.startsWith('https://') || trimmed.startsWith('http://')) {
    return trimmed;
  }
  return null;
}

export function buildProofTooltip(cell: BenchmarkCellDto): string {
  const parts = [`${cell.channelName} • ${cell.publishedAt}`];
  if (cell.upscalerMode?.trim().toLowerCase() === 'ultra_quality') {
    parts.push(`${formatUpscalerTech(cell.upscalerTech)} ${formatUpscalerMode(cell.upscalerMode)}`);
  }
  if (cell.testCpu?.trim()) {
    parts.push(`CPU: ${cell.testCpu.trim()}`);
  }
  if (cell.warningFlag?.trim()) {
    parts.push(`⚠ ${formatWarningFlag(cell.warningFlag)}`);
  }
  parts.push(`YouTube ?t=${cell.timestampSec}s`);
  return parts.join(' • ');
}

export function countRowResults(row: CompareRowDto, visibleGpuSlugs?: readonly string[]): number {
  const keys = visibleGpuSlugs ?? Object.keys(row.resultsByGpu);
  let count = 0;
  for (const slug of keys) {
    if (row.resultsByGpu[slug] != null) {
      count += 1;
    }
  }
  return count;
}

export function isLeaderCell(
  row: CompareRowDto,
  cell: BenchmarkCellDto | null | undefined,
  visibleGpuSlugs?: readonly string[],
): boolean {
  if (!cell) {
    return false;
  }
  if (countRowResults(row, visibleGpuSlugs) < 2) {
    return false;
  }
  return cell.avgFps === row.bestAvgFps;
}

export function isBestSpecValue(key: SpecKey, gpu: GpuDto, gpus: readonly GpuDto[]): boolean {
  if (key === 'vendor' || gpus.length < 2) {
    return false;
  }

  let getNum: (g: GpuDto) => number | null;
  let preferLower = false;

  switch (key) {
    case 'vram':
      getNum = (g) => g.vramGb;
      break;
    case 'bus':
      getNum = (g) => g.busWidthBit;
      break;
    case 'boost':
      getNum = (g) => g.boostClockMhz;
      break;
    case 'tdp':
      getNum = (g) => g.tdpW;
      preferLower = true;
      break;
  }

  const current = getNum(gpu);
  if (current === null) {
    return false;
  }

  const values = gpus.map(getNum).filter((v): v is number => v !== null);
  if (values.length < 2) {
    return false;
  }

  const target = preferLower ? Math.min(...values) : Math.max(...values);
  const allEqual = values.every((v) => v === target);
  if (allEqual) {
    return false;
  }

  return current === target;
}

export function mergeFilterOptions(
  available: readonly string[] | undefined,
  activeValue: string | null,
  canonicalOrder: readonly string[],
): string[] {
  const unique = new Set<string>();
  for (const item of available ?? []) {
    const normalized = item.trim().toLowerCase();
    if (normalized) {
      unique.add(normalized);
    }
  }
  if (activeValue?.trim()) {
    unique.add(activeValue.trim().toLowerCase());
  }

  const orderIndex = new Map<string, number>();
  canonicalOrder.forEach((value, idx) => orderIndex.set(value.toLowerCase(), idx));

  return [...unique].sort((a, b) => {
    const idxA = orderIndex.get(a);
    const idxB = orderIndex.get(b);
    if (idxA !== undefined && idxB !== undefined) {
      return idxA - idxB;
    }
    if (idxA !== undefined) {
      return -1;
    }
    if (idxB !== undefined) {
      return 1;
    }
    return a.localeCompare(b);
  });
}

export function parseGpuSlugsParam(param: string | null | undefined): string[] {
  if (!param) {
    return [];
  }
  const seen = new Set<string>();
  const result: string[] = [];
  for (const raw of param.split(',')) {
    const slug = raw.trim().toLowerCase();
    if (slug && !seen.has(slug)) {
      seen.add(slug);
      result.push(slug);
    }
  }
  return result;
}

export function parseTabParam(param: string | null | undefined): CompareTab {
  return param?.trim().toLowerCase() === 'specs' ? 'specs' : 'benchmarks';
}

export function pickDefaultGpuSlugs(
  gpus: readonly GpuDto[],
  preferred: readonly string[] = DEFAULT_GPU_SLUGS,
  limit = 3,
): string[] {
  if (gpus.length === 0 || limit <= 0) {
    return [];
  }
  const availableSlugs = new Set(gpus.map((g) => g.slug));
  const selected: string[] = [];
  const added = new Set<string>();

  for (const slug of preferred) {
    if (selected.length >= limit) {
      break;
    }
    if (availableSlugs.has(slug) && !added.has(slug)) {
      selected.push(slug);
      added.add(slug);
    }
  }

  for (const gpu of gpus) {
    if (selected.length >= limit) {
      break;
    }
    if (!added.has(gpu.slug)) {
      selected.push(gpu.slug);
      added.add(gpu.slug);
    }
  }

  return selected;
}

export function filterAvailableGpus(
  allGpus: readonly GpuDto[],
  selectedSlugs: readonly string[],
  query: string,
  vendorFilter: VendorKey | 'all' = 'all',
): GpuDto[] {
  const selected = new Set(selectedSlugs);
  const terms = query
    .trim()
    .toLowerCase()
    .split(/\s+/)
    .filter(Boolean);

  return allGpus.filter((gpu) => {
    if (selected.has(gpu.slug)) {
      return false;
    }
    if (vendorFilter !== 'all' && normalizeVendor(gpu.vendor) !== vendorFilter) {
      return false;
    }
    if (terms.length === 0) {
      return true;
    }
    const haystack = [
      gpu.name,
      gpu.vendor,
      gpu.slug,
      `${gpu.vramGb}gb`,
      `${gpu.vramGb} gb`,
      gpu.memoryType ?? '',
    ]
      .join(' ')
      .toLowerCase();

    return terms.every((term) => haystack.includes(term));
  });
}

export function filterCompareRows(
  rows: readonly CompareRowDto[],
  filters: Pick<CompareFilters, 'rt' | 'fg' | 'completeOnly'>,
  selectedGpuSlugs?: readonly string[],
): CompareRowDto[] {
  if (filters.rt && filters.fg && !filters.completeOnly) {
    return [...rows];
  }

  return rows.filter((row) => {
    const rtLevel = row.rtLevel.trim().toLowerCase();
    const fgMode = row.frameGenMode.trim().toLowerCase();

    if (!filters.rt && (rtLevel === 'rt' || rtLevel === 'path_tracing')) {
      return false;
    }

    if (!filters.fg && fgMode !== 'off') {
      return false;
    }

    if (filters.completeOnly) {
      const slugs =
        selectedGpuSlugs && selectedGpuSlugs.length > 0
          ? selectedGpuSlugs
          : Object.keys(row.resultsByGpu);
      if (slugs.length === 0 || !slugs.every((slug) => row.resultsByGpu[slug] != null)) {
        return false;
      }
    }

    return true;
  });
}

export function hasActiveFilters(filters: CompareFilters): boolean {
  return Boolean(
    filters.game ||
      filters.res ||
      filters.preset ||
      filters.upscalerMode ||
      !filters.rt ||
      filters.fg ||
      filters.completeOnly,
  );
}

export function filtersEqual(a: CompareFilters, b: CompareFilters): boolean {
  return (
    a.game === b.game &&
    a.res === b.res &&
    a.preset === b.preset &&
    a.upscalerMode === b.upscalerMode &&
    a.rt === b.rt &&
    a.fg === b.fg &&
    a.completeOnly === b.completeOnly
  );
}

export function formatSpecValue(
  value: number | string | null | undefined,
  unit?: string,
): string {
  if (value === null || value === undefined || value === '') {
    return '—';
  }
  return unit ? `${value} ${unit}` : String(value);
}

export function formatVramSpec(gpu: GpuDto): string {
  const base = `${gpu.vramGb} GB`;
  return gpu.memoryType?.trim() ? `${base} ${gpu.memoryType.trim()}` : base;
}

export function formatGpuHeaderSubtitle(gpu: GpuDto): string {
  const vram = formatVramSpec(gpu);
  if (gpu.tdpW !== null) {
    return `${vram} · ${gpu.tdpW} W`;
  }
  return vram;
}

export function formatSelectedCount(count: number, max = MAX_COMPARE_GPUS): string {
  return `${count} / ${max} GPUs`;
}

export function formatRowCount(count: number): string {
  return count === 1 ? '1 row' : `${count} rows`;
}

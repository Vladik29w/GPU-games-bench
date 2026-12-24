export interface GpuDto {
  slug: string;
  name: string;
  vendor: string;
  vramGb: number;
  memoryType: string | null;
  busWidthBit: number | null;
  boostClockMhz: number | null;
  tdpW: number | null;
}

export interface GameDto {
  slug: string;
  title: string;
  releaseYear: number | null;
}

export interface AvailableFiltersDto {
  resolutions: string[];
  presets: string[];
  upscalerModes: string[];
  rtLevels: string[];
  frameGenModes: string[];
}

export interface BenchmarkCellDto {
  avgFps: number;
  low1Pct: number | null;
  upscalerTech: string;
  upscalerMode?: string | null;
  youtubeUrl: string;
  timestampSec: number;
  channelName: string;
  publishedAt: string;
  sourceType: string;
  testCpu: string | null;
  warningFlag: string | null;
}

export interface CompareRowDto {
  gameSlug: string;
  gameTitle: string;
  resolution: string;
  preset: string;
  upscalerMode: string;
  rtLevel: string;
  frameGenMode: string;
  bestAvgFps: number;
  resultsByGpu: Record<string, BenchmarkCellDto | null>;
}

export interface CompareResponseDto {
  gpus: GpuDto[];
  availableFilters: AvailableFiltersDto;
  rows: CompareRowDto[];
}

export interface CompareFilters {
  res: string | null;
  preset: string | null;
  upscalerMode: string | null;
  rt: boolean;
  fg: boolean;
  completeOnly: boolean;
  game: string | null;
}

export type CompareTab = 'benchmarks' | 'specs';

export type VendorKey = 'nvidia' | 'amd' | 'intel' | 'other';

export const MAX_COMPARE_GPUS = 6;

export const EMPTY_FILTERS: CompareFilters = {
  res: null,
  preset: null,
  upscalerMode: null,
  rt: true,
  fg: false,
  completeOnly: false,
  game: null,
};

export const DEFAULT_GPU_SLUGS: readonly string[] = [
  'rtx-5060-8gb',
  'rtx-4070-12gb',
  'rx-7800-xt-16gb',
];

export const CANONICAL_RESOLUTIONS: readonly string[] = ['1080p', '1440p', '4k'];
export const CANONICAL_PRESETS: readonly string[] = [
  'low',
  'medium',
  'high',
  'ultra',
  'max',
  'custom',
];
export const CANONICAL_UPSCALER_MODES: readonly string[] = [
  'native',
  'ultra_quality',
  'quality',
  'balanced',
  'performance',
  'ultra_performance',
];
export const CANONICAL_RT_LEVELS: readonly string[] = ['off', 'rt', 'path_tracing'];
export const CANONICAL_FRAME_GEN_MODES: readonly string[] = ['off', '2x', '3x', '4x', '6x'];

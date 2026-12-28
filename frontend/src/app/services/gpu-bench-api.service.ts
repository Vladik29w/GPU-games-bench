import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { CompareFilters, CompareResponseDto, GameDto, GpuDto } from '../models/benchmark.models';

function buildApiUrl(path: string): string {
  const baseUrl = environment.apiBaseUrl.replace(/\/+$/, '');
  return `${baseUrl}${path}`;
}

export function buildCompareHttpParams(
  gpuSlugs: readonly string[],
  filters: CompareFilters,
): HttpParams {
  let params = new HttpParams().set('gpus', gpuSlugs.join(','));

  const optionalEntries: Array<[keyof CompareFilters, string | null]> = [
    ['res', filters.res],
    ['preset', filters.preset],
    ['upscalerMode', filters.upscalerMode],
    ['game', filters.game],
  ];

  for (const [key, value] of optionalEntries) {
    const trimmed = value?.trim();
    if (trimmed) {
      params = params.set(key, trimmed);
    }
  }

  return params;
}

@Injectable({
  providedIn: 'root',
})
export class GpuBenchApiService {
  private readonly http = inject(HttpClient);

  getGpus(): Observable<GpuDto[]> {
    return this.http.get<GpuDto[]>(buildApiUrl('/api/gpus'));
  }

  getGames(): Observable<GameDto[]> {
    return this.http.get<GameDto[]>(buildApiUrl('/api/games'));
  }

  compare(gpuSlugs: readonly string[], filters: CompareFilters): Observable<CompareResponseDto> {
    return this.http.get<CompareResponseDto>(buildApiUrl('/api/compare'), {
      params: buildCompareHttpParams(gpuSlugs, filters),
    });
  }
}

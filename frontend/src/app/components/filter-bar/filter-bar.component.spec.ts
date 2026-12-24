import { TestBed } from '@angular/core/testing';
import {
  CompareFilters,
  EMPTY_FILTERS,
  GameDto,
} from '../../models/benchmark.models';
import { FilterBarComponent } from './filter-bar.component';

const MOCK_GAMES: readonly GameDto[] = [
  { slug: 'alan-wake-2', title: 'Alan Wake 2', releaseYear: 2023 },
  { slug: 'cyberpunk-2077', title: 'Cyberpunk 2077', releaseYear: 2020 },
  { slug: 'elden-ring', title: 'Elden Ring', releaseYear: 2022 },
];

describe('FilterBarComponent', () => {
  async function setup(filters: CompareFilters = EMPTY_FILTERS) {
    await TestBed.configureTestingModule({
      imports: [FilterBarComponent],
    }).compileComponents();

    const fixture = TestBed.createComponent(FilterBarComponent);
    fixture.componentRef.setInput('games', MOCK_GAMES);
    fixture.componentRef.setInput('availableFilters', {
      resolutions: ['1080p', '1440p', '4k'],
      presets: ['high', 'ultra'],
      upscalerModes: ['native', 'quality'],
      rtLevels: ['off', 'rt'],
      frameGenModes: ['off', '2x'],
    });
    fixture.componentRef.setInput('filters', filters);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  it('wires dialog and combobox/listbox ARIA attributes and supports keyboard navigation', async () => {
    const fixture = await setup();
    const el = fixture.nativeElement as HTMLElement;
    const emitted: Partial<CompareFilters>[] = [];
    fixture.componentInstance.filtersChange.subscribe((v) => emitted.push(v));

    const trigger = el.querySelector<HTMLButtonElement>('.game-trigger')!;
    expect(trigger.getAttribute('aria-haspopup')).toBe('dialog');
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(trigger.getAttribute('aria-controls')).toBeNull();

    fixture.componentInstance.openGameMenu();
    fixture.detectChanges();

    expect(trigger.getAttribute('aria-expanded')).toBe('true');
    const panel = el.querySelector<HTMLElement>('.game-panel')!;
    const panelId = trigger.getAttribute('aria-controls');
    expect(panelId).toBeTruthy();
    expect(panel.id).toBe(panelId);

    const search = el.querySelector<HTMLInputElement>('.game-search')!;
    const listbox = el.querySelector<HTMLElement>('[role="listbox"]')!;
    expect(search.getAttribute('role')).toBe('combobox');
    expect(search.getAttribute('aria-controls')).toBe(listbox.id);

    const options = [...el.querySelectorAll<HTMLButtonElement>('.game-option')];
    expect(options.map((o) => o.textContent?.trim())).toEqual([
      'All games',
      'Alan Wake 22023',
      'Cyberpunk 20772020',
      'Elden Ring2022',
    ]);
    expect(search.getAttribute('aria-activedescendant')).toBe(options[0].id);
    expect(options[0].getAttribute('aria-selected')).toBe('true');

    // ArrowDown -> Alan Wake 2
    search.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', cancelable: true }));
    fixture.detectChanges();
    expect(search.getAttribute('aria-activedescendant')).toBe(options[1].id);

    // End -> Elden Ring
    search.dispatchEvent(new KeyboardEvent('keydown', { key: 'End', cancelable: true }));
    fixture.detectChanges();
    expect(search.getAttribute('aria-activedescendant')).toBe(options[3].id);

    // ArrowUp -> Cyberpunk 2077
    search.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowUp', cancelable: true }));
    fixture.detectChanges();
    expect(search.getAttribute('aria-activedescendant')).toBe(options[2].id);

    // Enter selects Cyberpunk 2077 and closes panel
    search.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', cancelable: true }));
    fixture.detectChanges();
    expect(emitted).toEqual([{ game: 'cyberpunk-2077' }]);
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(el.querySelector('.game-panel')).toBeNull();
  });

  it('filters games, handles empty results, and clears activedescendant', async () => {
    const fixture = await setup();
    const el = fixture.nativeElement as HTMLElement;
    const emitted: Partial<CompareFilters>[] = [];
    fixture.componentInstance.filtersChange.subscribe((v) => emitted.push(v));

    el.querySelector<HTMLButtonElement>('.game-trigger')!.click();
    fixture.detectChanges();

    const search = el.querySelector<HTMLInputElement>('.game-search')!;
    search.value = 'cyber';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    const filtered = [...el.querySelectorAll<HTMLButtonElement>('.game-option')];
    expect(filtered).toHaveLength(1);
    expect(filtered[0].textContent).toContain('Cyberpunk 2077');
    expect(search.getAttribute('aria-activedescendant')).toBe(filtered[0].id);

    // Empty search results
    search.value = 'nonexistent';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    expect(el.querySelectorAll('.game-option')).toHaveLength(0);
    expect(el.querySelector('.empty-games')?.textContent?.trim()).toBe('No games found');
    expect(search.getAttribute('aria-activedescendant')).toBeNull();

    // Pressing Enter with no results emits nothing
    search.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', cancelable: true }));
    expect(emitted).toEqual([]);

    // Escape closes menu
    search.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', cancelable: true }));
    fixture.detectChanges();
    expect(el.querySelector('.game-panel')).toBeNull();
  });

  it('emits select filter changes, reset, and closes on outside click', async () => {
    const fixture = await setup({ ...EMPTY_FILTERS, res: '1440p' });
    const el = fixture.nativeElement as HTMLElement;
    const emitted: Partial<CompareFilters>[] = [];
    let resets = 0;
    fixture.componentInstance.filtersChange.subscribe((v) => emitted.push(v));
    fixture.componentInstance.resetFilters.subscribe(() => {
      resets += 1;
    });

    const resSelect = el.querySelector<HTMLSelectElement>('#filter-res')!;
    expect(resSelect.getAttribute('name')).toBe('res');
    resSelect.value = '4k';
    resSelect.dispatchEvent(new Event('change'));
    expect(emitted).toEqual([{ res: '4k' }]);

    el.querySelector<HTMLButtonElement>('.reset-btn')!.click();
    expect(resets).toBe(1);

    el.querySelector<HTMLButtonElement>('.game-trigger')!.click();
    fixture.detectChanges();
    expect(el.querySelector('.game-panel')).toBeTruthy();

    document.body.click();
    fixture.detectChanges();
    expect(el.querySelector('.game-panel')).toBeNull();
  });

  it('assigns unique control IDs across multiple instances', async () => {
    await TestBed.configureTestingModule({
      imports: [FilterBarComponent],
    }).compileComponents();

    const first = TestBed.createComponent(FilterBarComponent);
    const second = TestBed.createComponent(FilterBarComponent);
    first.componentRef.setInput('games', MOCK_GAMES);
    first.componentRef.setInput('filters', EMPTY_FILTERS);
    second.componentRef.setInput('games', MOCK_GAMES);
    second.componentRef.setInput('filters', EMPTY_FILTERS);
    first.detectChanges();
    second.detectChanges();
    first.componentInstance.openGameMenu();
    second.componentInstance.openGameMenu();
    first.detectChanges();
    second.detectChanges();

    const firstControls = first.nativeElement
      .querySelector('.game-trigger')
      ?.getAttribute('aria-controls');
    const secondControls = second.nativeElement
      .querySelector('.game-trigger')
      ?.getAttribute('aria-controls');

    expect(firstControls).toBeTruthy();
    expect(secondControls).toBeTruthy();
    expect(firstControls).not.toBe(secondControls);
  });

  it('renders Ray Tracing, Frame Gen, and All GPUs tested switches and emits boolean changes', async () => {
    const fixture = await setup();
    const el = fixture.nativeElement as HTMLElement;
    const emitted: Partial<CompareFilters>[] = [];
    fixture.componentInstance.filtersChange.subscribe((v) => emitted.push(v));

    const rtSwitch = el.querySelector<HTMLInputElement>('#filter-rt')!;
    const fgSwitch = el.querySelector<HTMLInputElement>('#filter-fg')!;
    const completeSwitch = el.querySelector<HTMLInputElement>('#filter-complete')!;

    expect(rtSwitch.getAttribute('role')).toBe('switch');
    expect(fgSwitch.getAttribute('role')).toBe('switch');
    expect(completeSwitch.getAttribute('role')).toBe('switch');
    expect(rtSwitch.checked).toBe(true);
    expect(fgSwitch.checked).toBe(false);
    expect(completeSwitch.checked).toBe(false);

    rtSwitch.click();
    fgSwitch.click();
    completeSwitch.click();
    fixture.detectChanges();

    expect(emitted).toEqual([{ rt: false }, { fg: true }, { completeOnly: true }]);
  });
});

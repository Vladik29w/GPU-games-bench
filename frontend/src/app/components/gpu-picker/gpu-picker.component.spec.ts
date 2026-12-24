import { TestBed } from '@angular/core/testing';
import { GpuDto } from '../../models/benchmark.models';
import { GpuPickerComponent } from './gpu-picker.component';

const MOCK_GPUS: readonly GpuDto[] = [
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
    slug: 'rx-7800-xt-16gb',
    name: 'AMD Radeon RX 7800 XT',
    vendor: 'AMD',
    vramGb: 16,
    memoryType: 'GDDR6',
    busWidthBit: 256,
    boostClockMhz: 2430,
    tdpW: 263,
  },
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
];

describe('GpuPickerComponent', () => {
  async function setup(selectedSlugs: readonly string[] = [], maxGpus = 6) {
    await TestBed.configureTestingModule({
      imports: [GpuPickerComponent],
    }).compileComponents();

    const fixture = TestBed.createComponent(GpuPickerComponent);
    fixture.componentRef.setInput('allGpus', MOCK_GPUS);
    fixture.componentRef.setInput('selectedSlugs', selectedSlugs);
    fixture.componentRef.setInput('maxGpus', maxGpus);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  it('wires dialog and combobox/listbox ARIA attributes and supports keyboard navigation', async () => {
    const fixture = await setup();
    const el = fixture.nativeElement as HTMLElement;
    const selected: string[] = [];
    fixture.componentInstance.gpuSelected.subscribe((slug) => selected.push(slug));

    const trigger = el.querySelector<HTMLButtonElement>('.add-gpu-slot-btn')!;
    expect(trigger.getAttribute('aria-haspopup')).toBe('dialog');
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(trigger.getAttribute('aria-controls')).toBeNull();

    fixture.componentInstance.openPanel();
    fixture.detectChanges();

    expect(trigger.getAttribute('aria-expanded')).toBe('true');
    const panel = el.querySelector<HTMLElement>('.picker-panel')!;
    const panelId = trigger.getAttribute('aria-controls');
    expect(panelId).toBeTruthy();
    expect(panel.id).toBe(panelId);

    const search = el.querySelector<HTMLInputElement>('.search-input')!;
    const listbox = el.querySelector<HTMLElement>('[role="listbox"]')!;
    expect(search.getAttribute('role')).toBe('combobox');
    expect(search.getAttribute('aria-controls')).toBe(listbox.id);

    const options = [...el.querySelectorAll<HTMLButtonElement>('.gpu-option')];
    expect(options).toHaveLength(3);
    expect(search.getAttribute('aria-activedescendant')).toBe(options[0].id);
    expect(options[0].getAttribute('aria-selected')).toBe('true');

    // End -> Intel Arc B580
    search.dispatchEvent(new KeyboardEvent('keydown', { key: 'End', cancelable: true }));
    fixture.detectChanges();
    expect(search.getAttribute('aria-activedescendant')).toBe(options[2].id);

    // Home -> NVIDIA RTX 5060
    search.dispatchEvent(new KeyboardEvent('keydown', { key: 'Home', cancelable: true }));
    fixture.detectChanges();
    expect(search.getAttribute('aria-activedescendant')).toBe(options[0].id);

    // ArrowDown -> AMD Radeon RX 7800 XT
    search.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', cancelable: true }));
    fixture.detectChanges();
    expect(search.getAttribute('aria-activedescendant')).toBe(options[1].id);

    // Enter selects AMD Radeon RX 7800 XT and closes
    search.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', cancelable: true }));
    fixture.detectChanges();
    expect(selected).toEqual(['rx-7800-xt-16gb']);
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(el.querySelector('.picker-panel')).toBeNull();
  });

  it('filters by vendor chip and search text and clamps activeIndex with linkedSignal', async () => {
    const fixture = await setup();
    const el = fixture.nativeElement as HTMLElement;

    el.querySelector<HTMLButtonElement>('.add-gpu-slot-btn')!.click();
    fixture.detectChanges();

    const search = el.querySelector<HTMLInputElement>('.search-input')!;
    // Move to last option (index 2)
    search.dispatchEvent(new KeyboardEvent('keydown', { key: 'End', cancelable: true }));
    fixture.detectChanges();

    // Filter to AMD only (1 result) — activeIndex resets/clamps cleanly
    const amdChip = [...el.querySelectorAll<HTMLButtonElement>('.vendor-chip')].find(
      (btn) => btn.textContent?.trim() === 'AMD',
    )!;
    amdChip.click();
    fixture.detectChanges();

    expect(amdChip.getAttribute('aria-pressed')).toBe('true');
    const amdOptions = [...el.querySelectorAll<HTMLButtonElement>('.gpu-option')];
    expect(amdOptions).toHaveLength(1);
    expect(amdOptions[0].textContent).toContain('AMD Radeon RX 7800 XT');
    expect(search.getAttribute('aria-activedescendant')).toBe(amdOptions[0].id);

    // Search with no matches
    search.value = 'rtx 9999';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    expect(el.querySelectorAll('.gpu-option')).toHaveLength(0);
    expect(el.querySelector('.empty-msg')?.textContent?.trim()).toBe('No GPUs found');
    expect(search.getAttribute('aria-activedescendant')).toBeNull();

    // Escape closes picker
    search.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', cancelable: true }));
    fixture.detectChanges();
    expect(el.querySelector('.picker-panel')).toBeNull();
  });

  it('disables trigger at limit and closes on outside click', async () => {
    const fixture = await setup(['rtx-5060-8gb', 'rx-7800-xt-16gb'], 2);
    const el = fixture.nativeElement as HTMLElement;
    const trigger = el.querySelector<HTMLButtonElement>('.add-gpu-slot-btn')!;
    expect(trigger.disabled).toBe(true);
    expect(trigger.textContent).toContain('Limit reached');

    fixture.componentInstance.openPanel();
    fixture.detectChanges();
    expect(el.querySelector('.picker-panel')).toBeNull();

    fixture.componentRef.setInput('maxGpus', 6);
    fixture.detectChanges();
    trigger.click();
    fixture.detectChanges();
    expect(el.querySelector('.picker-panel')).toBeTruthy();

    document.body.click();
    fixture.detectChanges();
    expect(el.querySelector('.picker-panel')).toBeNull();
  });

  it('assigns unique control IDs across multiple instances', async () => {
    await TestBed.configureTestingModule({
      imports: [GpuPickerComponent],
    }).compileComponents();

    const first = TestBed.createComponent(GpuPickerComponent);
    const second = TestBed.createComponent(GpuPickerComponent);
    first.componentRef.setInput('allGpus', MOCK_GPUS);
    first.componentRef.setInput('selectedSlugs', []);
    second.componentRef.setInput('allGpus', MOCK_GPUS);
    second.componentRef.setInput('selectedSlugs', []);
    first.detectChanges();
    second.detectChanges();
    first.componentInstance.openPanel();
    second.componentInstance.openPanel();
    first.detectChanges();
    second.detectChanges();

    const firstControls = first.nativeElement
      .querySelector('.add-gpu-slot-btn')
      ?.getAttribute('aria-controls');
    const secondControls = second.nativeElement
      .querySelector('.add-gpu-slot-btn')
      ?.getAttribute('aria-controls');

    expect(firstControls).toBeTruthy();
    expect(secondControls).toBeTruthy();
    expect(firstControls).not.toBe(secondControls);
  });
});

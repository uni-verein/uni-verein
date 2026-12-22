import { test, expect } from '@playwright/test';
import {
  contrastRatio,
  hexToHsl,
  hslToHex,
  isHexColor,
  normalizeHexColor,
} from '../src/theme/colorMath';
import {
  darkenSidebarColor,
  deriveBrandColors,
  prefersDarkText,
  resolveSidebarBackground,
  sidebarColorFromPrimary,
  sidebarTextContrast,
} from '../src/theme/deriveBrandColors';
import { DEFAULT_BRANDING } from '../src/theme/defaultBranding';
import { normalizeBranding } from '../src/utils/brandingCache';

test.describe('colorMath', () => {
  test('accepts only #rrggbb', () => {
    expect(isHexColor('#2f55c4')).toBe(true);
    expect(isHexColor('#2F55C4')).toBe(true);
    for (const bad of [
      '',
      'red',
      '#fff',
      '#2f55c4 ',
      '#2f55c4\n',
      '2f55c4',
      '#gggggg',
      null,
      undefined,
    ]) {
      expect(isHexColor(bad)).toBe(false);
    }
  });

  test('normalizes to lower case or null', () => {
    expect(normalizeHexColor('#2F55C4')).toBe('#2f55c4');
    expect(normalizeHexColor('blue')).toBeNull();
    expect(normalizeHexColor(null)).toBeNull();
  });

  test('hex and hsl round trip stays within one step per channel', () => {
    for (const hex of ['#2f55c4', '#0f766e', '#a32d4a', '#ffffff', '#000000', '#808080']) {
      const [h, s, l] = hexToHsl(hex);
      const back = hslToHex(h, s, l);
      for (const i of [1, 3, 5]) {
        const a = parseInt(hex.slice(i, i + 2), 16);
        const b = parseInt(back.slice(i, i + 2), 16);
        expect(Math.abs(a - b)).toBeLessThanOrEqual(1);
      }
    }
  });

  test('contrast ratio of black on white is 21', () => {
    expect(contrastRatio('#000000', '#ffffff')).toBeCloseTo(21, 5);
    expect(contrastRatio('#ffffff', '#ffffff')).toBeCloseTo(1, 5);
  });
});

test.describe('deriveBrandColors', () => {
  test('default branding keeps the cobalt blue and an automatic light sidebar', () => {
    const light = deriveBrandColors('light', DEFAULT_BRANDING);
    expect(light.primary.main).toBe('#2f55c4');
    expect(light.primary.contrastText).toBe('#ffffff');
    expect(light.sidebar.background).toBe('#ffffff');
    expect(prefersDarkText(light.sidebar.background)).toBe(true);
    expect(light.sidebar.strong).toBe('#101c3b');
  });

  test('the automatic sidebar follows the light and dark mode of the app', () => {
    expect(deriveBrandColors('light', DEFAULT_BRANDING).sidebar.background).toBe('#ffffff');
    const dark = deriveBrandColors('dark', DEFAULT_BRANDING).sidebar;
    expect(dark.background).toBe('#1e1e1e');
    expect(prefersDarkText(dark.background)).toBe(false);
    expect(contrastRatio(dark.text, dark.background)).toBeGreaterThanOrEqual(4.5);
    expect(contrastRatio(dark.muted, dark.background)).toBeGreaterThanOrEqual(4.5);
  });

  test('light sidebar text is dark and readable', () => {
    const { sidebar } = deriveBrandColors('light', DEFAULT_BRANDING);
    expect(contrastRatio(sidebar.text, sidebar.background)).toBeGreaterThanOrEqual(4.5);
    expect(contrastRatio(sidebar.muted, sidebar.background)).toBeGreaterThanOrEqual(4.5);
    expect(contrastRatio(sidebar.activeText, sidebar.activeBackground)).toBeGreaterThanOrEqual(4.5);
  });

  test('a dark custom sidebar uses light text that stays readable in both modes', () => {
    for (const mode of ['light', 'dark'] as const) {
      const { sidebar } = deriveBrandColors(mode, { primaryColor: null, sidebarColor: '#101c3b' });
      expect(sidebar.background).toBe(mode === 'light' ? '#101c3b' : darkenSidebarColor('#101c3b'));
      expect(prefersDarkText(sidebar.background)).toBe(false);
      expect(contrastRatio(sidebar.text, sidebar.background)).toBeGreaterThanOrEqual(4.5);
      expect(contrastRatio(sidebar.muted, sidebar.background)).toBeGreaterThanOrEqual(4.5);
      expect(contrastRatio(sidebar.activeText, sidebar.activeBackground)).toBeGreaterThanOrEqual(
        4.5,
      );
    }
  });

  test('the sidebar color derived from the main color is dark and keeps its hue', () => {
    for (const primaryColor of ['#2f55c4', '#0f766e', '#2f7a3d', '#a32d4a', '#6a45c9', '#b8420f']) {
      const derived = sidebarColorFromPrimary(primaryColor);
      const [primaryHue] = hexToHsl(primaryColor);
      const [hue, , lightness] = hexToHsl(derived);
      expect(Math.abs(hue - primaryHue)).toBeLessThanOrEqual(3);
      expect(lightness).toBeLessThanOrEqual(16);
      expect(prefersDarkText(derived)).toBe(false);
      expect(sidebarTextContrast(derived)).toBeGreaterThanOrEqual(4.5);
    }
    expect(sidebarColorFromPrimary(null)).toBe(sidebarColorFromPrimary('#2f55c4'));
    expect(sidebarColorFromPrimary('#2f55c4')).not.toBe(sidebarColorFromPrimary('#a32d4a'));
  });

  test('a stored sidebar color is darkened automatically in dark mode', () => {
    for (const color of ['#f4efe4', '#ffffff', '#7a1f2b', '#101c3b']) {
      const [hue, , lightness] = hexToHsl(color);
      const dark = resolveSidebarBackground('dark', { primaryColor: null, sidebarColor: color });
      const [darkHue, , darkLightness] = hexToHsl(dark);
      expect(darkLightness).toBeLessThanOrEqual(Math.min(lightness, 12));
      expect(prefersDarkText(dark)).toBe(false);
      expect(sidebarTextContrast(dark)).toBeGreaterThanOrEqual(4.5);
      if (hexToHsl(color)[1] >= 10) expect(Math.abs(darkHue - hue)).toBeLessThanOrEqual(3);
      expect(resolveSidebarBackground('light', { primaryColor: null, sidebarColor: color })).toBe(
        color,
      );
    }
  });

  test('every preset gives readable text on automatic and custom sidebars', () => {
    for (const primaryColor of ['#2f55c4', '#0f766e', '#2f7a3d', '#a32d4a', '#6a45c9', '#b8420f']) {
      for (const sidebarColor of [null, '#101c3b', '#f4efe4']) {
        const { sidebar } = deriveBrandColors('light', { primaryColor, sidebarColor });
        expect(contrastRatio(sidebar.text, sidebar.background)).toBeGreaterThanOrEqual(4.5);
        expect(contrastRatio(sidebar.muted, sidebar.background)).toBeGreaterThanOrEqual(4.5);
      }
    }
  });

  test('custom sidebar colors pick light or dark text automatically', () => {
    for (const sidebarColor of ['#f4efe4', '#101c3b', '#7a1f2b', '#fafafa', '#0b3d2e']) {
      const background = resolveSidebarBackground('light', { primaryColor: null, sidebarColor });
      expect(background).toBe(sidebarColor);
      expect(sidebarTextContrast(background)).toBeGreaterThanOrEqual(4.5);
    }
  });

  test('an invalid custom sidebar color falls back to the automatic one', () => {
    expect(resolveSidebarBackground('light', { primaryColor: null, sidebarColor: 'navy' })).toBe(
      '#ffffff',
    );
    expect(resolveSidebarBackground('dark', { primaryColor: null, sidebarColor: 'navy' })).toBe(
      '#1e1e1e',
    );
  });

  test('dark mode lightens the main color', () => {
    const dark = deriveBrandColors('dark', DEFAULT_BRANDING);
    expect(hexToHsl(dark.primary.main)[2]).toBeGreaterThanOrEqual(69);
    expect(contrastRatio(dark.primary.main, '#121212')).toBeGreaterThanOrEqual(4.5);
  });

  test('an invalid main color falls back to the default', () => {
    const result = deriveBrandColors('light', {
      primaryColor: 'javascript:alert(1)',
      sidebarColor: null,
    });
    expect(result.primary.main).toBe('#2f55c4');
  });

  test('auth background is a gradient built from the main color hue', () => {
    const { brand } = deriveBrandColors('light', { ...DEFAULT_BRANDING, primaryColor: '#0f766e' });
    expect(brand.authBackground).toMatch(
      /^linear-gradient\(135deg, #[0-9a-f]{6} 0%, #[0-9a-f]{6} 100%\)$/,
    );
  });
});

test.describe('normalizeBranding', () => {
  test('drops everything that is not a color', () => {
    expect(normalizeBranding({ primaryColor: 'red', sidebarColor: '#12' })).toEqual(
      DEFAULT_BRANDING,
    );
    expect(normalizeBranding({ primaryColor: '#A32D4A', sidebarColor: '#F4EFE4' })).toEqual({
      primaryColor: '#a32d4a',
      sidebarColor: '#f4efe4',
    });
  });
});

import type { Branding } from '../theme/Branding';
import { DEFAULT_BRANDING } from '../theme/defaultBranding';
import { normalizeHexColor } from '../theme/colorMath';

const STORAGE_KEY = 'branding';

export function normalizeBranding(value: Partial<Branding> | null | undefined): Branding {
  return {
    primaryColor: normalizeHexColor(value?.primaryColor),
    sidebarColor: normalizeHexColor(value?.sidebarColor),
  };
}

export function loadCachedBranding(): Branding {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    return normalizeBranding(raw ? (JSON.parse(raw) as Partial<Branding>) : null);
  } catch {
    return DEFAULT_BRANDING;
  }
}

export function saveCachedBranding(branding: Branding) {
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(branding));
  } catch {
    return;
  }
}

export function hasCachedBranding(): boolean {
  try {
    return localStorage.getItem(STORAGE_KEY) !== null;
  } catch {
    return false;
  }
}

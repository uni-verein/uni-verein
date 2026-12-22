import { useState, useCallback, useEffect, ReactNode } from 'react';
import { apiFile } from '../api';
import { PageConfigContext } from '../hooks/usePageConfig';
import { DEFAULT_CAPABILITIES } from '../utils/capabilities';
import { DEFAULT_BRANDING } from '../theme/defaultBranding';
import { loadCachedBranding, normalizeBranding, saveCachedBranding } from '../utils/brandingCache';
import type { ConfigContextType } from '../types';

const RETRY_INTERVAL_MS = 15_000;

export const PageConfigProvider = ({ children }: { children: ReactNode }) => {
  const [config, setConfig] = useState<ConfigContextType['config']>(() => ({
    pageName: '',
    logo: '',
    demo: false,
    capabilities: DEFAULT_CAPABILITIES,
    ...loadCachedBranding(),
  }));
  const [loading, setLoading] = useState(true);
  const [serverReachable, setServerReachable] = useState(true);

  const reloadConfig = useCallback(async () => {
    setLoading(true);
    try {
      const res = await apiFile('/web-page-config');
      if (res.status === 404) {
        saveCachedBranding(DEFAULT_BRANDING);
        setConfig((prev) => ({ ...prev, ...DEFAULT_BRANDING }));
        throw new Error('API Error');
      }
      if (!res.ok) throw new Error('API Error');
      const response = await res.json().catch(() => null);
      if (response) {
        const branding = normalizeBranding(response);
        saveCachedBranding(branding);
        setConfig({
          ...response,
          ...branding,
          capabilities: response.capabilities ?? DEFAULT_CAPABILITIES,
        });
      }
      setServerReachable(true);
    } catch (err) {
      setServerReachable(!(err instanceof TypeError));
      throw err;
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    if (serverReachable) return;

    const interval = setInterval(() => {
      reloadConfig().catch(() => {});
    }, RETRY_INTERVAL_MS);

    return () => clearInterval(interval);
  }, [serverReachable, reloadConfig]);

  return (
    <PageConfigContext.Provider value={{ config, loading, reloadConfig, serverReachable }}>
      {children}
    </PageConfigContext.Provider>
  );
};

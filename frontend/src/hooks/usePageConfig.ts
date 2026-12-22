import { createContext, useContext } from 'react';
import { ConfigContextType } from '../types';
import { DEFAULT_CAPABILITIES } from '../utils/capabilities';
import { DEFAULT_BRANDING } from '../theme/defaultBranding';

export const PageConfigContext = createContext<ConfigContextType>({
  config: {
    pageName: '',
    logo: '',
    demo: false,
    capabilities: DEFAULT_CAPABILITIES,
    ...DEFAULT_BRANDING,
  },
  loading: true,
  reloadConfig: async () => {},
  serverReachable: true,
});

export const usePageConfig = () => useContext(PageConfigContext);

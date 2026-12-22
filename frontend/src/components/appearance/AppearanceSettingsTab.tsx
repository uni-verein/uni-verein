import { useMemo, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  Divider,
  Paper,
  Typography,
} from '@mui/material';
import SaveIcon from '@mui/icons-material/Save';
import RestartAltIcon from '@mui/icons-material/RestartAlt';
import { useTranslation } from 'react-i18next';
import { api } from '../../api';
import { useSnackbar } from '../../hooks/useSnackbar';
import type { Branding } from '../../theme/Branding';
import { contrastRatio } from '../../theme/colorMath';
import { MIN_TEXT_CONTRAST } from '../../theme/contrastLimits';
import {
  DEFAULT_BRANDING,
  DEFAULT_CUSTOM_SIDEBAR_COLOR,
  DEFAULT_PRIMARY_COLOR,
} from '../../theme/defaultBranding';
import {
  resolvePrimaryColor,
  resolveSidebarBackground,
  sidebarColorFromPrimary,
  sidebarTextContrast,
} from '../../theme/deriveBrandColors';
import { WebPageConfigState } from '../../types';
import { normalizeBranding } from '../../utils/brandingCache';
import type { AppearanceDraft } from './AppearanceDraft';
import { AppearancePreview } from './AppearancePreview';
import { PrimaryColorSection } from './PrimaryColorSection';
import type { SidebarChoice } from './SidebarChoice';
import { SidebarColorSection } from './SidebarColorSection';

function choiceFrom(saved: Branding): SidebarChoice {
  if (saved.sidebarColor === null) return 'AUTOMATIC';
  return saved.sidebarColor === sidebarColorFromPrimary(saved.primaryColor) ? 'PRIMARY' : 'CUSTOM';
}

function draftFrom(saved: Branding): AppearanceDraft {
  const sidebar = choiceFrom(saved);
  return {
    primary: resolvePrimaryColor(saved),
    sidebar,
    customColor:
      sidebar === 'CUSTOM' && saved.sidebarColor
        ? saved.sidebarColor
        : DEFAULT_CUSTOM_SIDEBAR_COLOR,
  };
}

function sidebarColorOf(draft: AppearanceDraft): string | null {
  if (draft.sidebar === 'PRIMARY') return sidebarColorFromPrimary(draft.primary);
  if (draft.sidebar === 'CUSTOM') return draft.customColor;
  return null;
}

export default function AppearanceSettingsTab({
  config,
  onSaved,
  onError,
}: {
  config: WebPageConfigState;
  onSaved: () => Promise<void>;
  onError: (message: string | null) => void;
}) {
  const { t } = useTranslation();
  const setSnackbar = useSnackbar();
  const saved = useMemo(
    () => normalizeBranding(config),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [config.primaryColor, config.sidebarColor],
  );
  const savedKey = `${saved.primaryColor}|${saved.sidebarColor}`;
  const [draft, setDraft] = useState<AppearanceDraft>(() => draftFrom(saved));
  const [syncedKey, setSyncedKey] = useState(savedKey);
  const [loading, setLoading] = useState(false);

  if (syncedKey !== savedKey) {
    setSyncedKey(savedKey);
    setDraft(draftFrom(saved));
  }

  const branding: Branding = useMemo(
    () => ({
      primaryColor: draft.primary,
      sidebarColor: sidebarColorOf(draft),
    }),
    [draft],
  );

  const dirty =
    draft.primary !== resolvePrimaryColor(saved) || branding.sidebarColor !== saved.sidebarColor;

  const hasConfig = config.id !== undefined;
  const primaryReadable = contrastRatio('#ffffff', draft.primary) >= MIN_TEXT_CONTRAST;
  const sidebarReadable =
    sidebarTextContrast(resolveSidebarBackground('light', branding)) >= MIN_TEXT_CONTRAST;
  const readable = primaryReadable && sidebarReadable;

  const persist = async (next: Branding, successMessage: string) => {
    setLoading(true);
    try {
      await api('/web-page-config/appearance', {
        method: 'PUT',
        body: JSON.stringify({
          primaryColor: next.primaryColor === DEFAULT_PRIMARY_COLOR ? null : next.primaryColor,
          sidebarColor: next.sidebarColor,
        }),
      });
      setSnackbar({ status: 'success', message: successMessage });
    } catch {
      onError(t('pages.generalConfig.appearance.saveFailed'));
      setSnackbar({ status: 'error', message: t('pages.generalConfig.snackbar.saveError') });
    } finally {
      setLoading(false);
      try {
        await onSaved();
      } catch {
        onError(t('pages.generalConfig.appearance.reloadFailed'));
      }
    }
  };

  const handleSave = (e: React.FormEvent) => {
    e.preventDefault();
    if (!readable) return;
    persist(branding, t('pages.generalConfig.appearance.saved'));
  };

  const handleReset = () => {
    setDraft(draftFrom(DEFAULT_BRANDING));
    persist(DEFAULT_BRANDING, t('pages.generalConfig.appearance.resetDone'));
  };

  return (
    <Box sx={{ display: 'flex', gap: 3, alignItems: 'flex-start', flexWrap: 'wrap' }}>
      <Paper
        variant="outlined"
        sx={{ flex: '1 1 460px', minWidth: 0, p: { xs: 2, md: 4 }, borderRadius: 3 }}
      >
        <form onSubmit={handleSave}>
          {!hasConfig && (
            <Alert severity="info" sx={{ mb: 3 }}>
              {t('pages.generalConfig.appearance.clubNameRequired')}
            </Alert>
          )}

          <PrimaryColorSection
            value={draft.primary}
            onChange={(hex) => setDraft((prev) => ({ ...prev, primary: hex }))}
          />

          <Divider sx={{ my: 4 }} />

          <SidebarColorSection
            branding={branding}
            choice={draft.sidebar}
            customColor={draft.customColor}
            onChoiceChange={(sidebar) => setDraft((prev) => ({ ...prev, sidebar }))}
            onCustomColorChange={(hex) => setDraft((prev) => ({ ...prev, customColor: hex }))}
          />

          <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.5, flexWrap: 'wrap', mt: 4 }}>
            <Button
              type="submit"
              variant="contained"
              size="large"
              disabled={loading || !hasConfig || !dirty || !readable}
              startIcon={loading ? <CircularProgress size={20} color="inherit" /> : <SaveIcon />}
              sx={{ borderRadius: 2, px: 3, textTransform: 'none' }}
            >
              {t('pages.generalConfig.appearance.save')}
            </Button>
            <Button
              variant="outlined"
              size="large"
              color="inherit"
              disabled={loading || !hasConfig}
              onClick={handleReset}
              startIcon={<RestartAltIcon />}
              sx={{ borderRadius: 2, px: 3, textTransform: 'none' }}
            >
              {t('pages.generalConfig.appearance.reset')}
            </Button>
            {dirty && (
              <Chip
                size="small"
                color="primary"
                variant="outlined"
                label={t('pages.generalConfig.appearance.unsaved')}
                role="status"
                sx={{ fontWeight: 600 }}
              />
            )}
          </Box>
          {!readable && (
            <Alert severity="warning" sx={{ mt: 2 }}>
              {primaryReadable
                ? t('pages.generalConfig.appearance.blockedSidebar')
                : t('pages.generalConfig.appearance.blockedPrimary')}
            </Alert>
          )}
          <Typography variant="body2" color="text.secondary" sx={{ mt: 2 }}>
            {t('pages.generalConfig.appearance.hint')}
          </Typography>
        </form>
      </Paper>

      <AppearancePreview
        branding={branding}
        clubName={config.pageName || t('pages.generalConfig.fields.pageName.placeholder')}
        logo={config.logo}
      />
    </Box>
  );
}

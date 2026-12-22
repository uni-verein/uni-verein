import { useState } from 'react';
import { Alert, Box, Button, TextField } from '@mui/material';
import LockResetIcon from '@mui/icons-material/LockReset';
import { useTranslation } from 'react-i18next';
import { requestPasswordReset } from '../api';
import { AuthCardLayout } from '../components/AuthCardLayout';

const MAX_IDENTIFIER_LENGTH = 100;

export default function ForgotPasswordPage() {
  const { t } = useTranslation();
  const [identifier, setIdentifier] = useState('');
  const [error, setError] = useState('');
  const [sent, setSent] = useState(false);
  const [saving, setSaving] = useState(false);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!identifier.trim()) {
      setError(t('pages.forgotPassword.validation.identifierEmpty'));
      return;
    }

    setSaving(true);
    setError('');
    try {
      const response = await requestPasswordReset(identifier.trim());
      if (response.status === 429) {
        setError(t('pages.forgotPassword.errors.tooManyRequests'));
      } else if (!response.ok) {
        setError(t('pages.forgotPassword.errors.generic'));
      } else {
        setSent(true);
      }
    } catch {
      setError(t('pages.forgotPassword.errors.generic'));
    } finally {
      setSaving(false);
    }
  };

  return (
    <AuthCardLayout
      icon={<LockResetIcon fontSize="large" />}
      title={t('pages.forgotPassword.title')}
      hint={sent ? undefined : t('pages.forgotPassword.hint')}
    >
      {error && (
        <Alert severity="error" sx={{ width: '100%', mb: 1 }}>
          {error}
        </Alert>
      )}
      {sent ? (
        <Alert severity="success" sx={{ width: '100%', mt: 1 }}>
          {t('pages.forgotPassword.sent')}
        </Alert>
      ) : (
        <Box component="form" onSubmit={submit} sx={{ width: '100%' }}>
          <TextField
            margin="normal"
            required
            fullWidth
            autoFocus
            label={t('pages.forgotPassword.identifier')}
            autoComplete="username"
            value={identifier}
            onChange={(e) => setIdentifier(e.target.value)}
            slotProps={{ htmlInput: { maxLength: MAX_IDENTIFIER_LENGTH } }}
          />
          <Button
            type="submit"
            fullWidth
            variant="contained"
            size="large"
            disabled={saving}
            sx={{
              mt: 3,
              mb: 1,
              py: 1.5,
              borderRadius: 2,
              textTransform: 'none',
              fontSize: '1rem',
              fontWeight: 600,
            }}
          >
            {saving ? t('pages.forgotPassword.submitting') : t('pages.forgotPassword.submit')}
          </Button>
        </Box>
      )}
      <Button fullWidth href="/" sx={{ mt: 1, textTransform: 'none' }}>
        {t('pages.forgotPassword.backToLogin')}
      </Button>
    </AuthCardLayout>
  );
}

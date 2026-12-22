import { useState } from 'react';
import { Alert, Button } from '@mui/material';
import PasswordIcon from '@mui/icons-material/Password';
import { useTranslation } from 'react-i18next';
import { submitPasswordReset } from '../api';
import { AuthCardLayout } from '../components/AuthCardLayout';
import { NewPasswordForm } from '../components/NewPasswordForm';

export default function ResetPasswordPage() {
  const { t } = useTranslation();
  const [params] = useState(() => new URLSearchParams(window.location.search));
  const userId = params.get('user');
  const token = params.get('token');
  const [error, setError] = useState('');
  const [linkInvalid, setLinkInvalid] = useState(!userId || !token);
  const [done, setDone] = useState(false);
  const [saving, setSaving] = useState(false);

  const submit = async (password: string) => {
    if (!userId || !token) return;

    setSaving(true);
    setError('');
    try {
      const response = await submitPasswordReset(userId, token, password);
      if (response.status === 204) {
        setDone(true);
      } else if (response.status === 400) {
        setError(t('pages.accountLinks.errors.passwordRejected'));
      } else if (response.status === 422) {
        setLinkInvalid(true);
      } else if (response.status === 429) {
        setError(t('pages.accountLinks.errors.tooManyRequests'));
      } else {
        setError(t('pages.accountLinks.errors.generic'));
      }
    } catch {
      setError(t('pages.accountLinks.errors.generic'));
    } finally {
      setSaving(false);
    }
  };

  return (
    <AuthCardLayout
      icon={<PasswordIcon fontSize="large" />}
      title={t('pages.resetPassword.title')}
      hint={done || linkInvalid ? undefined : t('pages.resetPassword.hint')}
    >
      {error && (
        <Alert severity="error" sx={{ width: '100%', mb: 1 }}>
          {error}
        </Alert>
      )}
      {done ? (
        <Alert severity="success" sx={{ width: '100%', mt: 1 }}>
          {t('pages.resetPassword.done')}
        </Alert>
      ) : linkInvalid ? (
        <Alert severity="error" sx={{ width: '100%', mt: 1 }}>
          {t('pages.accountLinks.errors.linkInvalid')}
        </Alert>
      ) : (
        <NewPasswordForm
          submitLabel={t('pages.resetPassword.submit')}
          submittingLabel={t('pages.resetPassword.submitting')}
          saving={saving}
          onSubmit={submit}
          onInvalid={setError}
        />
      )}
      <Button fullWidth href="/" sx={{ mt: 1, textTransform: 'none' }}>
        {t('pages.forgotPassword.backToLogin')}
      </Button>
    </AuthCardLayout>
  );
}

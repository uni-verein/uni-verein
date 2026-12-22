import { useState } from 'react';
import { Alert, Button } from '@mui/material';
import MarkEmailReadIcon from '@mui/icons-material/MarkEmailRead';
import { useTranslation } from 'react-i18next';
import { login, submitInvitation } from '../api';
import { AuthCardLayout } from '../components/AuthCardLayout';
import { NewPasswordForm } from '../components/NewPasswordForm';

export default function AcceptInvitationPage() {
  const { t } = useTranslation();
  const [params] = useState(() => new URLSearchParams(window.location.search));
  const userId = params.get('user');
  const token = params.get('token');
  const [error, setError] = useState('');
  const [linkInvalid, setLinkInvalid] = useState(!userId || !token);
  const [done, setDone] = useState(false);
  const [saving, setSaving] = useState(false);

  const submit = async (password: string, chosenName: string) => {
    if (!userId || !token) return;

    setSaving(true);
    setError('');
    try {
      const response = await submitInvitation(userId, token, chosenName, password);
      if (response.status === 400) {
        setError(t('pages.accountLinks.errors.passwordRejected'));
        return;
      }
      if (response.status === 409) {
        setError(t('pages.accountLinks.errors.usernameTaken'));
        return;
      }
      if (response.status === 422) {
        setLinkInvalid(true);
        return;
      }
      if (response.status === 429) {
        setError(t('pages.accountLinks.errors.tooManyRequests'));
        return;
      }
      if (!response.ok) {
        setError(t('pages.accountLinks.errors.generic'));
        return;
      }

      const { username } = await response.json();
      const loginResponse = await login(username, password);
      if (loginResponse.ok) {
        const body: { requiresTwoFactor?: boolean } = await loginResponse.json();
        if (!body.requiresTwoFactor) {
          window.location.assign('/');
          return;
        }
      }
      setDone(true);
    } catch {
      setError(t('pages.accountLinks.errors.generic'));
    } finally {
      setSaving(false);
    }
  };

  return (
    <AuthCardLayout
      icon={<MarkEmailReadIcon fontSize="large" />}
      title={t('pages.acceptInvitation.title')}
      hint={done || linkInvalid ? undefined : t('pages.acceptInvitation.hint')}
    >
      {error && (
        <Alert severity="error" sx={{ width: '100%', mb: 1 }}>
          {error}
        </Alert>
      )}
      {done ? (
        <Alert severity="success" sx={{ width: '100%', mt: 1 }}>
          {t('pages.acceptInvitation.done')}
        </Alert>
      ) : linkInvalid ? (
        <Alert severity="error" sx={{ width: '100%', mt: 1 }}>
          {t('pages.acceptInvitation.linkInvalid')}
        </Alert>
      ) : (
        <NewPasswordForm
          submitLabel={t('pages.acceptInvitation.submit')}
          submittingLabel={t('pages.acceptInvitation.submitting')}
          saving={saving}
          askUsername
          onSubmit={submit}
          onInvalid={setError}
        />
      )}
      {(done || linkInvalid) && (
        <Button fullWidth href="/" sx={{ mt: 1, textTransform: 'none' }}>
          {t('pages.forgotPassword.backToLogin')}
        </Button>
      )}
    </AuthCardLayout>
  );
}

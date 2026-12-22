import { useState } from 'react';
import { Box, Button, TextField } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { PasswordField } from './PasswordField';
import { checkPassword, MAX_PASSWORD_LENGTH } from '../utils/passwordPolicy';

export function NewPasswordForm({
  submitLabel,
  submittingLabel,
  saving,
  onSubmit,
  onInvalid,
  askUsername = false,
}: {
  submitLabel: string;
  submittingLabel: string;
  saving: boolean;
  onSubmit: (password: string, username: string) => void;
  onInvalid: (message: string) => void;
  askUsername?: boolean;
}) {
  const { t } = useTranslation();
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');

  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    if (askUsername) {
      if (!username.trim()) return onInvalid(t('pages.accountLinks.validation.usernameEmpty'));
      if (username.trim().length > 50)
        return onInvalid(t('pages.accountLinks.validation.usernameTooLong'));
    }
    const issue = checkPassword(password);
    if (issue === 'tooShort') return onInvalid(t('pages.accountLinks.validation.passwordTooShort'));
    if (issue === 'tooLong') return onInvalid(t('pages.accountLinks.validation.passwordTooLong'));
    if (issue === 'complexity')
      return onInvalid(t('pages.accountLinks.validation.passwordComplexity'));
    if (password !== confirmPassword) return onInvalid(t('pages.accountLinks.validation.mismatch'));
    onSubmit(password, username.trim());
  };

  return (
    <Box component="form" onSubmit={submit} sx={{ width: '100%' }}>
      {askUsername && (
        <TextField
          margin="normal"
          required
          fullWidth
          autoFocus
          label={t('pages.accountLinks.username')}
          autoComplete="username"
          value={username}
          onChange={(e) => setUsername(e.target.value)}
          helperText={`${username.length}/50`}
          slotProps={{ htmlInput: { maxLength: 50 } }}
        />
      )}
      <PasswordField
        margin="normal"
        required
        fullWidth
        autoFocus={!askUsername}
        label={t('pages.accountLinks.password')}
        autoComplete="new-password"
        value={password}
        onChange={(e) => setPassword(e.target.value)}
        slotProps={{ htmlInput: { maxLength: MAX_PASSWORD_LENGTH } }}
      />
      <PasswordField
        margin="normal"
        required
        fullWidth
        label={t('pages.accountLinks.confirmPassword')}
        autoComplete="new-password"
        value={confirmPassword}
        onChange={(e) => setConfirmPassword(e.target.value)}
        slotProps={{ htmlInput: { maxLength: MAX_PASSWORD_LENGTH } }}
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
        {saving ? submittingLabel : submitLabel}
      </Button>
    </Box>
  );
}

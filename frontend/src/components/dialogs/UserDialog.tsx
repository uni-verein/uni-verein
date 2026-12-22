import { useEffect, useState } from 'react';
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControl,
  FormControlLabel,
  InputLabel,
  MenuItem,
  Select,
  Switch,
  TextField,
  useMediaQuery,
  useTheme,
} from '@mui/material';
import { api, fetchPasswordResetAvailable, inviteUser } from '../../api';
import { Role, User } from '../../types';
import { UUIDTypes } from 'uuid';
import { useSnackbar } from '../../hooks/useSnackbar';
import { useTranslation } from 'react-i18next';
import { PasswordField } from '../PasswordField';
import { checkPassword, MAX_PASSWORD_LENGTH } from '../../utils/passwordPolicy';

type FormErrors = {
  username?: string;
  email?: string;
  password?: string;
  currentPassword?: string;
};

export function UserDialog({
  user,
  currentUserId,
  accountView,
  onClose,
  onSaved,
  onError,
}: {
  user: User | null;
  currentUserId: UUIDTypes | undefined;
  accountView: boolean | undefined;
  onClose: () => void;
  onSaved: () => void;
  onError: (message: string) => void;
}) {
  const theme = useTheme();
  const isMobile = useMediaQuery(theme.breakpoints.down('sm'), { noSsr: true });
  const [formData, setFormData] = useState(
    user
      ? {
          username: user.username,
          email: user.email ?? '',
          password: '',
          currentPassword: '',
          role: user.role,
        }
      : { username: '', email: '', password: '', currentPassword: '', role: Role.USER },
  );
  const [errors, setErrors] = useState<FormErrors>({});
  const [mailAvailable, setMailAvailable] = useState(false);
  const [invite, setInvite] = useState(false);
  const isOwnAccount = !!user && (!!accountView || currentUserId === user.id);
  const emailChanged =
    !!user && formData.email.trim().toLowerCase() !== (user.email ?? '').trim().toLowerCase();
  const requiresCurrentPassword = isOwnAccount && (formData.password.length > 0 || emailChanged);
  const setUserCreateOrUpdate = useSnackbar();
  const { t } = useTranslation();
  const inviting = !user && invite;

  useEffect(() => {
    if (user) return;
    let cancelled = false;
    fetchPasswordResetAvailable()
      .then((available) => {
        if (!cancelled) setMailAvailable(available);
      })
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, [user]);

  const validate = () => {
    const newErrors: FormErrors = {};

    if (inviting) {
      // The invited user chooses the username when accepting the invitation.
    } else if (!formData.username.trim()) {
      newErrors.username = t('pages.userManagement.validation.usernameEmpty');
    } else if (formData.username.length > 50) {
      newErrors.username = t('pages.userManagement.validation.usernameTooLong');
    }

    if (inviting) {
      if (!formData.email.trim() || !/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(formData.email.trim())) {
        newErrors.email = t('pages.userManagement.validation.emailRequiredForInvitation');
      }
    } else if (!user && !formData.password) {
      newErrors.password = t('pages.userManagement.validation.passwordEmpty');
    } else if (formData.password.length > 0) {
      const passwordIssue = checkPassword(formData.password);
      if (passwordIssue === 'tooShort') {
        newErrors.password = t('pages.userManagement.validation.passwordTooShort');
      } else if (passwordIssue === 'tooLong') {
        newErrors.password = t('pages.userManagement.validation.passwordTooLong');
      } else if (passwordIssue === 'complexity') {
        newErrors.password = t('pages.userManagement.validation.passwordComplexity');
      }
    }

    if (requiresCurrentPassword && !formData.currentPassword) {
      newErrors.currentPassword = t('pages.userManagement.validation.currentPasswordEmpty');
    }

    if (formData.email.trim() && formData.email.length > 50) {
      newErrors.email = t('pages.userManagement.validation.emailTooLong');
    }

    setErrors(newErrors);
    return Object.keys(newErrors).length === 0;
  };

  const handleSave = async () => {
    if (!validate()) return;

    const { currentPassword, ...payload } = formData;

    try {
      if (user) {
        const response = await api(accountView ? `/users/account` : `/users/${user.id}`, {
          method: 'PATCH',
          body: JSON.stringify(requiresCurrentPassword ? { ...payload, currentPassword } : payload),
        });
        if (response === 409) {
          onError(t('pages.userManagement.apiError.updateDuplicate'));
          setUserCreateOrUpdate({
            status: 'error',
            message: t('pages.userManagement.snackbar.usernameDuplicate'),
          });
        } else {
          setUserCreateOrUpdate({
            status: 'success',
            message: t('pages.userManagement.snackbar.updateSuccess'),
          });
        }
      } else if (inviting) {
        const response = await inviteUser({
          email: formData.email.trim(),
          role: formData.role,
        });
        if (response.status === 409) {
          onError(t('pages.userManagement.apiError.inviteDuplicate'));
          setUserCreateOrUpdate({
            status: 'error',
            message: t('pages.userManagement.snackbar.emailDuplicate'),
          });
        }
        if (response.status === 422) {
          onError(t('pages.userManagement.apiError.invitationUnavailable'));
        }
        if (!response.ok) throw new Error('API Error');
        const created: User = await response.json();
        setUserCreateOrUpdate({
          status: created.invitation?.mailSent ? 'success' : 'error',
          message: created.invitation?.mailSent
            ? t('pages.userManagement.snackbar.invitationSent')
            : t('pages.userManagement.snackbar.invitationMailFailed'),
        });
      } else {
        const response = await api('/users', { method: 'POST', body: JSON.stringify(payload) });
        if (response === 409) {
          onError(t('pages.userManagement.apiError.createDuplicate'));
          setUserCreateOrUpdate({
            status: 'error',
            message: t('pages.userManagement.snackbar.usernameDuplicate'),
          });
        } else {
          setUserCreateOrUpdate({
            status: 'success',
            message: t('pages.userManagement.snackbar.createSuccess'),
          });
        }
      }
      onSaved();
    } catch (err) {
      // With a new password on the account path, the backend rejects a wrong current password
      // (400) or blocks after too many failed attempts (403).
      if (requiresCurrentPassword && err instanceof Error) {
        setErrors({
          ...errors,
          currentPassword: t('pages.userManagement.validation.currentPasswordWrong'),
        });
        setUserCreateOrUpdate({
          status: 'error',
          message: t('pages.userManagement.validation.currentPasswordWrong'),
        });
        return;
      }
      onError(t('pages.userManagement.apiError.saveFailed'));
      setUserCreateOrUpdate({
        status: 'error',
        message: t('pages.userManagement.snackbar.saveFailed'),
      });
    }
  };

  return (
    <Dialog open onClose={onClose} fullWidth={!isMobile} fullScreen={isMobile} maxWidth="xs">
      <DialogTitle>
        {user
          ? t('pages.userManagement.dialog.titleEdit')
          : t('pages.userManagement.dialog.titleCreate')}
      </DialogTitle>
      <DialogContent sx={{ display: 'flex', flexDirection: 'column', gap: 2, pt: 1 }}>
        {!inviting && (
          <TextField
            sx={{ mt: 1 }}
            label={t('pages.userManagement.dialog.fields.username')}
            fullWidth
            value={formData.username}
            onChange={(e) => {
              setFormData({ ...formData, username: e.target.value });
              if (errors.username !== undefined) setErrors({ ...errors, username: undefined });
            }}
            error={!!errors.username}
            helperText={errors.username ?? `${formData.username.length}/50`}
            slotProps={{ htmlInput: { maxLength: 50 } }}
          />
        )}
        {!user && mailAvailable && (
          <FormControlLabel
            control={<Switch checked={invite} onChange={(e) => setInvite(e.target.checked)} />}
            label={t('pages.userManagement.dialog.fields.inviteByMail')}
          />
        )}
        {inviting && <Alert severity="info">{t('pages.userManagement.dialog.inviteHint')}</Alert>}
        {!inviting && (
          <PasswordField
            label={
              user
                ? t('pages.userManagement.dialog.fields.passwordEdit')
                : t('pages.userManagement.dialog.fields.passwordCreate')
            }
            fullWidth
            value={formData.password}
            autoComplete={'new-password'}
            onChange={(e) => {
              setFormData({ ...formData, password: e.target.value });
              if (errors.password !== undefined) setErrors({ ...errors, password: undefined });
            }}
            error={!!errors.password}
            helperText={errors.password ?? `${formData.password.length}/${MAX_PASSWORD_LENGTH}`}
            slotProps={{ htmlInput: { maxLength: MAX_PASSWORD_LENGTH } }}
          />
        )}
        {isOwnAccount && (
          <PasswordField
            label={t('pages.userManagement.dialog.fields.currentPassword')}
            fullWidth
            required={requiresCurrentPassword}
            value={formData.currentPassword}
            autoComplete="current-password"
            onChange={(e) => {
              setFormData({ ...formData, currentPassword: e.target.value });
              if (errors.currentPassword !== undefined)
                setErrors({ ...errors, currentPassword: undefined });
            }}
            error={!!errors.currentPassword}
            helperText={
              errors.currentPassword ?? t('pages.userManagement.dialog.fields.currentPasswordHint')
            }
            slotProps={{ htmlInput: { maxLength: 50 } }}
          />
        )}
        <TextField
          sx={{ mt: 1 }}
          label={t('pages.userManagement.dialog.fields.email')}
          fullWidth
          value={formData.email}
          onChange={(e) => {
            setFormData({ ...formData, email: e.target.value });
            if (errors.email !== undefined) setErrors({ ...errors, email: undefined });
          }}
          error={!!errors.email}
          helperText={errors.email ?? `${formData.email !== null ? formData.email.length : 0}/50`}
          slotProps={{ htmlInput: { maxLength: 50 } }}
        />
        {!accountView && (
          <FormControl fullWidth>
            <InputLabel>{t('pages.userManagement.dialog.fields.role')}</InputLabel>
            <Select
              value={formData.role}
              label={t('pages.userManagement.dialog.fields.role')}
              onChange={(e) => setFormData({ ...formData, role: e.target.value as Role })}
              disabled={currentUserId === user?.id}
            >
              <MenuItem value={Role.USER}>{t('pages.userManagement.dialog.roles.user')}</MenuItem>
              <MenuItem value={Role.ADMIN}>{t('pages.userManagement.dialog.roles.admin')}</MenuItem>
              <MenuItem value={Role.FINANCIAL_MANAGER}>
                {t('pages.userManagement.dialog.roles.financialManager')}
              </MenuItem>
            </Select>
          </FormControl>
        )}
      </DialogContent>
      <DialogActions sx={{ p: 3 }}>
        <Button onClick={onClose}>{t('pages.userManagement.buttons.cancel')}</Button>
        <Button variant="contained" onClick={handleSave}>
          {t('pages.userManagement.buttons.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

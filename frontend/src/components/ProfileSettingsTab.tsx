import React, { useCallback, useEffect, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  ButtonProps,
  Chip,
  IconButton,
  Paper,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Tooltip,
  Typography,
  useMediaQuery,
  useTheme,
} from '@mui/material';
import DeleteIcon from '@mui/icons-material/Delete';
import EditIcon from '@mui/icons-material/Edit';
import LockResetIcon from '@mui/icons-material/LockReset';
import PersonAddIcon from '@mui/icons-material/PersonAdd';
import ForwardToInboxIcon from '@mui/icons-material/ForwardToInbox';
import CancelScheduleSendIcon from '@mui/icons-material/CancelScheduleSend';
import { api, resendInvitation, revokeInvitation } from '../api';
import { Role, User, UserManagementProps } from '../types';
import { UUIDTypes } from 'uuid';
import { ConfirmDialog } from './dialogs/ConfirmDialog';
import { useConfirm } from '../hooks/useConfirm';
import { useSnackbar } from '../hooks/useSnackbar';
import { useTranslation } from 'react-i18next';
import { MobileListCard } from './MobileListCard';
import { UserDialog } from './dialogs/UserDialog';

export function ProfileSettingsTab({
  userId,
  accountView,
}: Pick<UserManagementProps, 'userId' | 'accountView'>) {
  const theme = useTheme();
  const isMobile = useMediaQuery(theme.breakpoints.down('sm'), { noSsr: true });
  const { open, confirm, handleClose } = useConfirm();
  const [confirmDialog, setConfirmDialog] = useState<{
    message: string;
    buttonText: string;
    confirmColor: ButtonProps['color'];
  }>({ message: '', buttonText: '', confirmColor: 'error' });
  const [users, setUsers] = useState<User[]>([]);
  const [openDialog, setOpenDialog] = useState(false);
  const [editUser, setEditUser] = useState<User | null>(null);
  const [apiError, setApiError] = useState<string | null>(null);
  const setUserCreateOrUpdate = useSnackbar();
  const { t } = useTranslation();

  const loadUsers = useCallback(async () => {
    try {
      const data = await api(`${accountView ? `/users/account` : '/users'}`);
      if (!accountView) {
        setUsers(data.items);
      } else {
        setUsers([data]);
      }
    } catch {
      setApiError(t('pages.userManagement.apiError.loadFailed'));
    }
  }, [accountView, t]);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect
    loadUsers().catch();
  }, [loadUsers]);

  const handleOpen = (user: User | null = null) => {
    setApiError(null);
    setUserCreateOrUpdate({ status: null, message: '' });
    setEditUser(user);
    setOpenDialog(true);
  };

  const handleDelete = async (id: UUIDTypes) => {
    setConfirmDialog({
      message: t('pages.userManagement.confirm.deleteMessage'),
      buttonText: t('pages.userManagement.confirm.deleteButton'),
      confirmColor: 'error',
    });
    const confirmed = await confirm();
    if (confirmed) {
      try {
        await api(`/users/${id}`, { method: 'DELETE' });
        setUserCreateOrUpdate({
          status: 'success',
          message: t('pages.userManagement.snackbar.deleteSuccess'),
        });
        await loadUsers();
      } catch {
        setApiError(t('pages.userManagement.apiError.deleteFailed'));
        setUserCreateOrUpdate({
          status: 'error',
          message: t('pages.userManagement.snackbar.deleteFailed'),
        });
      }
    }
  };

  const handleResetTwoFactor = async (id: UUIDTypes) => {
    setConfirmDialog({
      message: t('pages.userManagement.confirm.resetTwoFactorMessage'),
      buttonText: t('pages.userManagement.confirm.resetTwoFactorButton'),
      confirmColor: 'error',
    });
    const confirmed = await confirm();
    if (!confirmed) return;

    try {
      await api(`/users/${id}/2fa`, { method: 'DELETE' });
      setUserCreateOrUpdate({
        status: 'success',
        message: t('pages.userManagement.snackbar.resetTwoFactorSuccess'),
      });
      await loadUsers();
    } catch {
      setUserCreateOrUpdate({
        status: 'error',
        message: t('pages.userManagement.snackbar.resetTwoFactorFailed'),
      });
    }
  };

  const handleResendInvitation = async (id: UUIDTypes) => {
    try {
      const response = await resendInvitation(id.toString());
      if (!response.ok) throw new Error('API Error');
      const updated: User = await response.json();
      setUserCreateOrUpdate({
        status: updated.invitation?.mailSent ? 'success' : 'error',
        message: updated.invitation?.mailSent
          ? t('pages.userManagement.snackbar.invitationSent')
          : t('pages.userManagement.snackbar.invitationMailFailed'),
      });
      await loadUsers();
    } catch {
      setUserCreateOrUpdate({
        status: 'error',
        message: t('pages.userManagement.snackbar.invitationResendFailed'),
      });
    }
  };

  const handleRevokeInvitation = async (id: UUIDTypes) => {
    setConfirmDialog({
      message: t('pages.userManagement.confirm.revokeInvitationMessage'),
      buttonText: t('pages.userManagement.confirm.revokeInvitationButton'),
      confirmColor: 'error',
    });
    const confirmed = await confirm();
    if (!confirmed) return;

    try {
      const response = await revokeInvitation(id.toString());
      if (!response.ok) throw new Error('API Error');
      setUserCreateOrUpdate({
        status: 'success',
        message: t('pages.userManagement.snackbar.invitationRevoked'),
      });
      await loadUsers();
    } catch {
      setUserCreateOrUpdate({
        status: 'error',
        message: t('pages.userManagement.snackbar.invitationRevokeFailed'),
      });
    }
  };

  const invitationLabel = (u: User) =>
    u.invitation ? t(`pages.userManagement.invitation.${u.invitation.status}`) : null;

  const canResetTwoFactor = (u: User) => !accountView && !!u.twoFactorEnabled && u.id !== userId;

  const getRoleTranslation = (role: Role): string => {
    switch (role) {
      case Role.ADMIN:
        return t('pages.userManagement.dialog.roles.admin');
      case Role.USER:
        return t('pages.userManagement.dialog.roles.user');
      case Role.FINANCIAL_MANAGER:
        return t('pages.userManagement.dialog.roles.financialManager');
      default:
        return '';
    }
  };

  return (
    <Box>
      <ConfirmDialog
        open={open}
        message={confirmDialog.message}
        buttonText={confirmDialog.buttonText}
        onClose={handleClose}
        confirmColor={confirmDialog.confirmColor}
      />

      {!accountView && (
        <Box sx={{ display: 'flex', justifyContent: 'flex-end', mb: 2 }}>
          <Button variant="contained" startIcon={<PersonAddIcon />} onClick={() => handleOpen()}>
            {t('pages.userManagement.buttons.newUser')}
          </Button>
        </Box>
      )}

      {apiError && (
        <Alert severity="error" onClose={() => setApiError(null)} sx={{ mb: 2 }}>
          {apiError}
        </Alert>
      )}

      {isMobile ? (
        <Box>
          {users.map((u) => (
            <MobileListCard
              key={u.id.toString()}
              primary={
                <Box sx={{ display: 'flex', justifyContent: 'space-between', width: '100%' }}>
                  <Typography sx={{ fontWeight: 600 }}>
                    {u.invitation ? u.email : u.username}
                  </Typography>
                  <Chip
                    label={getRoleTranslation(u.role)}
                    color={u.role === Role.ADMIN ? 'secondary' : 'default'}
                    size="small"
                  />
                </Box>
              }
              secondaryRows={[
                { label: t('pages.userManagement.table.email'), value: u.email },
                ...(u.invitation
                  ? [
                      {
                        label: t('pages.userManagement.table.status'),
                        value: invitationLabel(u) ?? '',
                      },
                    ]
                  : []),
              ]}
              actions={
                <>
                  <Tooltip title={t('pages.userManagement.tooltip.edit')}>
                    <IconButton onClick={() => handleOpen(u)} color="primary" size="small">
                      <EditIcon fontSize="small" />
                    </IconButton>
                  </Tooltip>
                  {!accountView && u.invitation && (
                    <>
                      <Tooltip title={t('pages.userManagement.tooltip.resendInvitation')}>
                        <IconButton
                          onClick={() => handleResendInvitation(u.id)}
                          color="primary"
                          size="small"
                        >
                          <ForwardToInboxIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                      <Tooltip title={t('pages.userManagement.tooltip.revokeInvitation')}>
                        <IconButton
                          onClick={() => handleRevokeInvitation(u.id)}
                          color="warning"
                          size="small"
                        >
                          <CancelScheduleSendIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    </>
                  )}
                  {canResetTwoFactor(u) && (
                    <Tooltip title={t('pages.userManagement.tooltip.resetTwoFactor')}>
                      <IconButton
                        onClick={() => handleResetTwoFactor(u.id)}
                        color="warning"
                        size="small"
                      >
                        <LockResetIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  )}
                  {!accountView && !u.invitation && (
                    <Tooltip title={t('pages.userManagement.tooltip.delete')}>
                      <IconButton onClick={() => handleDelete(u.id)} color="error" size="small">
                        <DeleteIcon fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  )}
                </>
              }
            />
          ))}
        </Box>
      ) : (
        <TableContainer component={Paper} variant="outlined" sx={{ borderRadius: 2 }}>
          <Table>
            <TableHead sx={{ bgcolor: 'action.hover' }}>
              <TableRow>
                <TableCell sx={{ fontWeight: 700 }}>
                  {t('pages.userManagement.table.username')}
                </TableCell>
                <TableCell sx={{ fontWeight: 700 }}>
                  {t('pages.userManagement.table.email')}
                </TableCell>
                <TableCell sx={{ fontWeight: 700 }}>
                  {t('pages.userManagement.table.role')}
                </TableCell>
                <TableCell align="right" sx={{ fontWeight: 700 }}>
                  {t('pages.userManagement.table.actions')}
                </TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {users.map((u) => (
                <TableRow key={u.id.toString()} hover>
                  <TableCell>{u.invitation ? '' : u.username}</TableCell>
                  <TableCell>{u.email}</TableCell>
                  <TableCell>
                    <Chip
                      label={getRoleTranslation(u.role)}
                      color={u.role === Role.ADMIN ? 'secondary' : 'default'}
                      size="small"
                    />
                    {u.invitation && (
                      <Chip
                        label={invitationLabel(u)}
                        color={u.invitation.status === 'EXPIRED' ? 'error' : 'info'}
                        size="small"
                        variant="outlined"
                        sx={{ ml: 1 }}
                      />
                    )}
                  </TableCell>
                  <TableCell align="right">
                    <Tooltip title={t('pages.userManagement.tooltip.edit')}>
                      <IconButton onClick={() => handleOpen(u)} color="primary">
                        <EditIcon />
                      </IconButton>
                    </Tooltip>
                    {!accountView && u.invitation && (
                      <>
                        <Tooltip title={t('pages.userManagement.tooltip.resendInvitation')}>
                          <IconButton onClick={() => handleResendInvitation(u.id)} color="primary">
                            <ForwardToInboxIcon />
                          </IconButton>
                        </Tooltip>
                        <Tooltip title={t('pages.userManagement.tooltip.revokeInvitation')}>
                          <IconButton onClick={() => handleRevokeInvitation(u.id)} color="warning">
                            <CancelScheduleSendIcon />
                          </IconButton>
                        </Tooltip>
                      </>
                    )}
                    {canResetTwoFactor(u) && (
                      <Tooltip title={t('pages.userManagement.tooltip.resetTwoFactor')}>
                        <IconButton onClick={() => handleResetTwoFactor(u.id)} color="warning">
                          <LockResetIcon />
                        </IconButton>
                      </Tooltip>
                    )}
                    {!accountView && !u.invitation && (
                      <Tooltip title={t('pages.userManagement.tooltip.delete')}>
                        <IconButton onClick={() => handleDelete(u.id)} color="error">
                          <DeleteIcon />
                        </IconButton>
                      </Tooltip>
                    )}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}

      {openDialog && (
        <UserDialog
          user={editUser}
          currentUserId={userId}
          accountView={accountView}
          onClose={() => setOpenDialog(false)}
          onSaved={() => {
            setOpenDialog(false);
            loadUsers();
          }}
          onError={setApiError}
        />
      )}
    </Box>
  );
}

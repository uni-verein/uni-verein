const API = '/api';

const CSRF_HEADERS = { 'X-UV-CSRF': '1' };

export type Session = {
  id: string;
  name: string;
  role: string;
};

export async function apiFile(path: string, options: RequestInit = {}) {
  return await fetch(`${API}${path}`, {
    ...options,
    credentials: 'same-origin',
    headers: {
      ...CSRF_HEADERS,
      ...(options.headers || {}),
    },
  });
}

export async function api(path: string, options: RequestInit = {}) {
  const res = await fetch(`${API}${path}`, {
    ...options,
    credentials: 'same-origin',
    headers: {
      'Content-Type': 'application/json',
      ...CSRF_HEADERS,
      ...(options.headers || {}),
    },
  });

  if (!res.ok && res.status === 400) throw new Error('Bad Request');

  if (!res.ok && res.status !== 409 && res.status !== 429) throw new Error('API Error');
  if (!res.ok) return res.status;

  if (res.status === 204) return;

  if (res.status === 207) {
    return { status: 207, message: (await res.json()).message };
  }

  const contentType = res.headers.get('content-type');
  if (!contentType || !contentType.includes('application/json')) {
    return null;
  }

  const text = await res.text();
  return text ? JSON.parse(text) : null;
}

export async function fetchSession(): Promise<Session | null> {
  const res = await fetch(`${API}/auth/me`, { credentials: 'same-origin' });
  if (res.status === 401) return null;
  if (!res.ok) throw new Error('Session check failed');
  return await res.json();
}

export async function fetchSetupStatus(): Promise<boolean> {
  const res = await fetch(`${API}/setup/status`, { credentials: 'same-origin' });
  if (!res.ok) throw new Error('Setup status check failed');
  return (await res.json()).needsSetup === true;
}

export async function submitSetup(
  token: string,
  username: string,
  email: string,
  password: string,
) {
  return await fetch(`${API}/setup`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ token, username, email, password }),
  });
}

export async function logout() {
  await fetch(`${API}/auth/logout`, {
    method: 'POST',
    credentials: 'same-origin',
    headers: CSRF_HEADERS,
  });
}

export async function login(username: string, password: string) {
  return await fetch(`${API}/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ username, password }),
  });
}

export async function loginTwoFactor(challenge: string, code: string) {
  return await fetch(`${API}/auth/login/2fa`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ challenge, code }),
  });
}

export async function fetchPasswordResetAvailable(): Promise<boolean> {
  const res = await fetch(`${API}/auth/password-reset/status`, { credentials: 'same-origin' });
  if (!res.ok) return false;
  return (await res.json()).available === true;
}

export async function requestPasswordReset(identifier: string) {
  return await fetch(`${API}/auth/forgot-password`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ identifier }),
  });
}

export async function submitPasswordReset(userId: string, token: string, password: string) {
  return await fetch(`${API}/auth/reset-password`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ userId, token, password }),
  });
}

export async function submitInvitation(
  userId: string,
  token: string,
  username: string,
  password: string,
) {
  return await fetch(`${API}/auth/invitation/accept`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ userId, token, username, password }),
  });
}

export async function inviteUser(payload: { email: string; role: string }) {
  return await apiFile('/users', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ ...payload, invite: true }),
  });
}

export async function resendInvitation(userId: string) {
  return await apiFile(`/users/${userId}/invitation/resend`, { method: 'POST' });
}

export async function revokeInvitation(userId: string) {
  return await apiFile(`/users/${userId}/invitation`, { method: 'DELETE' });
}

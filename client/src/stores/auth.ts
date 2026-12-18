import { reactive } from "vue";

export interface AuthSession {
  accessToken: string;
  username: string;
  nickname?: string;
  email?: string;
  expires: number;
  roles: string[];
  permissions: string[];
}

interface AuthState {
  username: string;
  nickname: string;
  email: string;
  expires: number;
  roles: string[];
  permissions: string[];
}

const ACCESS_TOKEN_KEY = "access_token";
const USER_INFO_KEY = "user-info";

export const authStore = reactive<AuthState>({
  username: "",
  nickname: "",
  email: "",
  expires: 0,
  roles: [],
  permissions: []
});

export function setAuthSession(session: AuthSession) {
  sessionStorage.setItem(ACCESS_TOKEN_KEY, session.accessToken);
  sessionStorage.setItem(
    USER_INFO_KEY,
    JSON.stringify({
      username: session.username,
      nickname: session.nickname || "",
      email: session.email || "",
      expires: session.expires,
      roles: session.roles || [],
      permissions: session.permissions || []
    })
  );

  authStore.username = session.username;
  authStore.nickname = session.nickname || "";
  authStore.email = session.email || "";
  authStore.expires = session.expires;
  authStore.roles = session.roles || [];
  authStore.permissions = session.permissions || [];
}

export function restoreAuthSession(): boolean {
  const token = sessionStorage.getItem(ACCESS_TOKEN_KEY);
  const raw = sessionStorage.getItem(USER_INFO_KEY);
  if (!token || !raw) {
    return false;
  }

  try {
    const parsed = JSON.parse(raw);
    const expires = Number(parsed.expires || 0);
    if (expires <= Date.now()) {
      clearAuthSession();
      return false;
    }
    authStore.username = parsed.username || "";
    authStore.nickname = parsed.nickname || "";
    authStore.email = parsed.email || "";
    authStore.expires = expires;
    authStore.roles = Array.isArray(parsed.roles) ? parsed.roles : [];
    authStore.permissions = Array.isArray(parsed.permissions)
      ? parsed.permissions
      : [];
    return true;
  } catch {
    clearAuthSession();
    return false;
  }
}

export function clearAuthSession() {
  sessionStorage.removeItem(ACCESS_TOKEN_KEY);
  sessionStorage.removeItem(USER_INFO_KEY);
  authStore.username = "";
  authStore.nickname = "";
  authStore.email = "";
  authStore.expires = 0;
  authStore.roles = [];
  authStore.permissions = [];
}

export function getAccessToken(): string {
  return sessionStorage.getItem(ACCESS_TOKEN_KEY) || "";
}

export function hasPerms(value: string | string[]): boolean {
  if (!value) return false;
  if (!authStore.permissions || authStore.permissions.length === 0) {
    restoreAuthSession();
  }
  const perms = authStore.permissions || [];
  if (perms.includes("*:*:*")) return true;
  if (typeof value === "string") {
    return perms.includes(value);
  }
  return value.every(item => perms.includes(item));
}

import {
  authStore,
  clearAuthSession,
  getAccessToken,
  hasPerms,
  restoreAuthSession
} from "@/stores/auth";

export interface TokenData {
  accessToken: string;
  expires: number;
  username: string;
  roles: string[];
  permissions: string[];
}

export async function getToken(): Promise<TokenData | null> {
  const token = getAccessToken();
  if (!token) return null;
  if (!authStore.username) {
    restoreAuthSession();
  }
  return {
    accessToken: token,
    expires: authStore.expires,
    username: authStore.username,
    roles: authStore.roles,
    permissions: authStore.permissions
  };
}

export function removeToken() {
  clearAuthSession();
}

export function formatToken(token: string): string {
  return `Bearer ${token}`;
}

export { hasPerms };

import type { SessionAuthService, User } from "@eappflow/ui-shell";
import { api, type UserProfileDto } from "./api";

function mapUser(profile: UserProfileDto): User {
  return {
    id: profile.id,
    login: profile.username,
    firstName: profile.name,
    lastName: "",
    email: profile.email,
    permissions: profile.permissions,
  };
}

export const authService: SessionAuthService = {
  mode: "session",

  async login(request) {
    await api.login(request.login, request.password);
  },

  async logout() {
    await api.logout();
  },

  async getCurrentUser() {
    const profile = await api.getMe();
    return mapUser(profile);
  },

  async requestPasswordReset() {
    throw new Error(
      "Reset hasła nie jest wspierany. Zmień hasło w panelu albo wyczyść AdminPasswordHash w bazie (patrz README).",
    );
  },

  async confirmPasswordReset() {
    throw new Error("Reset hasła nie jest wspierany w trybie pojedynczego konta homelab.");
  },

  async changePassword(request) {
    await api.changePassword(request.currentPassword, request.newPassword);
  },

  async linkMicrosoftAccount() {
    throw new Error("Logowanie Microsoft SSO nie jest włączone.");
  },
};

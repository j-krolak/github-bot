import type { UserPreferences, UserPreferencesService } from "@eappflow/ui-shell";
import { api } from "./api";

export const userPreferencesService: UserPreferencesService = {
  async get(): Promise<UserPreferences> {
    try {
      return (await api.getPreferences()) as UserPreferences;
    } catch {
      return {};
    }
  },

  async save(preferences: UserPreferences): Promise<void> {
    try {
      await api.savePreferences(preferences as Record<string, unknown>);
    } catch {
      // Ignore transient preference save failures
    }
  },
};

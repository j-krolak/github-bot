export interface UserProfileDto {
  id: string;
  username: string;
  name: string;
  email: string;
  permissions: string[];
}

export interface RepositoryDto {
  id: number;
  owner: string;
  name: string;
  fullName: string;
  discordChannelId: string;
  isEnabled: boolean;
  ignoreDrafts: boolean;
  hasCustomToken: boolean;
  lastPolledAt: string | null;
  lastError: string | null;
  createdAt: string;
  openPrCount: number;
}

export interface UpsertRepositoryRequest {
  owner: string;
  name: string;
  discordChannelId: string;
  isEnabled: boolean;
  ignoreDrafts: boolean;
  customGitHubToken?: string | null;
  clearCustomToken?: boolean;
}

export interface UserMappingDto {
  id: number;
  gitHubUsername: string;
  discordUserId: string;
  displayName: string | null;
  createdAt: string;
}

export interface DiscordMemberDto {
  id: string;
  username: string;
  displayName: string;
  guildName: string;
  avatarUrl: string;
}

export interface UpsertUserMappingRequest {
  gitHubUsername: string;
  discordUserId: string;
  displayName?: string | null;
}

export interface TrackedPullRequestDto {
  id: number;
  repositoryId: number;
  repositoryFullName: string;
  prNumber: number;
  title: string;
  htmlUrl: string;
  authorLogin: string;
  headBranch: string;
  baseBranch: string;
  isDraft: boolean;
  state: string;
  statusBadge: string;
  requestedReviewers: string[];
  reviewerStates: Record<string, string>;
  discordChannelId: string;
  discordMessageId: string | null;
  discordThreadId: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface BotSettingsDto {
  pollIntervalSeconds: number;
  openThreadOnComments: boolean;
  openThreadOnReviews: boolean;
  notifyNewReviewersInThread: boolean;
  hasGitHubToken: boolean;
  hasDiscordToken: boolean;
  gitHubTokenSource: TokenSource;
  discordTokenSource: TokenSource;
  updatedAt: string;
}

/** Where the effective token comes from: saved in the panel, .env, or missing. */
export type TokenSource = "db" | "env" | null;
export type TokenKind = "github" | "discord";

export interface UpdateBotSettingsRequest {
  pollIntervalSeconds: number;
  openThreadOnComments: boolean;
  openThreadOnReviews: boolean;
  notifyNewReviewersInThread: boolean;
}

export interface SyncLogDto {
  id: number;
  timestamp: string;
  level: string;
  repositoryFullName: string | null;
  message: string;
}

export interface DashboardDto {
  totalRepositories: number;
  enabledRepositories: number;
  openPullRequests: number;
  awaitingReviewCount: number;
  mergedPullRequests: number;
  userMappingsCount: number;
  hasGitHubToken: boolean;
  hasDiscordToken: boolean;
  isSyncing: boolean;
  lastSyncStartedAt: string | null;
  lastSyncCompletedAt: string | null;
  lastSyncError: string | null;
  pollIntervalSeconds: number;
  recentLogs: SyncLogDto[];
}

export interface RepoTestResponse {
  gitHub: {
    success: boolean;
    message: string;
    defaultBranch?: string;
    openPullRequestCount?: number;
  };
  discord: {
    success: boolean;
    message: string;
  };
}

export interface SyncSummaryDto {
  repositoriesChecked: number;
  pullRequestsPosted: number;
  pullRequestsUpdated: number;
  threadNotificationsSent: number;
  errors: number;
}

export class ApiError extends Error {
  status: number;

  constructor(message: string, status: number) {
    super(message);
    this.status = status;
  }
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(path, {
    credentials: "include",
    headers: {
      "Content-Type": "application/json",
      ...(init?.headers ?? {}),
    },
    ...init,
  });

  if (!response.ok) {
    let message = `HTTP ${response.status}`;
    try {
      const data = await response.json();
      if (data?.message) {
        message = data.message;
      }
    } catch {
      // keep fallback message
    }
    throw new ApiError(message, response.status);
  }

  if (response.status === 204) {
    return undefined as T;
  }

  const text = await response.text();
  if (!text) {
    return undefined as T;
  }

  return JSON.parse(text) as T;
}

export const api = {
  // Auth
  login: (username: string, password: string) =>
    request<UserProfileDto>("/api/auth/login", {
      method: "POST",
      body: JSON.stringify({ username, password }),
    }),
  logout: () => request<void>("/api/auth/logout", { method: "POST" }),
  getMe: () => request<UserProfileDto>("/api/auth/me"),
  changePassword: (currentPassword: string, newPassword: string) =>
    request<void>("/api/auth/change-password", {
      method: "POST",
      body: JSON.stringify({ currentPassword, newPassword }),
    }),
  getPreferences: () => request<Record<string, unknown>>("/api/me/preferences"),
  savePreferences: (prefs: Record<string, unknown>) =>
    request<void>("/api/me/preferences", {
      method: "PUT",
      body: JSON.stringify(prefs),
    }),

  // Dashboard & System
  getDashboard: () => request<DashboardDto>("/api/dashboard"),
  triggerSync: () => request<{ triggered: boolean }>("/api/sync", { method: "POST" }),
  getSettings: () => request<BotSettingsDto>("/api/settings"),
  updateSettings: (payload: UpdateBotSettingsRequest) =>
    request<BotSettingsDto>("/api/settings", {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  updateToken: (kind: TokenKind, token: string | null) =>
    request<{ message: string; settings: BotSettingsDto }>(`/api/settings/tokens/${kind}`, {
      method: "PUT",
      body: JSON.stringify({ token }),
    }),
  testDiscordChannel: (channelId: string, sendTestMessage = true) =>
    request<{ success: boolean; message: string }>("/api/discord/test", {
      method: "POST",
      body: JSON.stringify({ channelId, sendTestMessage }),
    }),

  // Repositories
  getRepositories: () => request<RepositoryDto[]>("/api/repositories"),
  createRepository: (payload: UpsertRepositoryRequest) =>
    request<RepositoryDto>("/api/repositories", {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  updateRepository: (id: number, payload: UpsertRepositoryRequest) =>
    request<RepositoryDto>(`/api/repositories/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  deleteRepository: (id: number) =>
    request<void>(`/api/repositories/${id}`, { method: "DELETE" }),
  testRepository: (id: number) =>
    request<RepoTestResponse>(`/api/repositories/${id}/test`, { method: "POST" }),
  syncRepository: (id: number) =>
    request<SyncSummaryDto>(`/api/repositories/${id}/sync`, { method: "POST" }),

  // User mappings
  getUsers: () => request<UserMappingDto[]>("/api/users"),
  getGitHubSuggestions: () => request<string[]>("/api/users/github-suggestions"),
  getDiscordSuggestions: () => request<DiscordMemberDto[]>("/api/users/discord-suggestions"),
  createUser: (payload: UpsertUserMappingRequest) =>
    request<UserMappingDto>("/api/users", {
      method: "POST",
      body: JSON.stringify(payload),
    }),
  updateUser: (id: number, payload: UpsertUserMappingRequest) =>
    request<UserMappingDto>(`/api/users/${id}`, {
      method: "PUT",
      body: JSON.stringify(payload),
    }),
  deleteUser: (id: number) =>
    request<void>(`/api/users/${id}`, { method: "DELETE" }),

  // Pull Requests
  getPullRequests: (repositoryId?: number | null, state?: string | null) => {
    const params = new URLSearchParams();
    if (repositoryId) params.set("repositoryId", String(repositoryId));
    if (state) params.set("state", state);
    const qs = params.toString();
    return request<TrackedPullRequestDto[]>(`/api/pull-requests${qs ? `?${qs}` : ""}`);
  },
  refreshPullRequest: (id: number) =>
    request<{ refreshed: boolean }>(`/api/pull-requests/${id}/refresh`, { method: "POST" }),
  deletePullRequest: (id: number) =>
    request<void>(`/api/pull-requests/${id}`, { method: "DELETE" }),
};

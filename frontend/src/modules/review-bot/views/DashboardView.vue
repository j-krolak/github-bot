<template>
  <div class="flex flex-col gap-5 p-4">
    <div
      v-if="dashboard && (!dashboard.hasGitHubToken || !dashboard.hasDiscordToken)"
      class="flex flex-col gap-2"
    >
      <Message
        v-if="!dashboard.hasGitHubToken"
        severity="warn"
        icon="pi pi-exclamation-triangle"
        :closable="false"
      >
        {{
          t(
            "dashboard.missingGithubToken",
            "GitHub token is missing (set it in Settings) — private repositories will be inaccessible and public repos have low rate limits.",
            "Brak tokena GitHub (ustaw go w Ustawieniach) – prywatne repozytoria będą niedostępne, a publiczne mają niski limit zapytań.",
          )
        }}
      </Message>
      <Message
        v-if="!dashboard.hasDiscordToken"
        severity="error"
        icon="pi pi-times-circle"
        :closable="false"
      >
        {{
          t(
            "dashboard.missingDiscordToken",
            "Discord bot token is missing (set it in Settings) — the bot cannot send messages or open threads on Discord.",
            "Brak tokena bota Discord (ustaw go w Ustawieniach) – bot nie wyśle wiadomości ani nie utworzy wątków na Discordzie.",
          )
        }}
      </Message>
    </div>

    <Toolbar style="background: transparent; border: 0; padding: 0">
      <template #start>
        <div class="flex flex-col gap-0.5">
          <span class="text-2xl font-bold">{{
            t("dashboard.title", "Dashboard", "Dashboard")
          }}</span>
          <span class="text-sm text-muted-color">
            {{
              t(
                "dashboard.subtitle",
                "Pull Request monitoring status (GitHub polling + Discord notifications)",
                "Status monitorowania Pull Requestów (polling GitHub + powiadomienia Discord)",
              )
            }}
          </span>
        </div>
      </template>
      <template #end>
        <div class="flex items-center gap-2">
          <Button
            :label="t('common.refresh', 'Refresh', 'Odśwież')"
            icon="pi pi-refresh"
            severity="secondary"
            outlined
            :loading="loading"
            @click="loadDashboard"
          />
          <Button
            :label="t('dashboard.syncNow', 'Sync now', 'Synchronizuj teraz')"
            icon="pi pi-sync"
            :loading="syncing || dashboard?.isSyncing"
            @click="triggerSync"
          />
        </div>
      </template>
    </Toolbar>

    <div v-if="!dashboard && loading" class="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-5">
      <Card v-for="n in 5" :key="n">
        <template #content>
          <Skeleton width="60%" height="1rem" class="mb-3" />
          <Skeleton width="40%" height="2rem" class="mb-2" />
          <Skeleton width="80%" height="0.8rem" />
        </template>
      </Card>
    </div>

    <div v-else-if="dashboard" class="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-5">
      <Card>
        <template #title>
          <div
            class="flex items-center justify-between text-sm font-semibold text-surface-700 dark:text-surface-200"
          >
            <span>{{ t("dashboard.kpi.repos", "Repositories", "Repozytoria") }}</span>
            <i class="pi pi-github text-base text-surface-500 dark:text-surface-300" />
          </div>
        </template>
        <template #content>
          <div class="flex items-baseline gap-1.5">
            <span class="text-3xl font-bold">{{ dashboard.enabledRepositories }}</span>
            <Badge :value="`/ ${dashboard.totalRepositories}`" severity="secondary" />
          </div>
          <Message severity="secondary" size="small" variant="simple" class="mt-1">
            {{ t("dashboard.kpi.reposHint", "Active for polling", "Aktywne do pollingu") }}
          </Message>
        </template>
      </Card>

      <Card>
        <template #title>
          <div
            class="flex items-center justify-between text-sm font-semibold text-surface-700 dark:text-surface-200"
          >
            <span>{{ t("dashboard.kpi.openPrs", "Open PRs", "Otwarte PR") }}</span>
            <i class="pi pi-code text-base text-blue-500 dark:text-blue-400" />
          </div>
        </template>
        <template #content>
          <div class="text-3xl font-bold text-blue-500 dark:text-blue-400">
            {{ dashboard.openPullRequests }}
          </div>
          <Message severity="secondary" size="small" variant="simple" class="mt-1">
            {{ t("dashboard.kpi.openPrsHint", "Currently tracked", "Śledzone obecnie") }}
          </Message>
        </template>
      </Card>

      <Card>
        <template #title>
          <div
            class="flex items-center justify-between text-sm font-semibold text-surface-700 dark:text-surface-200"
          >
            <span>{{
              t("dashboard.kpi.awaitingReview", "Awaiting Review", "Czeka na review")
            }}</span>
            <i class="pi pi-clock text-base text-amber-500 dark:text-amber-400" />
          </div>
        </template>
        <template #content>
          <div class="text-3xl font-bold text-amber-500 dark:text-amber-400">
            {{ dashboard.awaitingReviewCount }}
          </div>
          <Message severity="secondary" size="small" variant="simple" class="mt-1">
            {{
              t(
                "dashboard.kpi.awaitingReviewHint",
                "With assigned reviewers",
                "Z przypisanym reviewerem",
              )
            }}
          </Message>
        </template>
      </Card>

      <Card>
        <template #title>
          <div
            class="flex items-center justify-between text-sm font-semibold text-surface-700 dark:text-surface-200"
          >
            <span>{{ t("dashboard.kpi.merged", "Merged", "Zmergowane") }}</span>
            <i class="pi pi-check-circle text-base text-purple-500 dark:text-purple-400" />
          </div>
        </template>
        <template #content>
          <div class="text-3xl font-bold text-purple-500 dark:text-purple-400">
            {{ dashboard.mergedPullRequests }}
          </div>
          <Message severity="secondary" size="small" variant="simple" class="mt-1">
            {{ t("dashboard.kpi.mergedHint", "Updated on Discord", "Zaktualizowane na Discord") }}
          </Message>
        </template>
      </Card>

      <Card>
        <template #title>
          <div
            class="flex items-center justify-between text-sm font-semibold text-surface-700 dark:text-surface-200"
          >
            <span>{{ t("dashboard.kpi.users", "Users", "Użytkownicy") }}</span>
            <i class="pi pi-users text-base text-surface-500 dark:text-surface-300" />
          </div>
        </template>
        <template #content>
          <div class="text-3xl font-bold">{{ dashboard.userMappingsCount }}</div>
          <Message severity="secondary" size="small" variant="simple" class="mt-1">
            {{
              t("dashboard.kpi.usersHint", "GitHub ↔ Discord mappings", "Mapowań GitHub ↔ Discord")
            }}
          </Message>
        </template>
      </Card>
    </div>

    <Panel v-if="dashboard" toggleable>
      <template #header>
        <div class="flex items-center gap-3">
          <i class="pi pi-server text-primary" />
          <span class="font-semibold">{{
            t("dashboard.worker.title", "Background Service", "Background Service")
          }}</span>
          <Tag
            :value="
              dashboard.isSyncing
                ? t('dashboard.worker.syncing', 'Syncing...', 'Synchronizacja w toku...')
                : t('dashboard.worker.active', 'Active', 'Aktywny')
            "
            :icon="dashboard.isSyncing ? 'pi pi-spin pi-spinner' : 'pi pi-check'"
            :severity="dashboard.isSyncing ? 'info' : 'success'"
          />
        </div>
      </template>

      <div class="flex flex-wrap items-center gap-x-8 gap-y-4 text-sm">
        <div class="flex flex-col gap-1.5">
          <span class="text-xs font-medium text-muted-color">
            {{ t("dashboard.worker.interval", "Poll interval", "Interwał sprawdzania") }}
          </span>
          <Chip
            :label="
              t('dashboard.worker.everySeconds', 'every {seconds} s', 'co {seconds} s', {
                seconds: dashboard.pollIntervalSeconds,
              })
            "
            icon="pi pi-clock"
            class="w-fit"
          />
        </div>
        <div class="flex flex-col gap-1.5">
          <span class="text-xs font-medium text-muted-color">
            {{ t("dashboard.worker.lastSync", "Last sync", "Ostatnia synchronizacja") }}
          </span>
          <Chip
            :label="formatDate(dashboard.lastSyncCompletedAt)"
            icon="pi pi-history"
            class="w-fit"
          />
        </div>
        <div class="flex flex-col gap-1.5">
          <span class="text-xs font-medium text-muted-color">
            {{ t("dashboard.worker.networkMode", "Network mode", "Tryb sieciowy") }}
          </span>
          <Chip
            :label="
              t(
                'dashboard.worker.outboundPolling',
                'Outbound Polling (works behind NAT / Tailscale)',
                'Outbound Polling (działa za NAT / Tailscale)',
              )
            "
            icon="pi pi-shield"
            class="w-fit"
          />
        </div>
      </div>

      <Message
        v-if="dashboard.lastSyncError"
        severity="error"
        icon="pi pi-exclamation-circle"
        class="mt-4"
        :closable="false"
      >
        {{
          t(
            "dashboard.worker.lastError",
            "Last worker error: {error}",
            "Ostatni błąd workera: {error}",
            {
              error: dashboard.lastSyncError,
            },
          )
        }}
      </Message>
    </Panel>

    <Panel
      :header="
        t('dashboard.logs.title', 'Recent Events (Sync Log)', 'Ostatnie zdarzenia (Sync Log)')
      "
    >
      <DataTable
        :value="dashboard?.recentLogs ?? []"
        stripedRows
        size="small"
        :loading="loading"
        paginator
        :rows="10"
        :rowsPerPageOptions="[10, 25]"
      >
        <template #empty>
          <Message severity="secondary" variant="simple">
            {{ t("dashboard.logs.empty", "No sync events yet.", "Brak zdarzeń synchronizacji.") }}
          </Message>
        </template>
        <Column
          field="timestamp"
          :header="t('dashboard.logs.time', 'Time', 'Czas')"
          style="width: 190px"
        >
          <template #body="{ data }">{{ formatDate(data.timestamp) }}</template>
        </Column>
        <Column
          field="level"
          :header="t('dashboard.logs.level', 'Level', 'Poziom')"
          style="width: 110px"
        >
          <template #body="{ data }">
            <Tag
              :value="data.level"
              :severity="
                data.level === 'Error' ? 'danger' : data.level === 'Warning' ? 'warn' : 'info'
              "
            />
          </template>
        </Column>
        <Column
          field="repositoryFullName"
          :header="t('dashboard.logs.repo', 'Repository', 'Repozytorium')"
          style="width: 220px"
        >
          <template #body="{ data }">
            <Tag
              v-if="data.repositoryFullName"
              :value="data.repositoryFullName"
              severity="secondary"
            />
            <span v-else>—</span>
          </template>
        </Column>
        <Column field="message" :header="t('dashboard.logs.message', 'Message', 'Wiadomość')" />
      </DataTable>
    </Panel>
  </div>
</template>

<script setup lang="ts">
import { onMounted, onUnmounted, ref } from "vue";
import { usePageTitle } from "@eappflow/ui-shell";
import Toolbar from "primevue/toolbar";
import Button from "primevue/button";
import Card from "primevue/card";
import Panel from "primevue/panel";
import DataTable from "primevue/datatable";
import Column from "primevue/column";
import Tag from "primevue/tag";
import Badge from "primevue/badge";
import Chip from "primevue/chip";
import Skeleton from "primevue/skeleton";
import Message from "primevue/message";
import { useToast } from "primevue/usetoast";
import { api, type DashboardDto } from "../../../services/api";
import { useScopedI18n } from "../composables/i18n";

const { t, locale } = useScopedI18n();
usePageTitle(() => t("dashboard.title", "Dashboard", "Dashboard"));

const toast = useToast();
const dashboard = ref<DashboardDto | null>(null);
const loading = ref(false);
const syncing = ref(false);
let pollHandle: ReturnType<typeof setInterval> | null = null;

function formatDate(value: string | null): string {
  if (!value) {
    return t("dashboard.worker.neverRun", "Not run yet", "Jeszcze nie uruchomiono");
  }
  return new Date(value).toLocaleString(locale.value === "en" ? "en-US" : "pl-PL");
}

async function loadDashboard() {
  loading.value = true;
  try {
    dashboard.value = await api.getDashboard();
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("common.error", "Error", "Błąd"),
      detail:
        err instanceof Error
          ? err.message
          : t(
              "dashboard.loadError",
              "Failed to load dashboard data.",
              "Nie udało się pobrać danych.",
            ),
      life: 4000,
    });
  } finally {
    loading.value = false;
  }
}

async function triggerSync() {
  syncing.value = true;
  try {
    await api.triggerSync();
    toast.add({
      severity: "info",
      summary: t("dashboard.syncStarted", "Sync triggered", "Synchronizacja uruchomiona"),
      detail: t(
        "dashboard.syncStartedDetail",
        "Background service is now checking all active repositories.",
        "Background service właśnie sprawdza wszystkie aktywne repozytoria.",
      ),
      life: 3000,
    });
    setTimeout(loadDashboard, 1500);
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("dashboard.syncError", "Sync error", "Błąd synchronizacji"),
      detail:
        err instanceof Error
          ? err.message
          : t(
              "dashboard.syncErrorDetail",
              "Failed to trigger sync.",
              "Nie udało się uruchomić synchronizacji.",
            ),
      life: 4000,
    });
  } finally {
    syncing.value = false;
  }
}

onMounted(() => {
  loadDashboard();
  pollHandle = setInterval(loadDashboard, 15000);
});

onUnmounted(() => {
  if (pollHandle) clearInterval(pollHandle);
});
</script>

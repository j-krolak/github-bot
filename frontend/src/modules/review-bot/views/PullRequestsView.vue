<template>
  <div class="flex flex-col gap-5 p-4">
    <Toolbar style="background: transparent; border: 0; padding: 0">
      <template #start>
        <div class="flex flex-col gap-0.5">
          <span class="text-2xl font-bold">
            {{ t("prs.title", "Tracked Pull Requests", "Śledzone Pull Requesty") }}
          </span>
          <span class="text-sm text-muted-color">
            {{
              t(
                "prs.subtitle",
                "Overview of PR statuses, assigned reviewers, and linked Discord threads",
                "Podgląd statusów PR-ów, przypisanych reviewerów i powiązanych wątków na Discordzie",
              )
            }}
          </span>
        </div>
      </template>
      <template #end>
        <div class="flex flex-wrap items-center gap-2">
          <Select
            v-model="selectedRepoId"
            :options="repoOptions"
            optionLabel="label"
            optionValue="value"
            :placeholder="t('prs.filter.allRepos', 'All repositories', 'Wszystkie repozytoria')"
            class="min-w-56"
            @change="loadPullRequests"
          />
          <Select
            v-model="selectedState"
            :options="stateOptions"
            optionLabel="label"
            optionValue="value"
            :placeholder="t('prs.filter.allStates', 'All statuses', 'Wszystkie statusy')"
            class="min-w-48"
            @change="loadPullRequests"
          />
          <Button
            :label="t('common.refresh', 'Refresh', 'Odśwież')"
            icon="pi pi-refresh"
            severity="secondary"
            outlined
            :loading="loading"
            @click="loadPullRequests"
          />
        </div>
      </template>
    </Toolbar>

    <Card>
      <template #content>
        <DataTable
          :value="filteredPullRequests"
          :loading="loading"
          stripedRows
          paginator
          :rows="15"
          :rowsPerPageOptions="[15, 30, 50]"
        >
          <template #header>
            <div class="flex justify-end">
              <IconField>
                <InputIcon class="pi pi-search" />
                <InputText
                  v-model="search"
                  :placeholder="t('common.search', 'Search...', 'Szukaj...')"
                />
              </IconField>
            </div>
          </template>
          <template #empty>
            <Message severity="secondary" variant="simple">
              {{
                t(
                  "prs.empty",
                  "No tracked Pull Requests match the selected filters.",
                  "Brak śledzonych Pull Requestów dla wybranych filtrów.",
                )
              }}
            </Message>
          </template>
          <Column header="PR">
            <template #body="{ data }">
              <div class="flex items-center gap-3">
                <Avatar
                  :image="githubAvatarUrl(data.authorLogin)"
                  shape="circle"
                  v-tooltip.top="`@${data.authorLogin}`"
                />
                <div class="flex min-w-0 flex-col gap-0.5">
                  <a
                    :href="data.htmlUrl"
                    target="_blank"
                    rel="noopener noreferrer"
                    class="truncate font-semibold hover:underline"
                  >
                    {{ data.title }}
                    <span class="font-normal text-muted-color">#{{ data.prNumber }}</span>
                  </a>
                  <span class="truncate text-xs text-muted-color">
                    {{ data.repositoryFullName }} · @{{ data.authorLogin }} ·
                    <span class="font-mono">{{ data.headBranch }} → {{ data.baseBranch }}</span>
                  </span>
                </div>
              </div>
            </template>
          </Column>
          <Column :header="t('prs.col.status', 'Status', 'Status')" style="width: 160px">
            <template #body="{ data }">
              <Tag
                :value="translateBadge(data.statusBadge)"
                :severity="badgeSeverity(data.statusBadge)"
                rounded
              />
            </template>
          </Column>
          <Column :header="t('prs.col.reviewers', 'Reviewers', 'Reviewerzy')">
            <template #body="{ data }">
              <div v-if="reviewers(data).length" class="flex flex-col gap-1.5">
                <div
                  v-for="r in reviewers(data)"
                  :key="r.login"
                  class="flex items-center gap-2 text-sm"
                >
                  <Avatar v-if="r.isBot" icon="pi pi-microchip-ai" shape="circle" size="small" />
                  <Avatar v-else :image="githubAvatarUrl(r.login)" shape="circle" size="small" />
                  <span class="max-w-48 truncate">{{ r.name }}</span>
                  <i :class="reviewIcon(r.state)" v-tooltip.top="reviewLabel(r.state)" />
                </div>
              </div>
              <span v-else class="text-sm text-muted-color">{{
                t("prs.none", "None", "Brak")
              }}</span>
            </template>
          </Column>
          <Column header="Discord" style="width: 110px">
            <template #body="{ data }">
              <div class="flex items-center gap-3 text-lg">
                <i
                  class="pi pi-discord"
                  :class="data.discordMessageId ? 'text-primary' : 'text-muted-color opacity-40'"
                  v-tooltip.top="
                    data.discordMessageId
                      ? t('prs.discord.sent', 'Message posted', 'Wiadomość wysłana')
                      : t('prs.discord.none', 'No message', 'Brak wiadomości')
                  "
                />
                <i
                  class="pi pi-comments"
                  :class="data.discordThreadId ? 'text-primary' : 'text-muted-color opacity-40'"
                  v-tooltip.top="
                    data.discordThreadId
                      ? t('prs.discord.threadActive', 'Thread open', 'Wątek otwarty')
                      : t('prs.discord.noThread', 'No thread yet', 'Brak wątku')
                  "
                />
              </div>
            </template>
          </Column>
          <Column
            field="updatedAt"
            :header="t('prs.col.updated', 'Updated', 'Aktualizacja')"
            style="width: 140px"
            sortable
          >
            <template #body="{ data }">
              <span class="text-sm text-muted-color" v-tooltip.top="formatDate(data.updatedAt)">
                {{ relativeTime(data.updatedAt) }}
              </span>
            </template>
          </Column>
          <Column :header="t('common.actions', 'Actions', 'Akcje')" style="width: 120px">
            <template #body="{ data }">
              <div class="flex gap-1">
                <Button
                  icon="pi pi-sync"
                  v-tooltip.top="
                    t('prs.action.refresh', 'Refresh from GitHub', 'Odśwież z GitHuba')
                  "
                  severity="info"
                  text
                  rounded
                  :loading="busyId === data.id"
                  @click="refreshPr(data)"
                />
                <Button
                  icon="pi pi-trash"
                  v-tooltip.top="t('common.delete', 'Delete', 'Usuń')"
                  severity="danger"
                  text
                  rounded
                  @click="deletePr(data)"
                />
              </div>
            </template>
          </Column>
        </DataTable>
      </template>
    </Card>
  </div>
</template>

<script setup lang="ts">
import { computed, onMounted, ref, unref } from "vue";
import { usePageTitle } from "@eappflow/ui-shell";
import Toolbar from "primevue/toolbar";
import Button from "primevue/button";
import Card from "primevue/card";
import DataTable from "primevue/datatable";
import Column from "primevue/column";
import Tag from "primevue/tag";
import Avatar from "primevue/avatar";
import Select from "primevue/select";
import IconField from "primevue/iconfield";
import InputIcon from "primevue/inputicon";
import InputText from "primevue/inputtext";
import Message from "primevue/message";
import Tooltip from "primevue/tooltip";
import { useToast } from "primevue/usetoast";
import { api, type RepositoryDto, type TrackedPullRequestDto } from "../../../services/api";
import { useScopedI18n } from "../composables/i18n";

const vTooltip = Tooltip;

const { t, locale } = useScopedI18n();
usePageTitle(() => t("prs.pageTitle", "Pull Requests", "Pull Requesty"));

const toast = useToast();
const pullRequests = ref<TrackedPullRequestDto[]>([]);
const repositories = ref<RepositoryDto[]>([]);
const search = ref("");
const loading = ref(false);
const busyId = ref<number | null>(null);
const selectedRepoId = ref<number | null>(null);
const selectedState = ref<string | null>(null);

const filteredPullRequests = computed(() => {
  const q = search.value.trim().toLowerCase();
  if (!q) return pullRequests.value;
  return pullRequests.value.filter(
    (p) =>
      p.title.toLowerCase().includes(q) ||
      p.repositoryFullName.toLowerCase().includes(q) ||
      p.authorLogin.toLowerCase().includes(q) ||
      String(p.prNumber).includes(q),
  );
});

const repoOptions = computed(() => [
  { label: t("prs.filter.allRepos", "All repositories", "Wszystkie repozytoria"), value: null },
  ...repositories.value.map((r) => ({ label: r.fullName, value: r.id })),
]);

const stateOptions = computed(() => [
  { label: t("prs.filter.allStates", "All statuses", "Wszystkie statusy"), value: null },
  { label: t("prs.state.open", "Open", "Otwarte"), value: "Open" },
  { label: t("prs.state.merged", "Merged", "Zmergowane"), value: "Merged" },
  { label: t("prs.state.closed", "Closed", "Zamknięte"), value: "Closed" },
]);

function translateBadge(badge: string): string {
  switch (badge) {
    case "Approved":
      return t("prs.badge.approved", "Approved", "Zatwierdzone");
    case "Changes Requested":
      return t("prs.badge.changesRequested", "Changes Requested", "Wymaga zmian");
    case "Awaiting Review":
      return t("prs.badge.awaitingReview", "Awaiting Review", "Czeka na review");
    case "Merged":
      return t("prs.badge.merged", "Merged", "Zmergowane");
    case "Closed":
      return t("prs.badge.closed", "Closed", "Zamknięte");
    case "Draft":
      return t("prs.badge.draft", "Draft", "Szkic (Draft)");
    default:
      return t("prs.badge.open", "Open", "Otwarte");
  }
}

function badgeSeverity(
  badge: string,
): "success" | "info" | "warn" | "danger" | "secondary" | "contrast" {
  switch (badge) {
    case "Approved":
      return "success";
    case "Changes Requested":
      return "danger";
    case "Awaiting Review":
      return "warn";
    case "Merged":
      return "contrast";
    case "Closed":
    case "Draft":
      return "secondary";
    default:
      return "info";
  }
}

// Requested (still pending) reviewers first, then everyone who already reviewed
function reviewers(pr: TrackedPullRequestDto) {
  const pending = new Set(pr.requestedReviewers.map((r) => r.toLowerCase()));
  const all = [
    ...pr.requestedReviewers.map((login) => ({ login, state: "PENDING" })),
    ...Object.entries(pr.reviewerStates)
      .filter(([login]) => !pending.has(login.toLowerCase()))
      .map(([login, state]) => ({ login, state })),
  ];
  return all.map((r) => ({
    ...r,
    isBot: r.login.endsWith("[bot]"),
    name: r.login.replace(/\[bot\]$/, ""),
  }));
}

function githubAvatarUrl(login: string) {
  return `https://github.com/${encodeURIComponent(login)}.png?size=64`;
}

function reviewIcon(state: string): string {
  switch (state.toUpperCase()) {
    case "PENDING":
      return "pi pi-clock text-amber-500";
    case "APPROVED":
      return "pi pi-check-circle text-green-500";
    case "CHANGES_REQUESTED":
      return "pi pi-times-circle text-red-500";
    case "COMMENTED":
      return "pi pi-comment text-sky-500";
    default:
      return "pi pi-minus-circle text-muted-color";
  }
}

function reviewLabel(state: string): string {
  switch (state.toUpperCase()) {
    case "PENDING":
      return t("prs.review.pending", "Review requested", "Czeka na review");
    case "APPROVED":
      return t("prs.review.approved", "Approved", "Zatwierdził(a)");
    case "CHANGES_REQUESTED":
      return t("prs.review.changes", "Requested changes", "Poprosił(a) o zmiany");
    case "COMMENTED":
      return t("prs.review.commented", "Commented", "Skomentował(a)");
    default:
      return state;
  }
}

const dateLocale = computed(() => (unref(locale) === "en" ? "en-US" : "pl-PL"));

function formatDate(iso: string) {
  return new Date(iso).toLocaleString(dateLocale.value);
}

function relativeTime(iso: string) {
  const rtf = new Intl.RelativeTimeFormat(dateLocale.value, { numeric: "auto" });
  const diffSeconds = (new Date(iso).getTime() - Date.now()) / 1000;
  const units: [Intl.RelativeTimeFormatUnit, number][] = [
    ["day", 86400],
    ["hour", 3600],
    ["minute", 60],
  ];
  for (const [unit, seconds] of units) {
    if (Math.abs(diffSeconds) >= seconds)
      return rtf.format(Math.round(diffSeconds / seconds), unit);
  }
  return rtf.format(Math.round(diffSeconds), "second");
}

async function loadPullRequests() {
  loading.value = true;
  try {
    pullRequests.value = await api.getPullRequests(selectedRepoId.value, selectedState.value);
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("common.error", "Error", "Błąd"),
      detail:
        err instanceof Error
          ? err.message
          : t(
              "prs.toast.loadError",
              "Failed to load Pull Requests.",
              "Nie udało się pobrać listy PR-ów.",
            ),
      life: 4000,
    });
  } finally {
    loading.value = false;
  }
}

async function refreshPr(pr: TrackedPullRequestDto) {
  busyId.value = pr.id;
  try {
    await api.refreshPullRequest(pr.id);
    toast.add({
      severity: "success",
      summary: t("prs.toast.refreshed", "PR refreshed", "Odświeżono PR"),
      detail: t(
        "prs.toast.refreshedDetail",
        "Updated PR #{number} from GitHub and Discord.",
        "Zaktualizowano status PR #{number} z GitHuba i na Discordzie.",
        { number: pr.prNumber },
      ),
      life: 3000,
    });
    await loadPullRequests();
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("prs.toast.refreshError", "Refresh failed", "Błąd odświeżania"),
      detail:
        err instanceof Error
          ? err.message
          : t(
              "prs.toast.refreshErrorDetail",
              "Failed to refresh PR.",
              "Nie udało się odświeżyć PR-a.",
            ),
      life: 4000,
    });
  } finally {
    busyId.value = null;
  }
}

async function deletePr(pr: TrackedPullRequestDto) {
  try {
    await api.deletePullRequest(pr.id);
    toast.add({
      severity: "info",
      summary: t("prs.toast.untracked", "Removed from tracking", "Usunięto ze śledzenia"),
      detail: t(
        "prs.toast.untrackedDetail",
        "PR #{number} was removed from the local database.",
        "PR #{number} został usunięty z lokalnej bazy.",
        { number: pr.prNumber },
      ),
      life: 3000,
    });
    await loadPullRequests();
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("common.error", "Error", "Błąd"),
      detail:
        err instanceof Error
          ? err.message
          : t("prs.toast.deleteError", "Failed to delete entry.", "Nie udało się usunąć wpisu."),
      life: 4000,
    });
  }
}

onMounted(async () => {
  try {
    repositories.value = await api.getRepositories();
  } catch {
    // ignore
  }
  await loadPullRequests();
});
</script>

<template>
  <div class="flex flex-col gap-5 p-4">
    <Toolbar style="background: transparent; border: 0; padding: 0">
      <template #start>
        <div class="flex flex-col gap-0.5">
          <span class="text-2xl font-bold">
            {{ t("repos.title", "GitHub Repositories", "Repozytoria GitHub") }}
          </span>
          <span class="text-sm text-muted-color">
            {{
              t(
                "repos.subtitle",
                "Connect any number of repositories and assign each to a Discord channel",
                "Podpinaj dowolną liczbę repozytoriów i przypisuj im docelowy kanał Discord",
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
            @click="loadRepos"
          />
          <Button
            :label="t('repos.addButton', 'Add repository', 'Dodaj repozytorium')"
            icon="pi pi-plus"
            @click="openCreateDialog"
          />
        </div>
      </template>
    </Toolbar>

    <Card>
      <template #content>
        <DataTable
          :value="filteredRepositories"
          :loading="loading"
          stripedRows
          paginator
          :rows="10"
          :rowsPerPageOptions="[10, 25, 50]"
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
                  "repos.empty",
                  "No repositories connected yet. Click 'Add repository' to start monitoring PRs.",
                  "Brak podpiętych repozytoriów. Kliknij „Dodaj repozytorium”, aby zacząć monitorować PR-y.",
                )
              }}
            </Message>
          </template>
          <Column
            field="fullName"
            :header="t('repos.col.repository', 'Repository', 'Repozytorium')"
            sortable
          >
            <template #body="{ data }">
              <div class="flex flex-col gap-1">
                <Button
                  as="a"
                  :href="`https://github.com/${data.fullName}`"
                  target="_blank"
                  rel="noopener noreferrer"
                  :label="data.fullName"
                  icon="pi pi-github"
                  link
                  size="small"
                  class="w-fit px-0 py-0 font-mono"
                />
                <Message v-if="data.lastError" severity="error" size="small" variant="simple">
                  {{
                    t("repos.errorPrefix", "Error: {error}", "Błąd: {error}", {
                      error: data.lastError,
                    })
                  }}
                </Message>
              </div>
            </template>
          </Column>
          <Column
            field="discordChannelId"
            :header="t('repos.col.channel', 'Discord Channel (ID)', 'Kanał Discord (ID)')"
          >
            <template #body="{ data }">
              <Chip :label="data.discordChannelId" icon="pi pi-hashtag" class="font-mono text-xs" />
            </template>
          </Column>
          <Column
            field="isEnabled"
            :header="t('repos.col.status', 'Status', 'Status')"
            style="width: 120px"
            sortable
          >
            <template #body="{ data }">
              <Tag
                :value="
                  data.isEnabled
                    ? t('repos.status.active', 'Active', 'Aktywne')
                    : t('repos.status.paused', 'Paused', 'Wstrzymane')
                "
                :severity="data.isEnabled ? 'success' : 'secondary'"
              />
            </template>
          </Column>
          <Column
            field="ignoreDrafts"
            :header="t('repos.col.drafts', 'Drafts', 'Drafty')"
            style="width: 130px"
          >
            <template #body="{ data }">
              <Tag
                :value="
                  data.ignoreDrafts
                    ? t('repos.drafts.ignored', 'Ignored', 'Ignorowane')
                    : t('repos.drafts.notify', 'Notify', 'Powiadamiaj')
                "
                severity="info"
              />
            </template>
          </Column>
          <Column
            field="openPrCount"
            :header="t('repos.col.openPrs', 'Open PRs', 'Otwarte PR')"
            style="width: 110px"
            sortable
          >
            <template #body="{ data }">
              <Badge
                :value="data.openPrCount"
                :severity="data.openPrCount > 0 ? 'warn' : 'secondary'"
              />
            </template>
          </Column>
          <Column
            field="lastPolledAt"
            :header="t('repos.col.lastPoll', 'Last poll', 'Ostatni poll')"
            style="width: 170px"
          >
            <template #body="{ data }">
              <span class="text-xs">
                {{
                  data.lastPolledAt
                    ? new Date(data.lastPolledAt).toLocaleString(
                        locale === "en" ? "en-US" : "pl-PL",
                      )
                    : "—"
                }}
              </span>
            </template>
          </Column>
          <Column :header="t('common.actions', 'Actions', 'Akcje')" style="width: 210px">
            <template #body="{ data }">
              <div class="flex gap-1">
                <Button
                  icon="pi pi-check-circle"
                  v-tooltip.top="t('repos.action.test', 'Test connection', 'Testuj połączenie')"
                  severity="info"
                  text
                  rounded
                  :loading="busyId === data.id"
                  @click="testRepo(data)"
                />
                <Button
                  icon="pi pi-sync"
                  v-tooltip.top="t('repos.action.sync', 'Sync now', 'Synchronizuj teraz')"
                  severity="success"
                  text
                  rounded
                  :loading="busyId === data.id"
                  @click="syncRepo(data)"
                />
                <Button
                  icon="pi pi-pencil"
                  v-tooltip.top="t('common.edit', 'Edit', 'Edytuj')"
                  severity="secondary"
                  text
                  rounded
                  @click="openEditDialog(data)"
                />
                <Button
                  icon="pi pi-trash"
                  v-tooltip.top="t('common.delete', 'Delete', 'Usuń')"
                  severity="danger"
                  text
                  rounded
                  @click="confirmDelete(data)"
                />
              </div>
            </template>
          </Column>
        </DataTable>
      </template>
    </Card>

    <Dialog
      v-model:visible="dialogVisible"
      :header="
        editingId
          ? t('repos.dialog.editTitle', 'Edit repository', 'Edytuj repozytorium')
          : t('repos.dialog.addTitle', 'Add repository', 'Dodaj repozytorium')
      "
      modal
      class="w-full max-w-lg"
    >
      <Fluid class="flex flex-col gap-4 pt-2">
        <div class="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <IftaLabel>
            <InputText
              id="owner"
              v-model="form.owner"
              :placeholder="t('repos.form.ownerPlaceholder', 'e.g. eappflow', 'np. eappflow')"
            />
            <label for="owner">
              {{ t("repos.form.owner", "Owner / Organization", "Właściciel / Organizacja") }}
            </label>
          </IftaLabel>
          <IftaLabel>
            <InputText
              id="repoName"
              v-model="form.name"
              :placeholder="t('repos.form.namePlaceholder', 'e.g. ui-shell', 'np. ui-shell')"
            />
            <label for="repoName">
              {{ t("repos.form.name", "Repository name", "Nazwa repozytorium") }}
            </label>
          </IftaLabel>
        </div>

        <div class="flex flex-col gap-1">
          <InputGroup>
            <InputGroupAddon>
              <i class="pi pi-hashtag" />
            </InputGroupAddon>
            <IftaLabel>
              <InputText
                id="channelId"
                v-model="form.discordChannelId"
                :placeholder="
                  t(
                    'repos.form.channelPlaceholder',
                    'e.g. 1234567890123456789',
                    'np. 1234567890123456789',
                  )
                "
              />
              <label for="channelId">
                {{ t("repos.form.channelId", "Discord Channel ID", "Discord Channel ID") }}
              </label>
            </IftaLabel>
          </InputGroup>
          <Message severity="secondary" size="small" variant="simple">
            {{
              t(
                "repos.form.channelHint",
                "Right-click a Discord channel (with Developer Mode enabled) → Copy Channel ID.",
                "Kliknij PPM na kanał na Discordzie (z trybem dewelopera) → Kopiuj ID kanału.",
              )
            }}
          </Message>
        </div>

        <div class="flex flex-col gap-2">
          <IftaLabel>
            <Password
              inputId="customToken"
              v-model="form.customGitHubToken"
              :feedback="false"
              toggleMask
              :placeholder="
                editingHasCustomToken
                  ? t(
                      'repos.form.tokenSaved',
                      'Saved (leave blank to keep)',
                      'Zapisany (zostaw puste, aby zachować)',
                    )
                  : t(
                      'repos.form.tokenEnvFallback',
                      'Leave blank to use GITHUB_TOKEN from ENV',
                      'Zostaw puste, aby użyć GITHUB_TOKEN z ENV',
                    )
              "
            />
            <label for="customToken">
              {{
                t(
                  "repos.form.customToken",
                  "Custom GitHub Token (optional)",
                  "Własny GitHub Token (opcjonalnie)",
                )
              }}
            </label>
          </IftaLabel>
          <div v-if="editingHasCustomToken" class="flex items-center gap-2">
            <Checkbox v-model="form.clearCustomToken" inputId="clearToken" binary />
            <label for="clearToken" class="text-xs text-surface-500">
              {{
                t(
                  "repos.form.clearToken",
                  "Remove custom token override (use global ENV)",
                  "Usuń nadpisany token (użyj globalnego ENV)",
                )
              }}
            </label>
          </div>
        </div>

        <Divider />

        <div class="flex flex-col gap-3">
          <div class="flex items-center justify-between gap-4">
            <label for="isEnabled" class="min-w-0 flex-1 text-sm font-medium">
              {{ t("repos.form.enabled", "Monitoring enabled", "Monitorowanie aktywne") }}
            </label>
            <ToggleSwitch v-model="form.isEnabled" inputId="isEnabled" class="shrink-0" />
          </div>
          <div class="flex items-center justify-between gap-4">
            <label for="ignoreDrafts" class="min-w-0 flex-1 text-sm font-medium">
              {{
                t(
                  "repos.form.ignoreDrafts",
                  "Ignore Draft PRs (notify only when marked Ready for review)",
                  "Ignoruj Draft PR (powiadamiaj dopiero po Ready for review)",
                )
              }}
            </label>
            <ToggleSwitch v-model="form.ignoreDrafts" inputId="ignoreDrafts" class="shrink-0" />
          </div>
        </div>
      </Fluid>

      <template #footer>
        <Button
          :label="t('common.cancel', 'Cancel', 'Anuluj')"
          severity="secondary"
          text
          @click="dialogVisible = false"
        />
        <Button
          :label="t('common.save', 'Save', 'Zapisz')"
          icon="pi pi-check"
          :loading="saving"
          @click="saveRepo"
        />
      </template>
    </Dialog>
  </div>
</template>

<script setup lang="ts">
import { computed, onMounted, reactive, ref } from "vue";
import { usePageTitle } from "@eappflow/ui-shell";
import Toolbar from "primevue/toolbar";
import Button from "primevue/button";
import Card from "primevue/card";
import DataTable from "primevue/datatable";
import Column from "primevue/column";
import Tag from "primevue/tag";
import Badge from "primevue/badge";
import Chip from "primevue/chip";
import Dialog from "primevue/dialog";
import Fluid from "primevue/fluid";
import IftaLabel from "primevue/iftalabel";
import IconField from "primevue/iconfield";
import InputIcon from "primevue/inputicon";
import InputGroup from "primevue/inputgroup";
import InputGroupAddon from "primevue/inputgroupaddon";
import InputText from "primevue/inputtext";
import Password from "primevue/password";
import ToggleSwitch from "primevue/toggleswitch";
import Checkbox from "primevue/checkbox";
import Divider from "primevue/divider";
import Message from "primevue/message";
import Tooltip from "primevue/tooltip";
import { useToast } from "primevue/usetoast";
import { useConfirm } from "primevue/useconfirm";
import { api, type RepositoryDto } from "../../../services/api";
import { useScopedI18n } from "../composables/i18n";

const vTooltip = Tooltip;

const { t, locale } = useScopedI18n();
usePageTitle(() => t("repos.pageTitle", "Repositories", "Repozytoria"));

const toast = useToast();
const confirm = useConfirm();

const repositories = ref<RepositoryDto[]>([]);
const search = ref("");
const loading = ref(false);
const saving = ref(false);
const busyId = ref<number | null>(null);
const dialogVisible = ref(false);
const editingId = ref<number | null>(null);
const editingHasCustomToken = ref(false);

const filteredRepositories = computed(() => {
  const q = search.value.trim().toLowerCase();
  if (!q) return repositories.value;
  return repositories.value.filter(
    (r) => r.fullName.toLowerCase().includes(q) || r.discordChannelId.includes(q),
  );
});

const form = reactive({
  owner: "",
  name: "",
  discordChannelId: "",
  isEnabled: true,
  ignoreDrafts: true,
  customGitHubToken: "",
  clearCustomToken: false,
});

async function loadRepos() {
  loading.value = true;
  try {
    repositories.value = await api.getRepositories();
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("common.error", "Error", "Błąd"),
      detail:
        err instanceof Error
          ? err.message
          : t(
              "repos.toast.loadError",
              "Failed to load repositories.",
              "Nie udało się pobrać repozytoriów.",
            ),
      life: 4000,
    });
  } finally {
    loading.value = false;
  }
}

function openCreateDialog() {
  editingId.value = null;
  editingHasCustomToken.value = false;
  form.owner = "";
  form.name = "";
  form.discordChannelId = "";
  form.isEnabled = true;
  form.ignoreDrafts = true;
  form.customGitHubToken = "";
  form.clearCustomToken = false;
  dialogVisible.value = true;
}

function openEditDialog(repo: RepositoryDto) {
  editingId.value = repo.id;
  editingHasCustomToken.value = repo.hasCustomToken;
  form.owner = repo.owner;
  form.name = repo.name;
  form.discordChannelId = repo.discordChannelId;
  form.isEnabled = repo.isEnabled;
  form.ignoreDrafts = repo.ignoreDrafts;
  form.customGitHubToken = "";
  form.clearCustomToken = false;
  dialogVisible.value = true;
}

async function saveRepo() {
  saving.value = true;
  try {
    const payload = {
      owner: form.owner,
      name: form.name,
      discordChannelId: form.discordChannelId,
      isEnabled: form.isEnabled,
      ignoreDrafts: form.ignoreDrafts,
      customGitHubToken: form.customGitHubToken || null,
      clearCustomToken: form.clearCustomToken,
    };

    if (editingId.value) {
      await api.updateRepository(editingId.value, payload);
      toast.add({
        severity: "success",
        summary: t("common.updated", "Updated", "Zaktualizowano"),
        detail: t("common.changesSaved", "Changes saved.", "Zmiany zapisane."),
        life: 3000,
      });
    } else {
      await api.createRepository(payload);
      toast.add({
        severity: "success",
        summary: t("common.added", "Added", "Dodano"),
        detail: t("repos.toast.added", "Repository connected.", "Repozytorium zostało podpięte."),
        life: 3000,
      });
    }

    dialogVisible.value = false;
    await loadRepos();
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("common.saveError", "Save error", "Błąd zapisu"),
      detail:
        err instanceof Error
          ? err.message
          : t(
              "repos.toast.saveError",
              "Failed to save repository.",
              "Nie udało się zapisać repozytorium.",
            ),
      life: 4000,
    });
  } finally {
    saving.value = false;
  }
}

async function testRepo(repo: RepositoryDto) {
  busyId.value = repo.id;
  try {
    const result = await api.testRepository(repo.id);
    toast.add({
      severity: result.gitHub.success && result.discord.success ? "success" : "warn",
      summary: t("repos.toast.testTitle", "Test {repo}", "Test {repo}", { repo: repo.fullName }),
      detail: `GitHub: ${result.gitHub.message} | Discord: ${result.discord.message}`,
      life: 6000,
    });
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("repos.toast.testError", "Test failed", "Błąd testu"),
      detail:
        err instanceof Error
          ? err.message
          : t("repos.toast.testErrorDetail", "Connection test failed.", "Test nie powiódł się."),
      life: 4000,
    });
  } finally {
    busyId.value = null;
  }
}

async function syncRepo(repo: RepositoryDto) {
  busyId.value = repo.id;
  try {
    const summary = await api.syncRepository(repo.id);
    toast.add({
      severity: summary.errors > 0 ? "warn" : "success",
      summary: t("repos.toast.syncedTitle", "Synced {repo}", "Zsynchronizowano {repo}", {
        repo: repo.fullName,
      }),
      detail: t(
        "repos.toast.syncedDetail",
        "New: {posted}, updated: {updated}, thread alerts: {threads}",
        "Nowe: {posted}, zaktualizowane: {updated}, wątki: {threads}",
        {
          posted: summary.pullRequestsPosted,
          updated: summary.pullRequestsUpdated,
          threads: summary.threadNotificationsSent,
        },
      ),
      life: 5000,
    });
    await loadRepos();
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("dashboard.syncError", "Sync error", "Błąd synchronizacji"),
      detail:
        err instanceof Error
          ? err.message
          : t(
              "repos.toast.syncError",
              "Failed to sync repository.",
              "Nie udało się zsynchronizować.",
            ),
      life: 4000,
    });
  } finally {
    busyId.value = null;
  }
}

function confirmDelete(repo: RepositoryDto) {
  confirm.require({
    message: t(
      "repos.confirmDelete.message",
      "Are you sure you want to delete {repo} along with its tracked PR history?",
      "Czy na pewno usunąć repozytorium {repo} wraz z historią śledzonych PR-ów?",
      { repo: repo.fullName },
    ),
    header: t("common.confirmDelete", "Confirm deletion", "Potwierdź usunięcie"),
    icon: "pi pi-exclamation-triangle",
    acceptClass: "p-button-danger",
    acceptLabel: t("common.delete", "Delete", "Usuń"),
    rejectLabel: t("common.cancel", "Cancel", "Anuluj"),
    accept: async () => {
      try {
        await api.deleteRepository(repo.id);
        toast.add({
          severity: "success",
          summary: t("common.deleted", "Deleted", "Usunięto"),
          detail: t("repos.toast.deleted", "Removed {repo}.", "Usunięto {repo}.", {
            repo: repo.fullName,
          }),
          life: 3000,
        });
        await loadRepos();
      } catch (err) {
        toast.add({
          severity: "error",
          summary: t("common.error", "Error", "Błąd"),
          detail:
            err instanceof Error
              ? err.message
              : t(
                  "repos.toast.deleteError",
                  "Failed to delete repository.",
                  "Nie udało się usunąć repozytorium.",
                ),
          life: 4000,
        });
      }
    },
  });
}

onMounted(loadRepos);
</script>

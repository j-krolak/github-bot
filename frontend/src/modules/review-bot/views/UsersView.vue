<template>
  <div class="flex flex-col gap-5 p-4">
    <Toolbar style="background: transparent; border: 0; padding: 0">
      <template #start>
        <div class="flex flex-col gap-0.5">
          <span class="text-2xl font-bold">
            {{ t("users.title", "User Mappings", "Mapowanie użytkowników") }}
          </span>
          <span class="text-sm text-muted-color">
            {{
              t(
                "users.subtitle",
                "Map GitHub logins to Discord User IDs so the bot can mention the right people on Discord",
                "Powiąż loginy GitHub z Discord User ID, aby bot mógł oznaczać właściwe osoby na Discordzie",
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
            @click="loadUsers"
          />
          <Button
            :label="t('users.addButton', 'Add mapping', 'Dodaj mapowanie')"
            icon="pi pi-user-plus"
            @click="openCreateDialog"
          />
        </div>
      </template>
    </Toolbar>

    <Card>
      <template #content>
        <DataTable
          :value="filteredUsers"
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
                  "users.empty",
                  "No user mappings yet. Add GitHub ↔ Discord pairs to enable mentions.",
                  "Brak mapowań użytkowników. Dodaj powiązania GitHub ↔ Discord, żeby włączyć pingowanie.",
                )
              }}
            </Message>
          </template>
          <Column
            field="gitHubUsername"
            :header="t('users.col.github', 'GitHub Login', 'GitHub Login')"
            sortable
          >
            <template #body="{ data }">
              <Button
                as="a"
                :href="`https://github.com/${data.gitHubUsername}`"
                target="_blank"
                rel="noopener noreferrer"
                :label="`@${data.gitHubUsername}`"
                icon="pi pi-github"
                link
                size="small"
                class="px-0 py-0 font-mono"
              />
            </template>
          </Column>
          <Column
            field="discordUserId"
            :header="t('users.col.discordId', 'Discord User ID', 'Discord User ID')"
          >
            <template #body="{ data }">
              <Chip :label="data.discordUserId" icon="pi pi-discord" class="font-mono text-xs" />
            </template>
          </Column>
          <Column
            field="displayName"
            :header="t('users.col.displayName', 'Name / Note', 'Opis / Imię')"
            sortable
          >
            <template #body="{ data }">{{ data.displayName || "—" }}</template>
          </Column>
          <Column :header="t('common.actions', 'Actions', 'Akcje')" style="width: 130px">
            <template #body="{ data }">
              <div class="flex gap-1">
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
          ? t('users.dialog.editTitle', 'Edit mapping', 'Edytuj mapowanie')
          : t('users.dialog.addTitle', 'Add user mapping', 'Dodaj mapowanie użytkownika')
      "
      modal
      class="w-full max-w-md"
    >
      <Fluid class="flex flex-col gap-4 pt-2">
        <IftaLabel>
          <Select
            v-model="form.gitHubUsername"
            input-id="ghLogin"
            :options="githubOptions"
            option-label="login"
            option-value="login"
            filter
            reset-filter-on-hide
            :filter-placeholder="
              t('users.form.githubFilter', 'Search or type a login', 'Szukaj lub wpisz login')
            "
            :placeholder="
              t('users.form.githubPlaceholder', 'Pick a GitHub user', 'Wybierz użytkownika GitHub')
            "
            :pt="noAutofillPt"
            @filter="githubFilter = $event.value"
            @hide="githubFilter = ''"
          >
            <template #value="{ value, placeholder }">
              <div v-if="value" class="flex items-center gap-2">
                <Avatar
                  :image="githubAvatarFailed ? undefined : githubAvatarUrl(value)"
                  :icon="githubAvatarFailed ? 'pi pi-github' : undefined"
                  shape="circle"
                  size="small"
                  @error="githubAvatarFailed = true"
                />
                <span>@{{ value }}</span>
              </div>
              <span v-else>{{ placeholder }}</span>
            </template>
            <template #option="{ option }">
              <div class="flex items-center gap-2">
                <Avatar
                  v-if="option.known"
                  :image="githubAvatarUrl(option.login)"
                  shape="circle"
                  size="small"
                />
                <Avatar v-else icon="pi pi-github" shape="circle" size="small" />
                <span>{{ option.login }}</span>
              </div>
            </template>
          </Select>
          <label for="ghLogin">
            {{ t("users.form.github", "GitHub User", "Użytkownik GitHub") }}
          </label>
        </IftaLabel>

        <div class="flex flex-col gap-1">
          <IftaLabel>
            <Select
              v-model="form.discordUserId"
              input-id="discordId"
              :options="discordOptions"
              option-label="displayName"
              option-value="id"
              :filter-fields="['displayName', 'username', 'id']"
              filter
              reset-filter-on-hide
              :filter-placeholder="
                t(
                  'users.form.discordFilter',
                  'Search or paste a user ID',
                  'Szukaj lub wklej ID użytkownika',
                )
              "
              :placeholder="
                t(
                  'users.form.discordPlaceholder',
                  'Pick a Discord user',
                  'Wybierz użytkownika Discord',
                )
              "
              :pt="noAutofillPt"
              @filter="discordFilter = $event.value"
              @hide="discordFilter = ''"
              @change="onMemberChange"
            >
              <template #value="{ value, placeholder }">
                <div v-if="selectedMember" class="flex items-center gap-2">
                  <Avatar :image="selectedMember.avatarUrl" shape="circle" size="small" />
                  <span>{{ selectedMember.displayName }}</span>
                  <span class="text-sm text-muted-color">@{{ selectedMember.username }}</span>
                </div>
                <div v-else-if="value" class="flex items-center gap-2">
                  <Avatar icon="pi pi-discord" shape="circle" size="small" />
                  <span>ID {{ value }}</span>
                </div>
                <span v-else>{{ placeholder }}</span>
              </template>
              <template #option="{ option }">
                <div class="flex items-center gap-2">
                  <Avatar
                    v-if="option.avatarUrl"
                    :image="option.avatarUrl"
                    shape="circle"
                    size="small"
                  />
                  <Avatar v-else icon="pi pi-discord" shape="circle" size="small" />
                  <div class="flex flex-col">
                    <span>{{ option.displayName }}</span>
                    <span v-if="option.username" class="text-xs text-muted-color">
                      @{{ option.username }} · {{ option.guildName }}
                    </span>
                  </div>
                </div>
              </template>
            </Select>
            <label for="discordId">
              {{ t("users.form.discordId", "Discord User", "Użytkownik Discord") }}
            </label>
          </IftaLabel>
          <Message v-if="discordMembersFailed" severity="warn" size="small" variant="simple">
            {{
              t(
                "users.form.discordListError",
                "Couldn't load Discord members. Enable Server Members Intent (Developer Portal → Bot) or paste the ID.",
                "Nie udało się pobrać członków z Discorda. Włącz Server Members Intent (Developer Portal → Bot) albo wklej ID.",
              )
            }}
          </Message>
          <Message severity="secondary" size="small" variant="simple">
            {{
              t(
                "users.form.discordHint",
                "Not on the list? Paste the user ID into the search box (Developer Mode → right-click the user → Copy User ID).",
                "Nie ma na liście? Wklej ID do wyszukiwarki (tryb dewelopera → PPM na użytkownika → Kopiuj ID użytkownika).",
              )
            }}
          </Message>
        </div>

        <IftaLabel>
          <InputText
            id="displayName"
            v-model="form.displayName"
            v-bind="noAutofill"
            :placeholder="
              t('users.form.displayNamePlaceholder', 'e.g. Jane Doe', 'np. Jan Kowalski')
            "
          />
          <label for="displayName">
            {{ t("users.form.displayName", "Name / Note (optional)", "Opis / Imię (opcjonalnie)") }}
          </label>
        </IftaLabel>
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
          @click="saveUser"
        />
      </template>
    </Dialog>
  </div>
</template>

<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from "vue";
import { usePageTitle } from "@eappflow/ui-shell";
import Toolbar from "primevue/toolbar";
import Avatar from "primevue/avatar";
import Button from "primevue/button";
import Card from "primevue/card";
import DataTable from "primevue/datatable";
import Column from "primevue/column";
import Chip from "primevue/chip";
import Dialog from "primevue/dialog";
import Fluid from "primevue/fluid";
import IftaLabel from "primevue/iftalabel";
import IconField from "primevue/iconfield";
import InputIcon from "primevue/inputicon";
import InputText from "primevue/inputtext";
import Message from "primevue/message";
import Select from "primevue/select";
import Tooltip from "primevue/tooltip";
import { useToast } from "primevue/usetoast";
import { useConfirm } from "primevue/useconfirm";
import { api, type DiscordMemberDto, type UserMappingDto } from "../../../services/api";
import { useScopedI18n } from "../composables/i18n";

const vTooltip = Tooltip;

const { t } = useScopedI18n();
usePageTitle(() => t("users.title", "User Mappings", "Mapowanie użytkowników"));

const toast = useToast();
const confirm = useConfirm();

const users = ref<UserMappingDto[]>([]);
const search = ref("");
const loading = ref(false);
const saving = ref(false);
const dialogVisible = ref(false);
const editingId = ref<number | null>(null);

const filteredUsers = computed(() => {
  const q = search.value.trim().toLowerCase();
  if (!q) return users.value;
  return users.value.filter(
    (u) =>
      u.gitHubUsername.toLowerCase().includes(q) ||
      u.discordUserId.includes(q) ||
      (u.displayName?.toLowerCase().includes(q) ?? false),
  );
});

const githubLogins = ref<string[]>([]);
const githubFilter = ref("");
const discordMembers = ref<DiscordMemberDto[]>([]);
const discordFilter = ref("");
const discordMembersFailed = ref(false);

function loadGitHubLogins() {
  // Best effort: without suggestions the login can still be typed into the search box
  api
    .getGitHubSuggestions()
    .then((logins) => (githubLogins.value = logins))
    .catch(() => (githubLogins.value = []));
}

function loadDiscordMembers() {
  discordMembersFailed.value = false;
  api
    .getDiscordSuggestions()
    .then((members) => (discordMembers.value = members))
    .catch(() => {
      discordMembers.value = [];
      discordMembersFailed.value = true;
    });
}

const form = reactive({
  gitHubUsername: "",
  discordUserId: "",
  displayName: "",
});

const githubLogin = computed(() => form.gitHubUsername.trim().replace(/^@/, ""));
const discordId = computed(() => form.discordUserId.trim());
const selectedMember = computed(() => discordMembers.value.find((m) => m.id === discordId.value));
const otherMappings = computed(() => users.value.filter((u) => u.id !== editingId.value));

// Known logins plus the current value and whatever is typed into the search box
const githubOptions = computed(() => {
  const mapped = new Set(otherMappings.value.map((u) => u.gitHubUsername.toLowerCase()));
  const options = githubLogins.value
    .filter((login) => !mapped.has(login.toLowerCase()))
    .map((login) => ({ login, known: true }));
  for (const login of [githubLogin.value, githubFilter.value.trim().replace(/^@/, "")]) {
    if (login && !options.some((o) => o.login.toLowerCase() === login.toLowerCase())) {
      options.unshift({ login, known: false });
    }
  }
  return options;
});

// Server members plus the current value and a pasted ID (snowflakes are 17–20 digits)
const discordOptions = computed(() => {
  const mapped = new Set(otherMappings.value.map((u) => u.discordUserId));
  const options = discordMembers.value.filter((m) => !mapped.has(m.id));
  for (const id of [discordId.value, discordFilter.value.trim()]) {
    if (/^\d{17,20}$/.test(id) && !options.some((m) => m.id === id)) {
      options.unshift({ id, username: "", displayName: `ID ${id}`, guildName: "", avatarUrl: "" });
    }
  }
  return options;
});

function onMemberChange() {
  if (selectedMember.value && !form.displayName)
    form.displayName = selectedMember.value.displayName;
}

// Served by github.com without an API call, so it works for typed logins too
function githubAvatarUrl(login: string) {
  return `https://github.com/${encodeURIComponent(login)}.png?size=64`;
}

const githubAvatarFailed = ref(false);
watch(githubLogin, () => (githubAvatarFailed.value = false));

// Keep password managers (Bitwarden, 1Password, LastPass) away from the text inputs
const noAutofill = {
  autocomplete: "off",
  "data-bwignore": "true",
  "data-1p-ignore": "true",
  "data-lpignore": "true",
};
const noAutofillPt = { pcFilter: { root: noAutofill } };

async function loadUsers() {
  loading.value = true;
  try {
    users.value = await api.getUsers();
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("common.error", "Error", "Błąd"),
      detail:
        err instanceof Error
          ? err.message
          : t(
              "users.toast.loadError",
              "Failed to load user mappings.",
              "Nie udało się pobrać użytkowników.",
            ),
      life: 4000,
    });
  } finally {
    loading.value = false;
  }
}

function openCreateDialog() {
  editingId.value = null;
  form.gitHubUsername = "";
  form.discordUserId = "";
  form.displayName = "";
  dialogVisible.value = true;
  loadGitHubLogins();
  loadDiscordMembers();
}

function openEditDialog(user: UserMappingDto) {
  editingId.value = user.id;
  form.gitHubUsername = user.gitHubUsername;
  form.discordUserId = user.discordUserId;
  form.displayName = user.displayName ?? "";
  dialogVisible.value = true;
  loadGitHubLogins();
  loadDiscordMembers();
}

async function saveUser() {
  saving.value = true;
  try {
    const payload = {
      gitHubUsername: form.gitHubUsername,
      discordUserId: form.discordUserId,
      displayName: form.displayName || null,
    };

    if (editingId.value) {
      await api.updateUser(editingId.value, payload);
      toast.add({
        severity: "success",
        summary: t("common.updated", "Updated", "Zaktualizowano"),
        detail: t("users.toast.saved", "Mapping saved.", "Mapowanie zapisane."),
        life: 3000,
      });
    } else {
      await api.createUser(payload);
      toast.add({
        severity: "success",
        summary: t("common.added", "Added", "Dodano"),
        detail: t("users.toast.added", "User mapping created.", "Użytkownik został zmapowany."),
        life: 3000,
      });
    }

    dialogVisible.value = false;
    await loadUsers();
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("common.saveError", "Save error", "Błąd zapisu"),
      detail:
        err instanceof Error
          ? err.message
          : t(
              "users.toast.saveError",
              "Failed to save mapping.",
              "Nie udało się zapisać mapowania.",
            ),
      life: 4000,
    });
  } finally {
    saving.value = false;
  }
}

function confirmDelete(user: UserMappingDto) {
  confirm.require({
    message: t(
      "users.confirmDelete.message",
      "Delete mapping for {user}?",
      "Usunąć mapowanie dla {user}?",
      {
        user: `@${user.gitHubUsername}`,
      },
    ),
    header: t("common.confirmDelete", "Confirm deletion", "Potwierdź usunięcie"),
    icon: "pi pi-exclamation-triangle",
    acceptClass: "p-button-danger",
    acceptLabel: t("common.delete", "Delete", "Usuń"),
    rejectLabel: t("common.cancel", "Cancel", "Anuluj"),
    accept: async () => {
      try {
        await api.deleteUser(user.id);
        toast.add({
          severity: "success",
          summary: t("common.deleted", "Deleted", "Usunięto"),
          detail: t("users.toast.deleted", "Removed {user}.", "Usunięto {user}.", {
            user: `@${user.gitHubUsername}`,
          }),
          life: 3000,
        });
        await loadUsers();
      } catch (err) {
        toast.add({
          severity: "error",
          summary: t("common.error", "Error", "Błąd"),
          detail:
            err instanceof Error
              ? err.message
              : t(
                  "users.toast.deleteError",
                  "Failed to delete mapping.",
                  "Nie udało się usunąć mapowania.",
                ),
          life: 4000,
        });
      }
    },
  });
}

onMounted(loadUsers);
</script>

<template>
  <div class="flex flex-col gap-5 p-4">
    <Toolbar style="background: transparent; border: 0; padding: 0">
      <template #start>
        <div class="flex flex-col gap-0.5">
          <span class="text-2xl font-bold">{{
            t("settings.title", "Bot Settings", "Ustawienia bota")
          }}</span>
          <span class="text-sm text-muted-color">
            {{
              t(
                "settings.subtitle",
                "Polling interval, automatic Discord thread creation, and channel test",
                "Konfiguracja pollingu, automatycznego otwierania wątków na Discordzie i test kanału",
              )
            }}
          </span>
        </div>
      </template>
      <template #end>
        <Button
          :label="t('settings.saveButton', 'Save settings', 'Zapisz ustawienia')"
          icon="pi pi-save"
          :loading="saving"
          @click="saveSettings"
        />
      </template>
    </Toolbar>

    <div class="grid grid-cols-1 gap-5 lg:grid-cols-2">
      <Panel
        :header="
          t(
            'settings.polling.title',
            'Polling & Discord Threads',
            'Polling i zachowanie wątków Discord',
          )
        "
      >
        <Fluid class="flex flex-col gap-5">
          <div class="flex flex-col gap-1">
            <IftaLabel>
              <InputNumber
                inputId="pollInterval"
                v-model="form.pollIntervalSeconds"
                :min="15"
                :max="3600"
                showButtons
                suffix=" s"
              />
              <label for="pollInterval">
                {{
                  t(
                    "settings.polling.interval",
                    "GitHub poll interval (seconds)",
                    "Interwał sprawdzania GitHub (sekundy)",
                  )
                }}
              </label>
            </IftaLabel>
            <Message severity="secondary" size="small" variant="simple">
              {{
                t(
                  "settings.polling.intervalHint",
                  "Recommended: 60 s (safe for GitHub API rate limits: 5000 req/h with a token).",
                  "Zalecane 60 s (bezpieczne dla limitów GitHub API: 5000 req/h z tokenem).",
                )
              }}
            </Message>
          </div>

          <div class="flex items-center justify-between gap-4">
            <div class="flex min-w-0 flex-1 flex-col gap-0.5">
              <label for="swComments" class="text-sm font-medium">
                {{
                  t(
                    "settings.threads.comments",
                    "Open thread on new comments",
                    "Otwieraj wątek przy nowych komentarzach",
                  )
                }}
              </label>
              <Message severity="secondary" size="small" variant="simple">
                {{
                  t(
                    "settings.threads.commentsHint",
                    "When someone comments or replies on a PR, the bot opens a thread under the PR message and pings the author/reviewer.",
                    "Gdy ktoś skomentuje lub odpowie w PR, bot otwiera wątek pod wiadomością PR i pinguje autora / reviewera.",
                  )
                }}
              </Message>
            </div>
            <ToggleSwitch
              v-model="form.openThreadOnComments"
              inputId="swComments"
              class="shrink-0"
            />
          </div>

          <div class="flex items-center justify-between gap-4">
            <div class="flex min-w-0 flex-1 flex-col gap-0.5">
              <label for="swReviews" class="text-sm font-medium">
                {{
                  t(
                    "settings.threads.reviews",
                    "Open thread on submitted reviews",
                    "Otwieraj wątek przy przesłanym review",
                  )
                }}
              </label>
              <Message severity="secondary" size="small" variant="simple">
                {{
                  t(
                    "settings.threads.reviewsHint",
                    "Notifies the PR author inside the thread on Approved / Changes Requested.",
                    "Powiadamia autora PR w wątku o Approved / Changes Requested.",
                  )
                }}
              </Message>
            </div>
            <ToggleSwitch v-model="form.openThreadOnReviews" inputId="swReviews" class="shrink-0" />
          </div>

          <div class="flex items-center justify-between gap-4">
            <div class="flex min-w-0 flex-1 flex-col gap-0.5">
              <label for="swNewReviewers" class="text-sm font-medium">
                {{
                  t(
                    "settings.threads.newReviewers",
                    "Ping newly assigned reviewers in thread",
                    "Pinguj nowo przypisanego reviewera w wątku",
                  )
                }}
              </label>
              <Message severity="secondary" size="small" variant="simple">
                {{
                  t(
                    "settings.threads.newReviewersHint",
                    "When a new reviewer is added to an existing PR, the bot opens/uses the thread and pings them.",
                    "Gdy do istniejącego PR-a zostanie dodana nowa osoba, bot otworzy/użyje wątku i wyśle ping.",
                  )
                }}
              </Message>
            </div>
            <ToggleSwitch
              v-model="form.notifyNewReviewersInThread"
              inputId="swNewReviewers"
              class="shrink-0"
            />
          </div>
        </Fluid>
      </Panel>

      <div class="flex flex-col gap-5">
        <Panel :header="t('settings.tokens.title', 'Tokens', 'Tokeny')">
          <div class="flex flex-col gap-4">
            <div v-for="row in tokenRows" :key="row.kind" class="flex flex-col gap-2">
              <div class="flex items-center justify-between gap-2">
                <Chip :label="row.envName" :icon="row.icon" class="font-mono text-xs" />
                <Tag
                  :value="sourceLabel(row.source)"
                  :icon="row.source ? 'pi pi-check' : 'pi pi-times'"
                  :severity="row.source ? 'success' : 'danger'"
                />
              </div>
              <InputGroup>
                <Password
                  v-model="tokenInputs[row.kind]"
                  :feedback="false"
                  toggle-mask
                  fluid
                  :input-props="noAutofill"
                  :placeholder="
                    t('settings.tokens.placeholder', 'Paste a new token', 'Wklej nowy token')
                  "
                />
                <Button
                  icon="pi pi-check"
                  :label="t('common.save', 'Save', 'Zapisz')"
                  :loading="savingToken === row.kind"
                  :disabled="!tokenInputs[row.kind]"
                  @click="saveToken(row.kind)"
                />
                <Button
                  v-if="row.source === 'db'"
                  icon="pi pi-trash"
                  severity="secondary"
                  :title="
                    t(
                      'settings.tokens.remove',
                      'Remove token saved in the panel',
                      'Usuń token zapisany w panelu',
                    )
                  "
                  :loading="savingToken === row.kind"
                  @click="saveToken(row.kind, true)"
                />
              </InputGroup>
            </div>
            <Message severity="info" size="small" icon="pi pi-info-circle" :closable="false">
              {{
                t(
                  "settings.tokens.hint",
                  "Tokens are validated before saving and take precedence over GITHUB_TOKEN / DISCORD_BOT_TOKEN from .env. ADMIN_USERNAME / ADMIN_PASSWORD stay in .env.",
                  "Tokeny są sprawdzane przed zapisem i mają pierwszeństwo przed GITHUB_TOKEN / DISCORD_BOT_TOKEN z .env. ADMIN_USERNAME / ADMIN_PASSWORD zostają w .env.",
                )
              }}
            </Message>
          </div>
        </Panel>

        <Panel
          :header="
            t(
              'settings.discordTest.title',
              'Test Discord Channel Connection',
              'Test połączenia z kanałem Discord',
            )
          "
        >
          <Fluid class="flex flex-col gap-4">
            <InputGroup>
              <InputGroupAddon>
                <i class="pi pi-hashtag" />
              </InputGroupAddon>
              <IftaLabel>
                <InputText
                  id="testChannelId"
                  v-model="testChannelId"
                  :placeholder="
                    t(
                      'repos.form.channelPlaceholder',
                      'e.g. 1234567890123456789',
                      'np. 1234567890123456789',
                    )
                  "
                />
                <label for="testChannelId">
                  {{
                    t("settings.discordTest.channelId", "Discord Channel ID", "Discord Channel ID")
                  }}
                </label>
              </IftaLabel>
            </InputGroup>
            <div class="flex justify-end">
              <Button
                :label="
                  t('settings.discordTest.sendButton', 'Send test Embed', 'Wyślij testowy Embed')
                "
                icon="pi pi-send"
                severity="info"
                :loading="testingDiscord"
                :disabled="!testChannelId.trim()"
                @click="testDiscord"
              />
            </div>
          </Fluid>
        </Panel>
      </div>
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed, onMounted, reactive, ref } from "vue";
import { usePageTitle } from "@eappflow/ui-shell";
import Toolbar from "primevue/toolbar";
import Panel from "primevue/panel";
import Button from "primevue/button";
import Fluid from "primevue/fluid";
import IftaLabel from "primevue/iftalabel";
import InputGroup from "primevue/inputgroup";
import InputGroupAddon from "primevue/inputgroupaddon";
import InputNumber from "primevue/inputnumber";
import InputText from "primevue/inputtext";
import Password from "primevue/password";
import ToggleSwitch from "primevue/toggleswitch";
import Chip from "primevue/chip";
import Tag from "primevue/tag";
import Message from "primevue/message";
import { useToast } from "primevue/usetoast";
import { api, type BotSettingsDto, type TokenKind, type TokenSource } from "../../../services/api";
import { useScopedI18n } from "../composables/i18n";

const { t } = useScopedI18n();
usePageTitle(() => t("settings.pageTitle", "Settings", "Ustawienia"));

const toast = useToast();
const saving = ref(false);
const testingDiscord = ref(false);
const tokenSources = reactive<Record<TokenKind, TokenSource>>({ github: null, discord: null });
const tokenInputs = reactive<Record<TokenKind, string>>({ github: "", discord: "" });
const savingToken = ref<TokenKind | null>(null);

const tokenRows = computed(() => [
  {
    kind: "github" as const,
    envName: "GITHUB_TOKEN",
    icon: "pi pi-github",
    source: tokenSources.github,
  },
  {
    kind: "discord" as const,
    envName: "DISCORD_BOT_TOKEN",
    icon: "pi pi-discord",
    source: tokenSources.discord,
  },
]);

// Keep password managers from offering saved logins in the token fields
const noAutofill = {
  autocomplete: "off",
  "data-bwignore": "true",
  "data-1p-ignore": "true",
  "data-lpignore": "true",
};

function applyTokenSources(s: BotSettingsDto) {
  tokenSources.github = s.gitHubTokenSource;
  tokenSources.discord = s.discordTokenSource;
}

function sourceLabel(source: TokenSource) {
  if (source === "db")
    return t("settings.tokens.fromPanel", "Configured (panel)", "Skonfigurowany (panel)");
  if (source === "env")
    return t("settings.tokens.fromEnv", "Configured (.env)", "Skonfigurowany (.env)");
  return t("settings.env.missing", "Missing", "Brak");
}

async function saveToken(kind: TokenKind, clear = false) {
  savingToken.value = kind;
  try {
    const result = await api.updateToken(kind, clear ? null : tokenInputs[kind]);
    applyTokenSources(result.settings);
    tokenInputs[kind] = "";
    toast.add({
      severity: "success",
      summary: t("common.saved", "Saved", "Zapisano"),
      detail: clear
        ? t(
            "settings.tokens.removed",
            "Token removed, .env is used again.",
            "Token usunięty, znów używany jest .env.",
          )
        : t(
            "settings.tokens.valid",
            `Token is valid (${result.message}).`,
            `Token poprawny (${result.message}).`,
          ),
      life: 4000,
    });
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("common.saveError", "Save error", "Błąd zapisu"),
      detail: err instanceof Error ? err.message : String(err),
      life: 6000,
    });
  } finally {
    savingToken.value = null;
  }
}
const testChannelId = ref("");

const form = reactive({
  pollIntervalSeconds: 60,
  openThreadOnComments: true,
  openThreadOnReviews: true,
  notifyNewReviewersInThread: true,
});

async function loadSettings() {
  try {
    const s = await api.getSettings();
    form.pollIntervalSeconds = s.pollIntervalSeconds;
    form.openThreadOnComments = s.openThreadOnComments;
    form.openThreadOnReviews = s.openThreadOnReviews;
    form.notifyNewReviewersInThread = s.notifyNewReviewersInThread;
    applyTokenSources(s);
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("common.error", "Error", "Błąd"),
      detail:
        err instanceof Error
          ? err.message
          : t(
              "settings.toast.loadError",
              "Failed to load settings.",
              "Nie udało się pobrać ustawień.",
            ),
      life: 4000,
    });
  }
}

async function saveSettings() {
  saving.value = true;
  try {
    await api.updateSettings({ ...form });
    toast.add({
      severity: "success",
      summary: t("common.saved", "Saved", "Zapisano"),
      detail: t(
        "settings.toast.saved",
        "New settings have been saved.",
        "Nowe ustawienia zostały zapisane.",
      ),
      life: 3000,
    });
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("common.saveError", "Save error", "Błąd zapisu"),
      detail:
        err instanceof Error
          ? err.message
          : t(
              "settings.toast.saveError",
              "Failed to save settings.",
              "Nie udało się zapisać ustawień.",
            ),
      life: 4000,
    });
  } finally {
    saving.value = false;
  }
}

async function testDiscord() {
  testingDiscord.value = true;
  try {
    const result = await api.testDiscordChannel(testChannelId.value, true);
    toast.add({
      severity: result.success ? "success" : "error",
      summary: result.success
        ? t("common.success", "Success", "Sukces")
        : t("settings.discordTest.error", "Discord Error", "Błąd Discord"),
      detail: result.message,
      life: 5000,
    });
  } catch (err) {
    toast.add({
      severity: "error",
      summary: t("common.error", "Error", "Błąd"),
      detail:
        err instanceof Error
          ? err.message
          : t("settings.discordTest.failed", "Failed to run test.", "Nie udało się wykonać testu."),
      life: 4000,
    });
  } finally {
    testingDiscord.value = false;
  }
}

onMounted(loadSettings);
</script>

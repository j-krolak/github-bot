import "./assets/main.css";

import { createApp } from "vue";
import PrimeVue from "primevue/config";
import ToastService from "primevue/toastservice";
import ConfirmationService from "primevue/confirmationservice";
import Aura from "@primeuix/themes/aura";
import { EAppFlowUIShell } from "@eappflow/ui-shell";

import App from "./App.vue";
import { authService } from "./services/authService";
import { userPreferencesService } from "./services/userPreferencesService";
import { createReviewBotModule } from "./modules/review-bot";
import plMessages from "./locales/pl.json";
import enMessages from "./locales/en.json";

const app = createApp(App);

app.use(PrimeVue, {
  theme: {
    preset: Aura,
    options: {
      darkModeSelector: ".dark",
    },
  },
});

app.use(ToastService);
app.use(ConfirmationService);

app.use(EAppFlowUIShell, {
  modules: [createReviewBotModule()],
  appConfig: {
    name: "GitHub Review Bot",
    version: "1.0.0",
    environment: "Homelab",
  },
  i18nConfig: {
    defaultLanguage: "pl",
    supportedLanguages: [
      { localeCode: "pl", displayName: "Polski" },
      { localeCode: "en", displayName: "English" },
    ],
    messages: {
      pl: plMessages,
      en: enMessages,
    },
  },
  services: {
    authService,
    userPreferencesService,
  },
  router: {
    extraRoutes: [
      {
        path: "",
        name: "home",
        redirect: "/dashboard",
      },
    ],
  },
});

app.mount("#app");

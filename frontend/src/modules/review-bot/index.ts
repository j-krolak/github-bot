import type { EafModule } from "@eappflow/ui-shell";
import plLocale from "../../locales/pl.json";
import enLocale from "../../locales/en.json";

export function createReviewBotModule(): EafModule {
  return {
    id: "reviewBot",
    name: "GitHub Review Bot",
    version: "1.0.0",
    permissions: ["Dashboard", "Repositories", "Users", "PullRequests", "Settings"],

    routes: [
      {
        path: "dashboard",
        name: "dashboard",
        component: () => import("./views/DashboardView.vue"),
        meta: { permissions: ["Dashboard"] },
      },
      {
        path: "pull-requests",
        name: "pull-requests",
        component: () => import("./views/PullRequestsView.vue"),
        meta: { permissions: ["PullRequests"] },
      },
      {
        path: "repositories",
        name: "repositories",
        component: () => import("./views/RepositoriesView.vue"),
        meta: { permissions: ["Repositories"] },
      },
      {
        path: "users",
        name: "users",
        component: () => import("./views/UsersView.vue"),
        meta: { permissions: ["Users"] },
      },
      {
        path: "settings",
        name: "settings",
        component: () => import("./views/SettingsView.vue"),
        meta: { permissions: ["Settings"] },
      },
    ],

    menuI18nMessages: {
      pl: plLocale.menu,
      en: enLocale.menu,
    },

    menuModules: [
      {
        name: "Monitoring",
        nameKey: "monitoring",
        icon: "pi pi-chart-bar",
        items: [
          {
            name: "Dashboard",
            nameKey: "dashboard",
            icon: "pi pi-home",
            path: "/dashboard",
            permissions: ["Dashboard"],
          },
          {
            name: "Pull Requesty",
            nameKey: "pullRequests",
            icon: "pi pi-code",
            path: "/pull-requests",
            permissions: ["PullRequests"],
          },
        ],
      },
      {
        name: "Konfiguracja",
        nameKey: "configuration",
        icon: "pi pi-cog",
        items: [
          {
            name: "Repozytoria",
            nameKey: "repositories",
            icon: "pi pi-github",
            path: "/repositories",
            permissions: ["Repositories"],
          },
          {
            name: "Mapowanie użytkowników",
            nameKey: "users",
            icon: "pi pi-users",
            path: "/users",
            permissions: ["Users"],
          },
          {
            name: "Ustawienia",
            nameKey: "settings",
            icon: "pi pi-sliders-h",
            path: "/settings",
            permissions: ["Settings"],
          },
        ],
      },
    ],
  };
}

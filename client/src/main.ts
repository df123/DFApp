import { createApp } from "vue";
import App from "./App.vue";
import router from "./router";
import { permission } from "./directives/permission";
import { loadRuntimeConfig } from "./utils/config";
import "./style/main.css";

loadRuntimeConfig().then(() => {
  const app = createApp(App);
  app.directive("permission", permission);
  app.use(router);
  app.mount("#app");
});

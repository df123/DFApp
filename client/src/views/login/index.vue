<script setup lang="ts">
import { ref } from "vue";
import { useRouter } from "vue-router";
import { Lock, User } from "lucide-vue-next";
import { http } from "@/utils/http";
import { setAuthSession } from "@/stores/auth";
import { getAppConfig } from "@/utils/config";
import { toast, extractErrorMessage } from "@/utils/toast";

const router = useRouter();
const appTitle = getAppConfig().title || "DFApp";
const username = ref("");
const password = ref("");
const loading = ref(false);

async function handleLogin() {
  if (!username.value || !password.value) {
    toast.warning("请输入用户名和密码");
    return;
  }

  loading.value = true;
  try {
    const result = await http.post<any>("/api/app/account/login", {
      data: {
        username: username.value,
        password: password.value
      }
    });

    const loginData = result?.Data || result?.data || result || {};
    const roles = loginData.Roles || loginData.roles || [];
    const permissions = loginData.Permissions || loginData.permissions || [];
    const accessToken = loginData.AccessToken || loginData.accessToken || "";
    const usernameVal =
      loginData.Username || loginData.username || username.value;
    const nickname = loginData.Nickname || loginData.nickname || "";
    const email = loginData.Email || loginData.email || "";
    const expiresRaw = loginData.ExpiresAt || loginData.expiresAt || 0;
    const expires =
      expiresRaw > 1e12 ? Number(expiresRaw) : Number(expiresRaw) * 1000;

    setAuthSession({
      accessToken,
      username: usernameVal,
      nickname,
      email,
      expires,
      roles,
      permissions
    });

    toast.success("登录成功");
    router.push("/");
  } catch (error) {
    toast.error(extractErrorMessage(error, "登录失败"));
  } finally {
    loading.value = false;
  }
}
</script>

<template>
  <div
    class="flex min-h-screen items-center justify-center bg-gradient-to-br from-slate-50 via-emerald-50/40 to-slate-100 p-4"
  >
    <div class="card w-full max-w-sm p-6 sm:p-8">
      <div class="mb-6 flex flex-col items-center text-center">
        <div
          class="mb-3 flex h-12 w-12 items-center justify-center rounded-2xl bg-emerald-50 ring-1 ring-emerald-200/70"
        >
          <img src="/logo.svg" alt="logo" class="h-7 w-7" />
        </div>
        <h1 class="text-xl font-bold text-slate-900">{{ appTitle }}</h1>
        <p class="mt-1 text-xs text-slate-500">个人数据与效率助手</p>
      </div>

      <form class="space-y-4" @submit.prevent="handleLogin">
        <div>
          <label class="label">用户名</label>
          <div class="relative">
            <User
              class="pointer-events-none absolute top-1/2 left-3 h-4 w-4 -translate-y-1/2 text-slate-400"
            />
            <input
              v-model="username"
              type="text"
              placeholder="请输入用户名"
              :disabled="loading"
              class="input pl-9"
              autocomplete="username"
            />
          </div>
        </div>

        <div>
          <label class="label">密码</label>
          <div class="relative">
            <Lock
              class="pointer-events-none absolute top-1/2 left-3 h-4 w-4 -translate-y-1/2 text-slate-400"
            />
            <input
              v-model="password"
              type="password"
              placeholder="请输入密码"
              :disabled="loading"
              class="input pl-9"
              autocomplete="current-password"
              @keyup.enter="handleLogin"
            />
          </div>
        </div>

        <button
          type="submit"
          :disabled="loading"
          class="login-button btn btn-primary mt-2 w-full py-2.5"
        >
          {{ loading ? "登录中..." : "登录" }}
        </button>
      </form>
    </div>
  </div>
</template>

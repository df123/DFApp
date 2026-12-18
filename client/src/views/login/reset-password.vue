<script setup lang="ts">
import { useRouter } from "vue-router";
import { ShieldAlert } from "lucide-vue-next";

const router = useRouter();
</script>

<template>
  <div class="flex min-h-screen items-center justify-center bg-slate-50 p-4">
    <div class="card w-full max-w-md p-6 text-center sm:p-8">
      <div
        class="mx-auto mb-4 flex h-12 w-12 items-center justify-center rounded-full bg-amber-100 text-amber-600"
      >
        <ShieldAlert class="h-6 w-6" />
      </div>
      <h1 class="text-lg font-semibold text-slate-900">重置密码</h1>
      <p class="mt-2 text-sm text-slate-600">
        当前系统未启用自助邮件/短信找回密码服务，请联系管理员在用户管理中协助重置密码。
      </p>
      <button
        type="button"
        class="btn btn-primary mt-6"
        @click="router.push('/login')"
      >
        返回登录
      </button>
    </div>
  </div>
</template>

<script setup lang="ts">
import { ref, computed, onMounted } from "vue";
import { tgLoginApi } from "@/api/tgLogin";
import { toast, extractErrorMessage } from "@/utils/toast";

const code = ref("");
const isEnter = ref(false);
const loginStatus = ref("");
const submitting = ref(false);

const statusBoxClass = computed(() => {
  const s = loginStatus.value;
  if (!s) return "border-slate-200 bg-slate-50 text-slate-700";
  if (s.includes("Enter"))
    return "border-amber-200 bg-amber-50 text-amber-800";
  if (s.includes("Success") || s.includes("已登录"))
    return "border-emerald-200 bg-emerald-50 text-emerald-800";
  if (s.includes("Error") || s.includes("失败"))
    return "border-rose-200 bg-rose-50 text-rose-800";
  return "border-sky-200 bg-sky-50 text-sky-800";
});

async function checkLoginStatus() {
  try {
    const str = await tgLoginApi.getStatus();
    isEnter.value = str ? str.indexOf("Enter") >= 0 : false;
    loginStatus.value = str || "";
  } catch {
    loginStatus.value = "获取登录状态失败";
    isEnter.value = false;
  }
}

async function submitForm() {
  if (!code.value.trim()) {
    toast.warning("请输入验证码");
    return;
  }
  submitting.value = true;
  try {
    await tgLoginApi.config(code.value);
    toast.success("配置成功");
    await checkLoginStatus();
  } catch (error) {
    toast.error(extractErrorMessage(error, "配置失败"));
  } finally {
    submitting.value = false;
  }
}

onMounted(() => {
  checkLoginStatus();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">TG登录</h1>
    </div>

    <div class="card-body">
      <div v-if="isEnter" class="max-w-sm space-y-4">
        <div>
          <label class="label">验证码</label>
          <input
            v-model="code"
            type="text"
            placeholder="请输入验证码"
            class="input"
            @keyup.enter="submitForm"
          />
        </div>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="submitting"
          @click="submitForm"
        >
          {{ submitting ? "提交中..." : "登录" }}
        </button>
      </div>

      <div
        v-else
        :class="['rounded-xl border px-4 py-3 text-sm', statusBoxClass]"
      >
        {{ loginStatus || "正在检查登录状态..." }}
      </div>
    </div>
  </div>
</template>

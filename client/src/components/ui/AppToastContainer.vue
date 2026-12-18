<script setup lang="ts">
import {
  CheckCircle2,
  AlertCircle,
  AlertTriangle,
  Info,
  X
} from "lucide-vue-next";
import { toastList, removeToast, type ToastType } from "@/utils/toast";

const styleMap: Record<ToastType, string> = {
  success: "border-emerald-200 bg-emerald-50 text-emerald-900",
  error: "border-rose-200 bg-rose-50 text-rose-900",
  warning: "border-amber-200 bg-amber-50 text-amber-900",
  info: "border-sky-200 bg-sky-50 text-sky-900"
};

const iconMap = {
  success: CheckCircle2,
  error: AlertCircle,
  warning: AlertTriangle,
  info: Info
};
</script>

<template>
  <Teleport to="body">
    <div
      class="pointer-events-none fixed inset-x-0 top-4 z-[60] flex flex-col items-center gap-2 px-4"
    >
      <div
        v-for="item in toastList"
        :key="item.id"
        :class="[
          'pointer-events-auto flex w-full max-w-md items-start gap-2.5 rounded-xl border px-3.5 py-2.5 text-sm shadow-md',
          styleMap[item.type]
        ]"
      >
        <component :is="iconMap[item.type]" class="mt-0.5 h-4 w-4 shrink-0" />
        <span class="flex-1 break-words">{{ item.message }}</span>
        <button
          type="button"
          class="rounded p-0.5 opacity-60 hover:opacity-100"
          aria-label="关闭提示"
          @click="removeToast(item.id)"
        >
          <X class="h-3.5 w-3.5" />
        </button>
      </div>
    </div>
  </Teleport>
</template>

<script setup lang="ts">
import { computed } from "vue";

const props = withDefaults(
  defineProps<{
    variant?: "primary" | "success" | "warning" | "danger" | "info" | "neutral";
  }>(),
  {
    variant: "neutral"
  }
);

const cls = computed(() => {
  switch (props.variant) {
    case "primary":
      return "bg-emerald-50 text-emerald-700 ring-emerald-200";
    case "success":
      return "bg-green-50 text-green-700 ring-green-200";
    case "warning":
      return "bg-amber-50 text-amber-700 ring-amber-200";
    case "danger":
      return "bg-rose-50 text-rose-700 ring-rose-200";
    case "info":
      return "bg-sky-50 text-sky-700 ring-sky-200";
    default:
      return "bg-slate-100 text-slate-700 ring-slate-200";
  }
});
</script>

<template>
  <span
    :class="[
      'inline-flex items-center rounded-md px-2 py-0.5 text-xs font-medium ring-1 ring-inset',
      cls
    ]"
  >
    <slot />
  </span>
</template>

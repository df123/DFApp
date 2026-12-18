<script setup lang="ts">
import { Inbox } from "lucide-vue-next";

withDefaults(
  defineProps<{
    text?: string;
  }>(),
  {
    text: "暂无数据"
  }
);
</script>

<template>
  <div
    class="flex flex-col items-center justify-center py-10 text-center text-slate-400"
  >
    <Inbox class="mb-2 h-9 w-9 stroke-[1.5]" />
    <p class="text-sm">{{ text }}</p>
  </div>
</template>

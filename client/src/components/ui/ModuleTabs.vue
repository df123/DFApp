<script setup lang="ts">
import { computed } from "vue";
import { useRoute, useRouter } from "vue-router";
import { findNavGroupByPath } from "@/router/navigation";

const route = useRoute();
const router = useRouter();

const group = computed(() => findNavGroupByPath(route.path));
const tabs = computed(() =>
  group.value.children.length > 1 ? group.value.children : []
);
</script>

<template>
  <div
    v-if="tabs.length > 0"
    class="border-b border-slate-200/80 bg-white/90 px-4 backdrop-blur-xs sm:px-6"
  >
    <div class="no-scrollbar flex items-center gap-1.5 overflow-x-auto py-2">
      <button
        v-for="tab in tabs"
        :key="tab.path"
        type="button"
        :class="[
          'shrink-0 rounded-full px-3.5 py-1.5 text-xs font-medium transition-colors sm:text-sm',
          route.path === tab.path
            ? 'bg-emerald-600 text-white shadow-xs'
            : 'text-slate-600 hover:bg-slate-100 hover:text-slate-900'
        ]"
        @click="router.push(tab.path)"
      >
        {{ tab.title }}
      </button>
    </div>
  </div>
</template>

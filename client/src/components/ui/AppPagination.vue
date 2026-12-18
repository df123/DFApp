<script setup lang="ts">
import { computed } from "vue";
import { ChevronLeft, ChevronRight } from "lucide-vue-next";

const props = withDefaults(
  defineProps<{
    page: number;
    pageSize: number;
    total: number;
    pageSizes?: number[];
  }>(),
  {
    pageSizes: () => [10, 20, 50, 100]
  }
);

const emit = defineEmits<{
  "update:page": [page: number];
  "update:pageSize": [size: number];
  change: [page: number, pageSize: number];
}>();

const totalPages = computed(() =>
  Math.max(1, Math.ceil((props.total || 0) / (props.pageSize || 10)))
);

function go(nextPage: number) {
  const clamped = Math.min(Math.max(1, nextPage), totalPages.value);
  if (clamped === props.page) return;
  emit("update:page", clamped);
  emit("change", clamped, props.pageSize);
}

function onSizeChange(e: Event) {
  const nextSize = Number((e.target as HTMLSelectElement).value);
  emit("update:pageSize", nextSize);
  emit("update:page", 1);
  emit("change", 1, nextSize);
}
</script>

<template>
  <div
    class="mt-4 flex flex-wrap items-center justify-between gap-3 text-xs text-slate-600"
  >
    <div class="flex items-center gap-2">
      <span>共 {{ total }} 条</span>
      <select
        :value="pageSize"
        class="rounded-lg border border-slate-200 bg-white px-2 py-1 text-xs text-slate-700 focus:border-emerald-500 focus:outline-none"
        @change="onSizeChange"
      >
        <option v-for="s in pageSizes" :key="s" :value="s">
          {{ s }} 条/页
        </option>
      </select>
    </div>

    <div class="flex items-center gap-1.5">
      <button
        type="button"
        class="btn btn-secondary btn-sm"
        :disabled="page <= 1"
        @click="go(page - 1)"
      >
        <ChevronLeft class="h-3.5 w-3.5" />
        上一页
      </button>
      <span class="px-2 font-medium text-slate-700">
        {{ page }} / {{ totalPages }}
      </span>
      <button
        type="button"
        class="btn btn-secondary btn-sm"
        :disabled="page >= totalPages"
        @click="go(page + 1)"
      >
        下一页
        <ChevronRight class="h-3.5 w-3.5" />
      </button>
    </div>
  </div>
</template>

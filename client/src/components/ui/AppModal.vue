<script setup lang="ts">
import { computed, onBeforeUnmount, watch } from "vue";
import { X } from "lucide-vue-next";

const props = withDefaults(
  defineProps<{
    modelValue: boolean;
    title?: string;
    width?: "sm" | "md" | "lg" | "xl" | "2xl";
    closeOnOverlay?: boolean;
  }>(),
  {
    title: "",
    width: "md",
    closeOnOverlay: true
  }
);

const emit = defineEmits<{
  "update:modelValue": [value: boolean];
}>();

const maxWidthClass = computed(() => {
  switch (props.width) {
    case "sm":
      return "sm:max-w-sm";
    case "lg":
      return "sm:max-w-2xl";
    case "xl":
      return "sm:max-w-4xl";
    case "2xl":
      return "sm:max-w-5xl";
    default:
      return "sm:max-w-lg";
  }
});

function close() {
  emit("update:modelValue", false);
}

function onKeydown(e: KeyboardEvent) {
  if (e.key === "Escape" && props.modelValue) {
    close();
  }
}

watch(
  () => props.modelValue,
  val => {
    if (val) {
      window.addEventListener("keydown", onKeydown);
    } else {
      window.removeEventListener("keydown", onKeydown);
    }
  },
  { immediate: true }
);

onBeforeUnmount(() => {
  window.removeEventListener("keydown", onKeydown);
});
</script>

<template>
  <Teleport to="body">
    <div
      v-if="modelValue"
      class="fixed inset-0 z-50 flex items-end justify-center bg-slate-900/45 backdrop-blur-[1px] sm:items-center sm:p-4"
      @click.self="closeOnOverlay && close()"
    >
      <div
        role="dialog"
        aria-modal="true"
        :aria-label="title || '弹窗'"
        :class="[
          'flex max-h-[90vh] w-full flex-col overflow-hidden rounded-t-2xl bg-white shadow-xl sm:rounded-2xl',
          maxWidthClass
        ]"
      >
        <div
          class="flex shrink-0 items-center justify-between border-b border-slate-100 px-4 py-3.5 sm:px-5"
        >
          <h3 class="text-base font-semibold text-slate-900">
            <slot name="title">{{ title }}</slot>
          </h3>
          <button
            type="button"
            class="rounded-lg p-1.5 text-slate-400 hover:bg-slate-100 hover:text-slate-600"
            aria-label="关闭"
            @click="close"
          >
            <X class="h-4 w-4" />
          </button>
        </div>

        <div class="flex-1 overflow-y-auto px-4 py-4 sm:px-5">
          <slot />
        </div>

        <div
          v-if="$slots.footer"
          class="flex shrink-0 items-center justify-end gap-2 border-t border-slate-100 bg-slate-50/70 px-4 py-3 sm:px-5"
        >
          <slot name="footer" />
        </div>
      </div>
    </div>
  </Teleport>
</template>

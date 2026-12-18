<script setup lang="ts">
import { AlertTriangle } from "lucide-vue-next";
import { confirmState, resolveConfirm } from "@/utils/confirm";
</script>

<template>
  <Teleport to="body">
    <div
      v-if="confirmState.visible"
      class="fixed inset-0 z-[55] flex items-center justify-center bg-slate-900/45 p-4 backdrop-blur-[1px]"
      @click.self="resolveConfirm(false)"
    >
      <div
        role="dialog"
        aria-modal="true"
        :aria-label="confirmState.title"
        class="w-full max-w-sm rounded-2xl bg-white p-5 shadow-xl"
      >
        <div class="flex items-start gap-3">
          <div
            :class="[
              'flex h-9 w-9 shrink-0 items-center justify-center rounded-full',
              confirmState.danger
                ? 'bg-rose-100 text-rose-600'
                : 'bg-amber-100 text-amber-600'
            ]"
          >
            <AlertTriangle class="h-5 w-5" />
          </div>
          <div class="min-w-0 flex-1">
            <h4 class="text-base font-semibold text-slate-900">
              {{ confirmState.title }}
            </h4>
            <p class="mt-1.5 text-sm leading-relaxed text-slate-600">
              {{ confirmState.message }}
            </p>
          </div>
        </div>
        <div class="mt-5 flex justify-end gap-2">
          <button
            type="button"
            class="btn btn-secondary btn-sm"
            @click="resolveConfirm(false)"
          >
            {{ confirmState.cancelText }}
          </button>
          <button
            type="button"
            :class="[
              'btn btn-sm',
              confirmState.danger ? 'btn-danger' : 'btn-primary'
            ]"
            @click="resolveConfirm(true)"
          >
            {{ confirmState.confirmText }}
          </button>
        </div>
      </div>
    </div>
  </Teleport>
</template>

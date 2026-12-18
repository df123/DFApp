<script setup lang="ts">
import { useRouter } from "vue-router";
const router = useRouter();
</script>

<template>
  <div class="card mx-auto max-w-md p-8 text-center">
    <p class="text-4xl font-bold text-amber-500">403</p>
    <h1 class="mt-2 text-lg font-semibold text-slate-900">无权限访问</h1>
    <p class="mt-1 text-sm text-slate-500">抱歉，你无权访问该页面。</p>
    <button
      type="button"
      class="btn btn-primary mt-5"
      @click="router.push('/welcome')"
    >
      返回首页
    </button>
  </div>
</template>

<script setup lang="ts">
import { useRouter } from "vue-router";
const router = useRouter();
</script>

<template>
  <div class="card mx-auto max-w-md p-8 text-center">
    <p class="text-4xl font-bold text-slate-400">404</p>
    <h1 class="mt-2 text-lg font-semibold text-slate-900">页面不存在</h1>
    <p class="mt-1 text-sm text-slate-500">抱歉，你访问的页面不存在。</p>
    <button
      type="button"
      class="btn btn-primary mt-5"
      @click="router.push('/welcome')"
    >
      返回首页
    </button>
  </div>
</template>

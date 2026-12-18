<script setup lang="ts">
import { computed, ref } from "vue";
import { useRoute, useRouter } from "vue-router";
import { LogOut, MoreHorizontal, X, User } from "lucide-vue-next";
import { authStore, clearAuthSession } from "@/stores/auth";
import { getAppConfig } from "@/utils/config";
import { findNavGroupByPath, navGroups } from "@/router/navigation";
import ModuleTabs from "@/components/ui/ModuleTabs.vue";

const route = useRoute();
const router = useRouter();
const appTitle = getAppConfig().title || "DFApp";
const moreDrawerOpen = ref(false);

const activeGroup = computed(() => findNavGroupByPath(route.path));
const pageTitle = computed(
  () => (route.meta?.title as string) || activeGroup.value.title
);

const mobilePrimaryGroups = computed(() => navGroups.slice(0, 4));
const mobileMoreGroups = computed(() => navGroups.slice(4));
const isMoreActive = computed(() =>
  mobileMoreGroups.value.some(g => g.key === activeGroup.value.key)
);

function goGroup(path: string) {
  moreDrawerOpen.value = false;
  router.push(path);
}

function handleLogout() {
  moreDrawerOpen.value = false;
  clearAuthSession();
  router.push("/login");
}
</script>

<template>
  <div class="min-h-screen bg-slate-50 text-slate-900 md:flex">
    <!-- 桌面端极简左侧窄栏 -->
    <aside
      class="hidden md:sticky md:top-0 md:flex md:h-screen md:w-52 md:shrink-0 md:flex-col md:border-r md:border-slate-200/80 md:bg-white"
    >
      <div
        class="flex h-14 items-center gap-2.5 border-b border-slate-100 px-4"
      >
        <img src="/logo.svg" alt="logo" class="h-6 w-6" />
        <span class="truncate text-base font-bold tracking-tight text-slate-900">
          {{ appTitle }}
        </span>
      </div>

      <nav class="flex-1 space-y-1 overflow-y-auto px-3 py-3">
        <button
          v-for="group in navGroups"
          :key="group.key"
          type="button"
          :class="[
            'flex w-full items-center gap-2.5 rounded-xl px-3 py-2.5 text-sm font-medium transition-colors',
            activeGroup.key === group.key
              ? 'bg-emerald-50 text-emerald-700'
              : 'text-slate-600 hover:bg-slate-100/80 hover:text-slate-900'
          ]"
          @click="goGroup(group.defaultPath)"
        >
          <component :is="group.icon" class="h-4 w-4 shrink-0" />
          <span class="truncate">{{ group.title }}</span>
        </button>
      </nav>

      <div class="border-t border-slate-100 p-3">
        <div
          class="flex items-center justify-between rounded-xl bg-slate-50 px-3 py-2"
        >
          <div class="flex min-w-0 items-center gap-2">
            <div
              class="flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-emerald-100 text-emerald-700"
            >
              <User class="h-3.5 w-3.5" />
            </div>
            <span class="truncate text-xs font-medium text-slate-700">
              {{ authStore.nickname || authStore.username || "用户" }}
            </span>
          </div>
          <button
            type="button"
            title="退出登录"
            class="rounded-lg p-1.5 text-slate-400 hover:bg-slate-200/70 hover:text-rose-600"
            @click="handleLogout"
          >
            <LogOut class="h-3.5 w-3.5" />
          </button>
        </div>
      </div>
    </aside>

    <!-- 主内容区域 -->
    <div class="flex min-w-0 flex-1 flex-col pb-16 md:pb-0">
      <!-- 移动端紧凑顶栏 -->
      <header
        class="sticky top-0 z-30 flex h-12 items-center justify-between border-b border-slate-200/80 bg-white/95 px-4 backdrop-blur-xs md:hidden"
      >
        <div class="flex min-w-0 items-center gap-2">
          <img src="/logo.svg" alt="logo" class="h-5 w-5 shrink-0" />
          <span class="truncate text-sm font-semibold text-slate-900">
            {{ pageTitle }}
          </span>
        </div>
        <div class="flex items-center gap-2">
          <span class="text-xs text-slate-500">
            {{ authStore.nickname || authStore.username }}
          </span>
          <button
            type="button"
            aria-label="退出登录"
            class="rounded-lg p-1.5 text-slate-500 hover:bg-slate-100"
            @click="handleLogout"
          >
            <LogOut class="h-4 w-4" />
          </button>
        </div>
      </header>

      <ModuleTabs />

      <main class="mx-auto w-full max-w-7xl flex-1 p-3 sm:p-5 lg:p-6">
        <router-view />
      </main>
    </div>

    <!-- 移动端底部 Tab 栏 -->
    <nav
      class="fixed inset-x-0 bottom-0 z-30 grid grid-cols-5 border-t border-slate-200 bg-white/95 pb-[env(safe-area-inset-bottom)] backdrop-blur-xs md:hidden"
    >
      <button
        v-for="group in mobilePrimaryGroups"
        :key="group.key"
        type="button"
        :class="[
          'flex flex-col items-center justify-center gap-0.5 py-2 text-[11px] font-medium',
          activeGroup.key === group.key
            ? 'text-emerald-600'
            : 'text-slate-500'
        ]"
        @click="goGroup(group.defaultPath)"
      >
        <component :is="group.icon" class="h-5 w-5" />
        <span>{{ group.title }}</span>
      </button>

      <button
        type="button"
        :class="[
          'flex flex-col items-center justify-center gap-0.5 py-2 text-[11px] font-medium',
          isMoreActive || moreDrawerOpen ? 'text-emerald-600' : 'text-slate-500'
        ]"
        @click="moreDrawerOpen = true"
      >
        <MoreHorizontal class="h-5 w-5" />
        <span>更多</span>
      </button>
    </nav>

    <!-- 移动端“更多”功能抽屉 -->
    <Teleport to="body">
      <div
        v-if="moreDrawerOpen"
        class="fixed inset-0 z-50 flex items-end bg-slate-900/45 md:hidden"
        @click.self="moreDrawerOpen = false"
      >
        <div class="w-full rounded-t-2xl bg-white p-4 pb-8 shadow-xl">
          <div class="mb-3 flex items-center justify-between">
            <span class="text-sm font-semibold text-slate-900">更多功能</span>
            <button
              type="button"
              class="rounded-lg p-1 text-slate-400 hover:bg-slate-100"
              @click="moreDrawerOpen = false"
            >
              <X class="h-4 w-4" />
            </button>
          </div>
          <div class="grid grid-cols-3 gap-2.5">
            <button
              v-for="group in mobileMoreGroups"
              :key="group.key"
              type="button"
              :class="[
                'flex flex-col items-center justify-center gap-1.5 rounded-xl border p-3 text-xs font-medium',
                activeGroup.key === group.key
                  ? 'border-emerald-200 bg-emerald-50 text-emerald-700'
                  : 'border-slate-200 bg-slate-50/70 text-slate-700'
              ]"
              @click="goGroup(group.defaultPath)"
            >
              <component :is="group.icon" class="h-5 w-5" />
              <span>{{ group.title }}</span>
            </button>
          </div>
        </div>
      </div>
    </Teleport>
  </div>
</template>

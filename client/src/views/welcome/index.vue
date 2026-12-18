<script setup lang="ts">
import { onMounted, ref } from "vue";
import { useRouter } from "vue-router";
import {
  Wallet,
  Car,
  Ticket,
  Download,
  Send,
  Settings,
  HardDrive
} from "lucide-vue-next";
import { configurationApi } from "@/api/configuration";
import { authStore, hasPerms } from "@/stores/auth";

const router = useRouter();
const remainingDiskSpace = ref("");
const diskLoading = ref(false);
const canReadDisk = hasPerms("DFApp.ConfigurationInfo");

const shortcuts = [
  {
    title: "记账管理",
    desc: "记录日常支出、管理分类与月度趋势",
    path: "/bookkeeping/expenditure",
    icon: Wallet,
    tone: "bg-emerald-50 text-emerald-700"
  },
  {
    title: "电车管理",
    desc: "车辆台账、充电/成本记录与油电对比",
    path: "/electric-vehicle/vehicles",
    icon: Car,
    tone: "bg-sky-50 text-sky-700"
  },
  {
    title: "彩票管理",
    desc: "购买记录、开奖同步、统计分析与选号模拟",
    path: "/lottery/buy",
    icon: Ticket,
    tone: "bg-amber-50 text-amber-700"
  },
  {
    title: "下载与订阅",
    desc: "Aria2 实时下载监控、RSS 镜像与关键词过滤",
    path: "/download-subscription/aria2",
    icon: Download,
    tone: "bg-indigo-50 text-indigo-700"
  },
  {
    title: "Telegram",
    desc: "会话登录、媒体归档统计与外链分享",
    path: "/telegram/media",
    icon: Send,
    tone: "bg-cyan-50 text-cyan-700"
  },
  {
    title: "系统管理",
    desc: "系统配置、动态 IP、文件上传、日志与账号权限",
    path: "/system/configuration",
    icon: Settings,
    tone: "bg-slate-100 text-slate-700"
  }
];

onMounted(async () => {
  if (!canReadDisk) return;
  diskLoading.value = true;
  try {
    remainingDiskSpace.value = await configurationApi.getRemainingDiskSpace();
  } catch {
    remainingDiskSpace.value = "";
  } finally {
    diskLoading.value = false;
  }
});
</script>

<template>
  <div class="space-y-5">
    <section
      class="card bg-gradient-to-r from-emerald-600 to-teal-600 p-5 text-white sm:p-6"
    >
      <div class="flex flex-wrap items-center justify-between gap-4">
        <div>
          <p class="text-xs font-medium text-emerald-100">
            你好，{{ authStore.nickname || authStore.username || "朋友" }}
          </p>
          <h1 class="mt-1 text-xl font-bold sm:text-2xl">欢迎使用应用程序</h1>
          <p class="mt-1 text-sm text-emerald-50/90">
            DFApp 个人记账与效率工具集已就绪。
          </p>
        </div>

        <div
          v-if="canReadDisk"
          class="flex items-center gap-3 rounded-xl bg-white/15 px-4 py-2.5 backdrop-blur-xs"
        >
          <HardDrive class="h-5 w-5 text-emerald-100" />
          <div>
            <div class="text-[11px] text-emerald-100">剩余磁盘空间</div>
            <div class="text-sm font-semibold">
              {{
                diskLoading
                  ? "获取中..."
                  : remainingDiskSpace || "暂无数据"
              }}
            </div>
          </div>
        </div>
      </div>
    </section>

    <section class="grid grid-cols-1 gap-3.5 sm:grid-cols-2 lg:grid-cols-3">
      <button
        v-for="item in shortcuts"
        :key="item.path"
        type="button"
        class="card group flex items-start gap-3.5 p-4 text-left transition hover:border-emerald-300 hover:shadow-sm"
        @click="router.push(item.path)"
      >
        <div
          :class="[
            'flex h-10 w-10 shrink-0 items-center justify-center rounded-xl',
            item.tone
          ]"
        >
          <component :is="item.icon" class="h-5 w-5" />
        </div>
        <div class="min-w-0 flex-1">
          <h2
            class="text-sm font-semibold text-slate-900 group-hover:text-emerald-700"
          >
            {{ item.title }}
          </h2>
          <p class="mt-1 text-xs leading-relaxed text-slate-500">
            {{ item.desc }}
          </p>
        </div>
      </button>
    </section>
  </div>
</template>

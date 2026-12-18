<script setup lang="ts">
import { ref, onMounted, onUnmounted, nextTick } from "vue";
import { Download, RefreshCw } from "lucide-vue-next";
import { useLogViewerApi } from "@/api/logViewer";
import type { LogFileInfoDto } from "@/types/business";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { formatDateTime, formatFileSize } from "@/utils/format";
import { toast, extractErrorMessage } from "@/utils/toast";

const logViewerApi = useLogViewerApi();

const logFiles = ref<LogFileInfoDto[]>([]);
const currentFile = ref("");
const logContent = ref("");
const loadingFiles = ref(false);
const loadingContent = ref(false);
const autoRefresh = ref(false);
let autoRefreshInterval: number | null = null;
const logContentRef = ref<HTMLElement | null>(null);

async function loadLogFiles() {
  loadingFiles.value = true;
  try {
    logFiles.value = (await logViewerApi.getLogFiles()) || [];
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载日志文件列表失败"));
  } finally {
    loadingFiles.value = false;
  }
}

async function loadLogContent(fileName: string, isTail = true) {
  if (!fileName) return;
  loadingContent.value = true;
  try {
    logContent.value = await logViewerApi.getLogContent(fileName, isTail);
    if (logContent.value) {
      await nextTick();
      if (logContentRef.value) {
        logContentRef.value.scrollTop = logContentRef.value.scrollHeight;
      }
    }
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载日志内容失败"));
  } finally {
    loadingContent.value = false;
  }
}

function selectFile(fileName: string) {
  currentFile.value = fileName;
  loadLogContent(fileName);
}

function toggleAutoRefresh() {
  if (autoRefreshInterval) {
    window.clearInterval(autoRefreshInterval);
    autoRefreshInterval = null;
  }
  if (autoRefresh.value && currentFile.value) {
    autoRefreshInterval = window.setInterval(() => {
      loadLogContent(currentFile.value);
    }, 2000);
  }
}

onMounted(() => {
  loadLogFiles();
});

onUnmounted(() => {
  if (autoRefreshInterval) {
    window.clearInterval(autoRefreshInterval);
  }
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">日志查看器</h1>
    </div>

    <div class="card-body">
      <div class="grid grid-cols-1 gap-4 lg:grid-cols-12">
        <div
          class="flex flex-col rounded-xl border border-slate-200 lg:col-span-4 lg:h-[70vh]"
        >
          <div
            class="border-b border-slate-100 px-3.5 py-2.5 text-sm font-semibold text-slate-800"
          >
            日志文件
          </div>
          <div class="flex-1 overflow-y-auto">
            <AppLoading v-if="loadingFiles" />
            <AppEmpty v-else-if="logFiles.length === 0" text="没有找到日志文件" />
            <div v-else class="divide-y divide-slate-100">
              <div
                v-for="file in logFiles"
                :key="file.name"
                :class="[
                  'flex cursor-pointer items-center justify-between px-3.5 py-2.5 transition-colors',
                  currentFile === file.name
                    ? 'bg-emerald-50 text-emerald-900'
                    : 'hover:bg-slate-50'
                ]"
                @click="selectFile(file.name)"
              >
                <div class="min-w-0 flex-1">
                  <div class="truncate text-xs font-medium">{{ file.name }}</div>
                  <div class="mt-0.5 flex gap-3 text-[11px] text-slate-400">
                    <span>{{ formatFileSize(file.size) }}</span>
                    <span>{{ formatDateTime(file.lastModified) }}</span>
                  </div>
                </div>
                <button
                  type="button"
                  title="下载"
                  class="ml-2 rounded p-1 text-slate-400 hover:bg-slate-200/70 hover:text-slate-700"
                  @click.stop="logViewerApi.downloadLogFile(file.name)"
                >
                  <Download class="h-3.5 w-3.5" />
                </button>
              </div>
            </div>
          </div>
        </div>

        <div
          class="flex flex-col rounded-xl border border-slate-200 lg:col-span-8 lg:h-[70vh]"
        >
          <div
            class="flex flex-wrap items-center justify-between gap-2 border-b border-slate-100 px-3.5 py-2.5"
          >
            <span class="truncate text-sm font-semibold text-slate-800">
              {{ currentFile || "选择日志文件" }}
            </span>
            <div class="flex items-center gap-3">
              <label class="inline-flex items-center gap-1.5 text-xs text-slate-600">
                <input
                  v-model="autoRefresh"
                  type="checkbox"
                  class="h-4 w-4 accent-emerald-600"
                  @change="toggleAutoRefresh"
                />
                实时更新
              </label>
              <button
                type="button"
                class="btn btn-primary btn-sm"
                :disabled="!currentFile"
                @click="loadLogContent(currentFile)"
              >
                <RefreshCw class="h-3.5 w-3.5" />
                刷新
              </button>
            </div>
          </div>

          <div class="flex-1 overflow-hidden p-3">
            <AppLoading v-if="loadingContent && !logContent" />
            <pre
              v-else-if="logContent"
              ref="logContentRef"
              class="h-full max-h-[60vh] overflow-y-auto rounded-lg bg-slate-900 p-3 font-mono text-xs leading-relaxed whitespace-pre-wrap break-all text-slate-100 lg:max-h-none"
              >{{ logContent }}</pre
            >
            <AppEmpty v-else text="请选择日志文件查看内容" />
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

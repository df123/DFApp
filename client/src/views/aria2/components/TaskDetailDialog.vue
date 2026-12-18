<script setup lang="ts">
import { ref, computed, watch } from "vue";
import { useAria2Api } from "@/api/aria2";
import type { Aria2TaskDetailDto } from "@/types/business";
import AppModal from "@/components/ui/AppModal.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";

const props = defineProps<{
  modelValue: boolean;
  gid: string;
}>();

const emit = defineEmits<{
  "update:modelValue": [value: boolean];
}>();

const aria2Api = useAria2Api();
const loading = ref(false);
const taskDetail = ref<Aria2TaskDetailDto | null>(null);

const visible = computed({
  get: () => props.modelValue,
  set: val => emit("update:modelValue", val)
});

async function loadPeerCountries() {
  if (!taskDetail.value?.peers) return;
  try {
    const ips = taskDetail.value.peers.map(peer => peer.ip);
    const data = await aria2Api.getIpGeolocation(ips);
    data.forEach((item: any, index: number) => {
      if (item.status === "success") {
        taskDetail.value!.peers[index].country = item.country || "";
        taskDetail.value!.peers[index].city = item.city || "";
      } else {
        taskDetail.value!.peers[index].country = "未知";
        taskDetail.value!.peers[index].city = "";
      }
    });
  } catch {
    taskDetail.value.peers.forEach(peer => {
      peer.country = "未知";
      peer.city = "";
    });
  }
}

async function loadTaskDetail() {
  if (!props.gid) return;
  loading.value = true;
  try {
    taskDetail.value = await aria2Api.getTaskDetail(props.gid);
    if (taskDetail.value.peers && taskDetail.value.peers.length > 0) {
      await loadPeerCountries();
    }
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取任务详情失败"));
  } finally {
    loading.value = false;
  }
}

watch(
  () => props.modelValue,
  newVal => {
    if (newVal && props.gid) {
      loadTaskDetail();
    }
  },
  { immediate: true }
);

function formatBytes(bytes: number): string {
  if (!bytes) return "0 B";
  const k = 1024;
  const sizes = ["B", "KB", "MB", "GB", "TB"];
  const i = Math.floor(Math.log(bytes) / Math.log(k));
  return `${Math.round((bytes / Math.pow(k, i)) * 100) / 100} ${sizes[i]}`;
}

function formatSpeed(speed: number): string {
  return `${formatBytes(speed)}/s`;
}

const getProgressPercentage = computed(() => {
  if (!taskDetail.value || taskDetail.value.totalLength === 0) return 0;
  return Math.round(
    (taskDetail.value.completedLength / taskDetail.value.totalLength) * 100
  );
});

function getFileProgress(file: any): number {
  if (!file.length) return 0;
  return Math.round((file.completedLength / file.length) * 100);
}

function getStatusText(status: string): string {
  const map: Record<string, string> = {
    active: "下载中",
    waiting: "等待中",
    paused: "已暂停",
    error: "错误",
    complete: "已完成",
    removed: "已移除"
  };
  return map[status] || status;
}

function getStatusVariant(status: string) {
  const map: Record<string, any> = {
    active: "primary",
    waiting: "neutral",
    paused: "warning",
    error: "danger",
    complete: "success",
    removed: "neutral"
  };
  return map[status] || "neutral";
}
</script>

<template>
  <AppModal
    v-model="visible"
    :title="taskDetail?.btName || '下载任务详情'"
    width="2xl"
  >
    <AppLoading v-if="loading && !taskDetail" />

    <div v-else-if="taskDetail" class="space-y-4">
      <div class="rounded-xl border border-slate-200 p-4">
        <h4 class="mb-3 text-sm font-semibold text-slate-800">基本信息</h4>
        <div class="grid grid-cols-1 gap-2.5 text-sm sm:grid-cols-2">
          <div>GID：{{ taskDetail.gid }}</div>
          <div>
            状态：
            <AppBadge :variant="getStatusVariant(taskDetail.status)">
              {{ getStatusText(taskDetail.status) }}
            </AppBadge>
          </div>
          <div>文件大小：{{ formatBytes(taskDetail.totalLength) }}</div>
          <div>
            已完成：{{ formatBytes(taskDetail.completedLength) }} ({{
              getProgressPercentage
            }}%)
          </div>
          <div>下载速度：{{ formatSpeed(taskDetail.downloadSpeed) }}</div>
          <div>上传速度：{{ formatSpeed(taskDetail.uploadSpeed) }}</div>
          <div>已上传：{{ formatBytes(taskDetail.uploadedLength) }}</div>
          <div>
            分享率：
            <AppBadge
              :variant="taskDetail.shareRatio >= 1 ? 'success' : 'warning'"
            >
              {{ taskDetail.shareRatio.toFixed(2) }}
            </AppBadge>
          </div>
          <div v-if="taskDetail.connections">
            连接数：{{ taskDetail.connections }}
          </div>
          <div class="sm:col-span-2">
            保存路径：{{ taskDetail.dir || "-" }}
          </div>
        </div>
      </div>

      <div class="rounded-xl border border-slate-200 p-4">
        <h4 class="mb-3 text-sm font-semibold text-slate-800">
          文件列表 ({{ taskDetail.files.length }})
        </h4>
        <div class="table-wrap max-h-72">
          <table class="data-table">
            <thead>
              <tr>
                <th>#</th>
                <th>文件名</th>
                <th>大小</th>
                <th>已完成</th>
                <th>进度</th>
                <th>选中</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="file in taskDetail.files" :key="file.index">
                <td>{{ file.index }}</td>
                <td class="max-w-xs truncate">{{ file.path }}</td>
                <td class="whitespace-nowrap">{{ formatBytes(file.length) }}</td>
                <td class="whitespace-nowrap">
                  {{ formatBytes(file.completedLength) }}
                </td>
                <td class="w-32">
                  <div class="flex items-center gap-2">
                    <div class="h-2 flex-1 rounded-full bg-slate-200">
                      <div
                        class="h-2 rounded-full bg-emerald-600"
                        :style="{ width: `${getFileProgress(file)}%` }"
                      />
                    </div>
                    <span class="text-xs">{{ getFileProgress(file) }}%</span>
                  </div>
                </td>
                <td>
                  <AppBadge :variant="file.selected ? 'success' : 'neutral'">
                    {{ file.selected ? "是" : "否" }}
                  </AppBadge>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <div class="rounded-xl border border-slate-200 p-4">
        <h4 class="mb-3 text-sm font-semibold text-slate-800">
          连接的 Peers ({{ taskDetail.peers.length }})
        </h4>
        <div class="table-wrap max-h-80">
          <table class="data-table">
            <thead>
              <tr>
                <th>IP地址</th>
                <th>端口</th>
                <th>国家</th>
                <th>城市</th>
                <th>进度</th>
                <th>下载速度</th>
                <th>上传速度</th>
                <th>类型</th>
                <th>状态</th>
              </tr>
            </thead>
            <tbody>
              <tr
                v-for="(peer, idx) in taskDetail.peers"
                :key="`${peer.ip}-${peer.port}-${idx}`"
              >
                <td>{{ peer.ip }}</td>
                <td>{{ peer.port }}</td>
                <td>{{ peer.country || "查询中..." }}</td>
                <td>{{ peer.city || "-" }}</td>
                <td>{{ (peer.progress * 100).toFixed(1) }}%</td>
                <td class="whitespace-nowrap">
                  {{ formatSpeed(peer.downloadSpeed) }}
                </td>
                <td class="whitespace-nowrap">
                  {{ formatSpeed(peer.uploadSpeed) }}
                </td>
                <td>
                  <AppBadge :variant="peer.seeder ? 'success' : 'info'">
                    {{ peer.seeder ? "做种者" : "下载者" }}
                  </AppBadge>
                </td>
                <td>
                  <AppBadge variant="neutral">
                    {{ peer.peerChoking ? "阻塞" : "未阻塞" }}
                  </AppBadge>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </div>

    <template #footer>
      <button type="button" class="btn btn-secondary" @click="visible = false">
        关闭
      </button>
      <button type="button" class="btn btn-primary" @click="loadTaskDetail">
        刷新
      </button>
    </template>
  </AppModal>
</template>

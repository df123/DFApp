<script setup lang="ts">
import { ref, reactive, computed, onMounted, onUnmounted } from "vue";
import {
  RefreshCw,
  Plus,
  Pause,
  Play,
  Square,
  Trash2,
  Upload
} from "lucide-vue-next";
import * as signalR from "@microsoft/signalr";
import { useAria2Api } from "@/api/aria2";
import type {
  Aria2GlobalStatDto,
  Aria2TaskDto,
  Aria2ConnectionStatusDto,
  TorrentFileItemDto,
  BatchAddTorrentRequestDto,
  BatchAddUriRequestDto
} from "@/types/business";
import TaskDetailDialog from "./components/TaskDetailDialog.vue";
import AppModal from "@/components/ui/AppModal.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";

const aria2Api = useAria2Api();

const statusLoading = ref(false);
const tasksLoading = ref(false);
const addLoading = ref(false);
const addTaskDialogVisible = ref(false);
const addTaskTab = ref<"uri" | "torrent">("uri");
const activeTab = ref<"active" | "waiting" | "stopped">("active");

const connectionStatus = ref<Aria2ConnectionStatusDto>({ isConnected: false });
const globalStat = ref<Aria2GlobalStatDto | null>(null);
const activeTasks = ref<Aria2TaskDto[]>([]);
const waitingTasks = ref<Aria2TaskDto[]>([]);
const stoppedTasks = ref<Aria2TaskDto[]>([]);
const selectedGids = ref<string[]>([]);

const addTaskForm = reactive({
  urlsText: "",
  savePath: "",
  videoOnly: true,
  enableKeywordFilter: true
});

const torrentForm = reactive({ savePath: "" });
const torrentFiles = ref<File[]>([]);

const detailDialogVisible = ref(false);
const selectedGid = ref("");

let hubConnection: signalR.HubConnection | null = null;

const displayTasks = computed(() => {
  switch (activeTab.value) {
    case "active":
      return activeTasks.value;
    case "waiting":
      return waitingTasks.value;
    case "stopped":
      return stoppedTasks.value;
    default:
      return [];
  }
});

const allowSignalRUpdate = computed(() => selectedGids.value.length === 0);

async function refreshGlobalStat() {
  try {
    globalStat.value = await aria2Api.getGlobalStat();
  } catch {
    // 忽略统计读取异常
  }
}

async function refreshConnectionStatus() {
  statusLoading.value = true;
  try {
    connectionStatus.value = await aria2Api.getConnectionStatus();
    if (connectionStatus.value.isConnected) {
      await refreshGlobalStat();
    }
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取连接状态失败"));
  } finally {
    statusLoading.value = false;
  }
}

async function refreshTasks() {
  tasksLoading.value = true;
  try {
    const [active, waiting, stopped] = await Promise.all([
      aria2Api.getActiveTasks(),
      aria2Api.getWaitingTasks(),
      aria2Api.getStoppedTasks(0, 100)
    ]);
    activeTasks.value = active || [];
    waitingTasks.value = waiting || [];
    stoppedTasks.value = stopped || [];
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取任务列表失败"));
  } finally {
    tasksLoading.value = false;
  }
}

function onTorrentFilesChange(e: Event) {
  const input = e.target as HTMLInputElement;
  if (!input.files) return;
  const list = Array.from(input.files).filter(f => f.name.endsWith(".torrent"));
  if (list.length !== input.files.length) {
    toast.warning("仅支持 .torrent 格式文件，其余文件已忽略");
  }
  torrentFiles.value = list;
}

function fileToBase64(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.readAsDataURL(file);
    reader.onload = () => {
      const result = reader.result as string;
      resolve(result.split(",")[1]);
    };
    reader.onerror = err => reject(err);
  });
}

function resetAddForm() {
  addTaskForm.urlsText = "";
  addTaskForm.savePath = "";
  addTaskForm.videoOnly = true;
  addTaskForm.enableKeywordFilter = true;
  torrentForm.savePath = "";
  torrentFiles.value = [];
  addTaskTab.value = "uri";
}

async function handleAddDownload() {
  if (addTaskTab.value === "uri") {
    const urls = addTaskForm.urlsText
      .split("\n")
      .map(u => u.trim())
      .filter(Boolean);
    if (urls.length === 0) {
      toast.warning("请输入有效的下载链接");
      return;
    }

    addLoading.value = true;
    try {
      const request: BatchAddUriRequestDto = {
        urls,
        savePath: addTaskForm.savePath || undefined,
        videoOnly: addTaskForm.videoOnly,
        enableKeywordFilter: addTaskForm.enableKeywordFilter
      };
      const gids = await aria2Api.batchAddUri(request);
      toast.success(`已成功添加 ${gids.length} 个下载任务`);
      addTaskDialogVisible.value = false;
      resetAddForm();
      await refreshTasks();
    } catch (error) {
      toast.error(extractErrorMessage(error, "添加下载任务失败"));
    } finally {
      addLoading.value = false;
    }
  } else {
    if (torrentFiles.value.length === 0) {
      toast.warning("请选择种子文件");
      return;
    }

    addLoading.value = true;
    try {
      const torrentItems: TorrentFileItemDto[] = [];
      for (const file of torrentFiles.value) {
        torrentItems.push({
          torrentData: await fileToBase64(file),
          fileName: file.name
        });
      }
      const request: BatchAddTorrentRequestDto = {
        torrents: torrentItems,
        savePath: torrentForm.savePath || undefined
      };
      const gids = await aria2Api.batchAddTorrent(request);
      toast.success(`已成功添加 ${gids.length} 个种子文件下载任务`);
      addTaskDialogVisible.value = false;
      resetAddForm();
      await refreshTasks();
    } catch (error) {
      toast.error(extractErrorMessage(error, "添加种子文件下载任务失败"));
    } finally {
      addLoading.value = false;
    }
  }
}

function toggleSelect(gid: string) {
  const idx = selectedGids.value.indexOf(gid);
  if (idx === -1) {
    selectedGids.value.push(gid);
  } else {
    selectedGids.value.splice(idx, 1);
  }
}

function toggleSelectAll(e: Event) {
  const checked = (e.target as HTMLInputElement).checked;
  selectedGids.value = checked ? displayTasks.value.map(t => t.gid) : [];
}

async function handlePauseSelected() {
  if (selectedGids.value.length === 0) return;
  try {
    await aria2Api.pauseTasks({ gids: selectedGids.value });
    toast.success(`已暂停 ${selectedGids.value.length} 个任务`);
    selectedGids.value = [];
    await refreshTasks();
  } catch (error) {
    toast.error(extractErrorMessage(error, "暂停任务失败"));
  }
}

async function handleUnpauseSelected() {
  if (selectedGids.value.length === 0) return;
  try {
    await aria2Api.unpauseTasks({ gids: selectedGids.value });
    toast.success(`已恢复 ${selectedGids.value.length} 个任务`);
    selectedGids.value = [];
    await refreshTasks();
  } catch (error) {
    toast.error(extractErrorMessage(error, "恢复任务失败"));
  }
}

async function handleStopSelected() {
  if (selectedGids.value.length === 0) return;
  const ok = await confirmDialog({
    title: "停止确认",
    message: `确定要停止选中的 ${selectedGids.value.length} 个任务吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await aria2Api.stopTasks({ gids: selectedGids.value });
    toast.success(`已停止 ${selectedGids.value.length} 个任务`);
    selectedGids.value = [];
    await refreshTasks();
  } catch (error) {
    toast.error(extractErrorMessage(error, "停止任务失败"));
  }
}

async function handleRemoveSelected() {
  if (selectedGids.value.length === 0) return;
  const ok = await confirmDialog({
    title: "删除确认",
    message: `确定要删除选中的 ${selectedGids.value.length} 个任务吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await aria2Api.removeTasks({ gids: selectedGids.value });
    toast.success(`已删除 ${selectedGids.value.length} 个任务`);
    selectedGids.value = [];
    await refreshTasks();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除任务失败"));
  }
}

async function handlePauseTask(gid: string) {
  try {
    await aria2Api.pauseTasks({ gids: [gid] });
    toast.success("任务已暂停");
    await refreshTasks();
  } catch (error) {
    toast.error(extractErrorMessage(error, "暂停任务失败"));
  }
}

async function handleUnpauseTask(gid: string) {
  try {
    await aria2Api.unpauseTasks({ gids: [gid] });
    toast.success("任务已恢复");
    await refreshTasks();
  } catch (error) {
    toast.error(extractErrorMessage(error, "恢复任务失败"));
  }
}

async function handleStopTask(gid: string) {
  const ok = await confirmDialog({
    title: "停止确认",
    message: "确定要停止此任务吗？",
    danger: true
  });
  if (!ok) return;

  try {
    await aria2Api.stopTasks({ gids: [gid] });
    toast.success("任务已停止");
    await refreshTasks();
  } catch (error) {
    toast.error(extractErrorMessage(error, "停止任务失败"));
  }
}

async function handleRemoveTask(gid: string) {
  const ok = await confirmDialog({
    title: "删除确认",
    message: "确定要删除此任务吗？",
    danger: true
  });
  if (!ok) return;

  try {
    await aria2Api.removeTasks({ gids: [gid] });
    toast.success("任务已删除");
    await refreshTasks();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除任务失败"));
  }
}

function handleViewDetail(gid: string) {
  selectedGid.value = gid;
  detailDialogVisible.value = true;
}

function formatBytes(bytes: number): string {
  if (!bytes) return "0 B";
  const k = 1024;
  const sizes = ["B", "KB", "MB", "GB", "TB"];
  const i = Math.floor(Math.log(bytes) / Math.log(k));
  return `${Math.round((bytes / Math.pow(k, i)) * 100) / 100} ${sizes[i]}`;
}

function formatSpeed(speed: string | number): string {
  const speedNum =
    typeof speed === "string" ? Number.parseInt(speed, 10) || 0 : speed || 0;
  return `${formatBytes(speedNum)}/s`;
}

function getFileName(task: Aria2TaskDto): string {
  if (task.files && task.files.length > 0) {
    return task.files[0].path.split("/").pop() || task.files[0].path;
  }
  return task.gid;
}

function getProgress(task: Aria2TaskDto): number {
  if (!task.totalLength) return 0;
  return Math.round((task.completedLength / task.totalLength) * 100);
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

async function startSignalRConnection() {
  try {
    hubConnection = new signalR.HubConnectionBuilder()
      .withUrl("/hubs/aria2", {
        accessTokenFactory: () => sessionStorage.getItem("access_token") ?? ""
      })
      .withAutomaticReconnect()
      .build();

    hubConnection.on("ReceiveGlobalStat", (stat: Aria2GlobalStatDto) => {
      globalStat.value = stat;
    });

    hubConnection.on("ReceiveActiveTasks", (tasks: Aria2TaskDto[]) => {
      if (allowSignalRUpdate.value) activeTasks.value = tasks;
    });

    hubConnection.on("ReceiveWaitingTasks", (tasks: Aria2TaskDto[]) => {
      if (allowSignalRUpdate.value) waitingTasks.value = tasks;
    });

    hubConnection.on("ReceiveStoppedTasks", (tasks: Aria2TaskDto[]) => {
      if (allowSignalRUpdate.value) stoppedTasks.value = tasks;
    });

    await hubConnection.start();
    await hubConnection.invoke("JoinMonitorGroup");
  } catch (error) {
    console.error("SignalR 连接失败:", error);
  }
}

async function stopSignalRConnection() {
  if (!hubConnection) return;
  try {
    await hubConnection.invoke("LeaveMonitorGroup");
    await hubConnection.stop();
  } catch {
    // 忽略关闭异常
  }
}

onMounted(async () => {
  await refreshConnectionStatus();
  await refreshTasks();
  await refreshGlobalStat();
  await startSignalRConnection();
});

onUnmounted(async () => {
  await stopSignalRConnection();
});
</script>

<template>
  <div class="space-y-4">
    <div class="card">
      <div class="card-header">
        <h1 class="card-title">Aria2 服务状态</h1>
        <button
          type="button"
          class="btn btn-secondary btn-sm"
          :disabled="statusLoading"
          @click="refreshConnectionStatus"
        >
          <RefreshCw class="h-3.5 w-3.5" :class="{ 'animate-spin': statusLoading }" />
          刷新
        </button>
      </div>
      <div
        class="card-body grid grid-cols-2 gap-3 text-sm sm:grid-cols-3 lg:grid-cols-6"
      >
        <div>
          <span class="text-slate-400">连接状态：</span>
          <AppBadge
            :variant="connectionStatus.isConnected ? 'success' : 'danger'"
          >
            {{ connectionStatus.isConnected ? "已连接" : "未连接" }}
          </AppBadge>
        </div>
        <div v-if="connectionStatus.version">
          <span class="text-slate-400">版本：</span>
          <span class="font-medium">{{ connectionStatus.version }}</span>
        </div>
        <div v-if="globalStat">
          <span class="text-slate-400">下载：</span>
          <span class="font-medium text-emerald-700">
            {{ formatSpeed(globalStat.downloadSpeed) }}
          </span>
        </div>
        <div v-if="globalStat">
          <span class="text-slate-400">上传：</span>
          <span class="font-medium text-sky-700">
            {{ formatSpeed(globalStat.uploadSpeed) }}
          </span>
        </div>
        <div>
          <span class="text-slate-400">活跃 / 等待 / 停止：</span>
          <span class="font-medium">
            {{ globalStat?.activeCount || activeTasks.length }} /
            {{ globalStat?.waitingCount || waitingTasks.length }} /
            {{ globalStat?.stoppedTotal || stoppedTasks.length }}
          </span>
        </div>
      </div>
    </div>

    <div class="card">
      <div class="card-header">
        <h2 class="card-title">下载任务</h2>
        <div class="flex flex-wrap items-center gap-2">
          <button
            type="button"
            class="btn btn-primary btn-sm"
            @click="addTaskDialogVisible = true"
          >
            <Plus class="h-3.5 w-3.5" />
            添加下载任务
          </button>
          <div class="inline-flex rounded-lg border border-slate-200 p-0.5">
            <button
              type="button"
              :class="[
                'rounded-md px-2.5 py-1 text-xs font-medium',
                activeTab === 'active'
                  ? 'bg-emerald-600 text-white'
                  : 'text-slate-600'
              ]"
              @click="activeTab = 'active'; selectedGids = []"
            >
              活跃 ({{ activeTasks.length }})
            </button>
            <button
              type="button"
              :class="[
                'rounded-md px-2.5 py-1 text-xs font-medium',
                activeTab === 'waiting'
                  ? 'bg-emerald-600 text-white'
                  : 'text-slate-600'
              ]"
              @click="activeTab = 'waiting'; selectedGids = []"
            >
              等待 ({{ waitingTasks.length }})
            </button>
            <button
              type="button"
              :class="[
                'rounded-md px-2.5 py-1 text-xs font-medium',
                activeTab === 'stopped'
                  ? 'bg-emerald-600 text-white'
                  : 'text-slate-600'
              ]"
              @click="activeTab = 'stopped'; selectedGids = []"
            >
              已停止 ({{ stoppedTasks.length }})
            </button>
          </div>
          <button
            type="button"
            class="btn btn-secondary btn-sm"
            :disabled="tasksLoading"
            @click="refreshTasks"
          >
            <RefreshCw class="h-3.5 w-3.5" />
            刷新
          </button>
        </div>
      </div>

      <div class="card-body space-y-3">
        <div
          v-if="selectedGids.length > 0"
          class="flex flex-wrap items-center gap-2 rounded-xl bg-slate-100 p-3 text-sm"
        >
          <span class="font-medium text-slate-700">
            已选择 {{ selectedGids.length }} 个任务
          </span>
          <template v-if="activeTab !== 'stopped'">
            <button
              type="button"
              class="btn btn-warning btn-sm"
              @click="handlePauseSelected"
            >
              <Pause class="h-3.5 w-3.5" />
              暂停
            </button>
            <button
              type="button"
              class="btn btn-primary btn-sm"
              @click="handleUnpauseSelected"
            >
              <Play class="h-3.5 w-3.5" />
              恢复
            </button>
            <button
              type="button"
              class="btn btn-danger btn-sm"
              @click="handleStopSelected"
            >
              <Square class="h-3.5 w-3.5" />
              停止
            </button>
          </template>
          <button
            v-else
            type="button"
            class="btn btn-danger btn-sm"
            @click="handleRemoveSelected"
          >
            <Trash2 class="h-3.5 w-3.5" />
            删除
          </button>
        </div>

        <AppLoading v-if="tasksLoading" />
        <AppEmpty v-else-if="displayTasks.length === 0" />

        <div v-else class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th class="w-10">
                  <input
                    type="checkbox"
                    class="h-4 w-4 accent-emerald-600"
                    :checked="
                      displayTasks.length > 0 &&
                      selectedGids.length === displayTasks.length
                    "
                    @change="toggleSelectAll"
                  />
                </th>
                <th>GID</th>
                <th>文件名</th>
                <th>大小</th>
                <th>进度</th>
                <th>下载速度</th>
                <th>上传速度</th>
                <th>状态</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in displayTasks" :key="row.gid">
                <td>
                  <input
                    type="checkbox"
                    class="h-4 w-4 accent-emerald-600"
                    :checked="selectedGids.includes(row.gid)"
                    @change="toggleSelect(row.gid)"
                  />
                </td>
                <td class="max-w-[120px] truncate text-xs">{{ row.gid }}</td>
                <td class="max-w-xs truncate font-medium">
                  {{ getFileName(row) }}
                </td>
                <td class="whitespace-nowrap">
                  {{ formatBytes(row.totalLength) }}
                </td>
                <td class="w-32">
                  <div class="flex items-center gap-2">
                    <div class="h-2 flex-1 rounded-full bg-slate-200">
                      <div
                        class="h-2 rounded-full bg-emerald-600"
                        :style="{ width: `${getProgress(row)}%` }"
                      />
                    </div>
                    <span class="text-xs">{{ getProgress(row) }}%</span>
                  </div>
                </td>
                <td class="whitespace-nowrap">
                  {{ formatSpeed(row.downloadSpeed) }}
                </td>
                <td class="whitespace-nowrap">
                  {{ formatSpeed(row.uploadSpeed) }}
                </td>
                <td>
                  <AppBadge :variant="getStatusVariant(row.status)">
                    {{ getStatusText(row.status) }}
                  </AppBadge>
                </td>
                <td class="whitespace-nowrap text-right">
                  <button
                    type="button"
                    class="btn-link"
                    @click="handleViewDetail(row.gid)"
                  >
                    详情
                  </button>
                  <button
                    v-if="row.status === 'active'"
                    type="button"
                    class="btn-link ml-1.5"
                    @click="handlePauseTask(row.gid)"
                  >
                    暂停
                  </button>
                  <button
                    v-if="row.status === 'paused'"
                    type="button"
                    class="btn-link ml-1.5"
                    @click="handleUnpauseTask(row.gid)"
                  >
                    恢复
                  </button>
                  <button
                    v-if="activeTab !== 'stopped'"
                    type="button"
                    class="btn-link-danger ml-1.5"
                    @click="handleStopTask(row.gid)"
                  >
                    停止
                  </button>
                  <button
                    v-if="activeTab === 'stopped'"
                    type="button"
                    class="btn-link-danger ml-1.5"
                    @click="handleRemoveTask(row.gid)"
                  >
                    删除
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </div>

    <AppModal v-model="addTaskDialogVisible" title="添加下载任务" width="lg">
      <div class="space-y-4">
        <div class="flex gap-2 border-b border-slate-200 pb-2">
          <button
            type="button"
            :class="[
              'btn btn-sm',
              addTaskTab === 'uri' ? 'btn-primary' : 'btn-secondary'
            ]"
            @click="addTaskTab = 'uri'"
          >
            链接下载
          </button>
          <button
            type="button"
            :class="[
              'btn btn-sm',
              addTaskTab === 'torrent' ? 'btn-primary' : 'btn-secondary'
            ]"
            @click="addTaskTab = 'torrent'"
          >
            种子文件
          </button>
        </div>

        <div v-if="addTaskTab === 'uri'" class="space-y-4">
          <div>
            <label class="label">下载链接（每行一个，支持直链和磁力链接）</label>
            <textarea
              v-model="addTaskForm.urlsText"
              rows="5"
              placeholder="每行一个链接，支持直链和磁力链接"
              class="textarea"
            />
          </div>
          <div>
            <label class="label">保存路径（可选）</label>
            <input
              v-model="addTaskForm.savePath"
              type="text"
              placeholder="可选，留空使用默认路径"
              class="input"
            />
          </div>
          <div class="flex flex-wrap gap-4 text-sm text-slate-700">
            <label class="inline-flex items-center gap-2">
              <input
                v-model="addTaskForm.videoOnly"
                type="checkbox"
                class="h-4 w-4 accent-emerald-600"
              />
              只下载视频
            </label>
            <label class="inline-flex items-center gap-2">
              <input
                v-model="addTaskForm.enableKeywordFilter"
                type="checkbox"
                class="h-4 w-4 accent-emerald-600"
              />
              启用关键词过滤
            </label>
          </div>
        </div>

        <div v-else class="space-y-4">
          <div>
            <label class="label">种子文件（支持多选 .torrent）</label>
            <label
              class="flex cursor-pointer flex-col items-center justify-center rounded-xl border-2 border-dashed border-slate-300 bg-slate-50 p-6 text-center hover:border-emerald-400"
            >
              <Upload class="mb-2 h-6 w-6 text-slate-400" />
              <span class="text-sm text-slate-600">点击选择 .torrent 文件</span>
              <input
                type="file"
                multiple
                accept=".torrent"
                class="hidden"
                @change="onTorrentFilesChange"
              />
            </label>
            <ul
              v-if="torrentFiles.length > 0"
              class="mt-2 space-y-1 text-xs text-slate-600"
            >
              <li v-for="f in torrentFiles" :key="f.name">• {{ f.name }}</li>
            </ul>
          </div>
          <div>
            <label class="label">保存路径（可选）</label>
            <input
              v-model="torrentForm.savePath"
              type="text"
              placeholder="可选，留空使用默认路径"
              class="input"
            />
          </div>
        </div>
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="addTaskDialogVisible = false; resetAddForm()"
        >
          取消
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="addLoading"
          @click="handleAddDownload"
        >
          {{ addLoading ? "添加中..." : "添加下载" }}
        </button>
      </template>
    </AppModal>

    <TaskDetailDialog v-model="detailDialogVisible" :gid="selectedGid" />
  </div>
</template>

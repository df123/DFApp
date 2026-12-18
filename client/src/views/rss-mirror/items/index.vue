<script setup lang="ts">
import { ref, reactive, onMounted } from "vue";
import { rssMirrorApi } from "@/api/rssMirror";
import { rssSourceApi } from "@/api/rssSource";
import type { RssMirrorItemDto, RssSourceDto } from "@/types/business";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";
import { formatDateTime } from "@/utils/format";

const searchForm = reactive({
  rssSourceId: undefined as number | undefined,
  filter: "",
  isDownloaded: undefined as boolean | undefined,
  startTime: "",
  endTime: ""
});

const pagination = reactive({ page: 1, pageSize: 10, total: 0 });
const loading = ref(false);
const tableData = ref<RssMirrorItemDto[]>([]);
const selectedIds = ref<number[]>([]);
const rssSources = ref<RssSourceDto[]>([]);

const showDownloadDialog = ref(false);
const downloadLoading = ref(false);
const downloadOptions = reactive({
  videoOnly: true,
  enableKeywordFilter: true
});
let currentDownloadItem: RssMirrorItemDto | null = null;

async function fetchData() {
  loading.value = true;
  try {
    const result = await rssMirrorApi.getList({
      pageIndex: pagination.page,
      pageSize: pagination.pageSize,
      sorting: "CreationTime desc",
      ...searchForm
    });
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;
    selectedIds.value = [];
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取RSS镜像条目失败"));
  } finally {
    loading.value = false;
  }
}

async function fetchRssSources() {
  try {
    const result = await rssSourceApi.getList({ pageIndex: 1, pageSize: 1000 });
    rssSources.value = result.items || [];
  } catch {
    // 忽略
  }
}

function handleSearch() {
  pagination.page = 1;
  fetchData();
}

function handleReset() {
  searchForm.rssSourceId = undefined;
  searchForm.filter = "";
  searchForm.isDownloaded = undefined;
  searchForm.startTime = "";
  searchForm.endTime = "";
  handleSearch();
}

function toggleSelect(id: number) {
  const idx = selectedIds.value.indexOf(id);
  if (idx === -1) selectedIds.value.push(id);
  else selectedIds.value.splice(idx, 1);
}

function toggleSelectAll(e: Event) {
  const checked = (e.target as HTMLInputElement).checked;
  selectedIds.value = checked ? tableData.value.map(r => r.id) : [];
}

async function handleDelete(row: RssMirrorItemDto) {
  const ok = await confirmDialog({
    title: "确认删除",
    message: `确定要删除条目 “${row.title}” 吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await rssMirrorApi.delete(row.id);
    toast.success("删除成功");
    fetchData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除失败"));
  }
}

async function handleBatchDelete() {
  if (selectedIds.value.length === 0) return;
  const ok = await confirmDialog({
    title: "批量删除确认",
    message: `确定要删除选中的 ${selectedIds.value.length} 项吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await rssMirrorApi.deleteMany(selectedIds.value);
    toast.success("批量删除成功");
    fetchData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "批量删除失败"));
  }
}

async function handleClearAll() {
  const ok = await confirmDialog({
    title: "警告",
    message: "确定要清空所有RSS镜像数据吗？此操作不可恢复！",
    danger: true
  });
  if (!ok) return;

  try {
    await rssMirrorApi.clearAll();
    toast.success("清空成功");
    fetchData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "清空失败"));
  }
}

function handleDownload(row: RssMirrorItemDto) {
  currentDownloadItem = row;
  showDownloadDialog.value = true;
}

async function confirmDownload() {
  if (!currentDownloadItem) return;
  downloadLoading.value = true;
  try {
    await rssMirrorApi.downloadToAria2(
      currentDownloadItem.id,
      downloadOptions.videoOnly,
      downloadOptions.enableKeywordFilter
    );
    toast.success("已添加到下载队列");
    showDownloadDialog.value = false;
    fetchData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "下载失败"));
  } finally {
    downloadLoading.value = false;
  }
}

function openLink(url: string) {
  window.open(url, "_blank");
}

onMounted(() => {
  fetchRssSources();
  fetchData();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">RSS镜像条目</h1>
      <button
        type="button"
        class="btn btn-danger btn-sm"
        @click="handleClearAll"
      >
        清空所有
      </button>
    </div>

    <div class="card-body space-y-4">
      <div class="grid grid-cols-1 gap-2.5 sm:grid-cols-2 lg:grid-cols-6">
        <select
          v-model="searchForm.rssSourceId"
          class="select"
          @change="handleSearch"
        >
          <option :value="undefined">全部 RSS 源</option>
          <option v-for="s in rssSources" :key="s.id" :value="s.id">
            {{ s.name }}
          </option>
        </select>
        <input
          v-model="searchForm.filter"
          type="text"
          placeholder="搜索标题或描述"
          class="input"
          @keyup.enter="handleSearch"
        />
        <select
          v-model="searchForm.isDownloaded"
          class="select"
          @change="handleSearch"
        >
          <option :value="undefined">全部下载状态</option>
          <option :value="true">已下载</option>
          <option :value="false">未下载</option>
        </select>
        <input
          v-model="searchForm.startTime"
          type="datetime-local"
          class="input"
          @change="handleSearch"
        />
        <input
          v-model="searchForm.endTime"
          type="datetime-local"
          class="input"
          @change="handleSearch"
        />
        <div class="flex gap-2">
          <button
            type="button"
            class="btn btn-primary flex-1"
            @click="handleSearch"
          >
            搜索
          </button>
          <button type="button" class="btn btn-secondary" @click="handleReset">
            重置
          </button>
        </div>
      </div>

      <div
        v-if="selectedIds.length > 0"
        class="flex items-center gap-3 rounded-xl bg-slate-100 p-3 text-sm"
      >
        <span>已选择 {{ selectedIds.length }} 项</span>
        <button
          type="button"
          class="btn btn-danger btn-sm"
          @click="handleBatchDelete"
        >
          批量删除
        </button>
      </div>

      <AppLoading v-if="loading" />
      <AppEmpty v-else-if="tableData.length === 0" />

      <template v-else>
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th class="w-10">
                  <input
                    type="checkbox"
                    class="h-4 w-4 accent-emerald-600"
                    :checked="
                      tableData.length > 0 &&
                      selectedIds.length === tableData.length
                    "
                    @change="toggleSelectAll"
                  />
                </th>
                <th>标题</th>
                <th>RSS源</th>
                <th>链接</th>
                <th>发布时间</th>
                <th>做种/下载</th>
                <th>状态</th>
                <th>抓取时间</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="row.id">
                <td>
                  <input
                    type="checkbox"
                    class="h-4 w-4 accent-emerald-600"
                    :checked="selectedIds.includes(row.id)"
                    @change="toggleSelect(row.id)"
                  />
                </td>
                <td class="max-w-xs truncate font-medium" :title="row.title">
                  {{ row.title }}
                </td>
                <td class="whitespace-nowrap">{{ row.rssSourceName }}</td>
                <td>
                  <button
                    type="button"
                    class="btn-link"
                    @click="openLink(row.link)"
                  >
                    打开
                  </button>
                </td>
                <td class="whitespace-nowrap text-xs">
                  {{ formatDateTime(row.publishDate) }}
                </td>
                <td class="whitespace-nowrap text-xs">
                  <span class="text-emerald-700">{{ row.seeders ?? "-" }}</span>
                  /
                  <span class="text-amber-700">{{ row.leechers ?? "-" }}</span>
                </td>
                <td>
                  <AppBadge :variant="row.isDownloaded ? 'success' : 'neutral'">
                    {{ row.isDownloaded ? "已下载" : "未下载" }}
                  </AppBadge>
                </td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.creationTime) }}
                </td>
                <td class="whitespace-nowrap text-right">
                  <button
                    type="button"
                    class="btn-link"
                    :disabled="row.isDownloaded"
                    @click="handleDownload(row)"
                  >
                    下载
                  </button>
                  <button
                    type="button"
                    class="btn-link-danger ml-2"
                    @click="handleDelete(row)"
                  >
                    删除
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>

        <AppPagination
          v-model:page="pagination.page"
          v-model:page-size="pagination.pageSize"
          :total="pagination.total"
          @change="fetchData"
        />
      </template>
    </div>

    <AppModal v-model="showDownloadDialog" title="下载选项" width="sm">
      <div class="space-y-3 text-sm text-slate-700">
        <label class="flex items-start gap-2">
          <input
            v-model="downloadOptions.videoOnly"
            type="checkbox"
            class="mt-0.5 h-4 w-4 accent-emerald-600"
          />
          <div>
            <div class="font-medium">仅下载视频</div>
            <div class="text-xs text-slate-400">仅适用于 .torrent 文件</div>
          </div>
        </label>
        <label class="flex items-start gap-2">
          <input
            v-model="downloadOptions.enableKeywordFilter"
            type="checkbox"
            class="mt-0.5 h-4 w-4 accent-emerald-600"
          />
          <div>
            <div class="font-medium">启用关键词过滤</div>
            <div class="text-xs text-slate-400">根据关键词过滤规则过滤文件</div>
          </div>
        </label>
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="showDownloadDialog = false"
        >
          取消
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="downloadLoading"
          @click="confirmDownload"
        >
          确定
        </button>
      </template>
    </AppModal>
  </div>
</template>

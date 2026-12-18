<script setup lang="ts">
import { ref, reactive, onMounted } from "vue";
import { Link as LinkIcon, Trash2, Copy } from "lucide-vue-next";
import { useAria2Api } from "@/api/aria2";
import type { TellStatusResultDto } from "@/types/business";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";
import { formatDateTime } from "@/utils/format";

const aria2Api = useAria2Api();

const loading = ref(false);
const linkDialogVisible = ref(false);
const linkContent = ref("");
const videoOnly = ref(true);

const pagination = reactive({ pageSize: 10, currentPage: 1, total: 0 });
const tableData = ref<TellStatusResultDto[]>([]);

function convertBytes(bytes: string): string {
  const bytesNum = Number.parseInt(bytes, 10);
  if (Number.isNaN(bytesNum)) return "-";
  const sizes = ["Bytes", "KB", "MB", "GB", "TB"];
  if (bytesNum === 0) return "0 Bytes";
  const i = Math.floor(Math.log(bytesNum) / Math.log(1024));
  return `${Math.round((bytesNum / Math.pow(1024, i)) * 100) / 100} ${sizes[i]}`;
}

function getStatusText(status: string): string {
  const map: Record<string, string> = {
    active: "活跃",
    waiting: "等待中",
    paused: "已暂停",
    error: "错误",
    complete: "已完成",
    removed: "已移除"
  };
  return map[status] || status;
}

async function loadTableData() {
  loading.value = true;
  try {
    const result = await aria2Api.getAria2Status({
      pageIndex: pagination.currentPage,
      pageSize: pagination.pageSize
    });
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载Aria2数据失败"));
  } finally {
    loading.value = false;
  }
}

async function handleGetLink(row: TellStatusResultDto) {
  try {
    linkContent.value = await aria2Api.getExternalLink(row.id);
    linkDialogVisible.value = true;
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取链接失败"));
  }
}

async function handleGetAllLinks() {
  try {
    const links = await aria2Api.getAllExternalLinks(videoOnly.value);
    linkContent.value = links.join("\n");
    linkDialogVisible.value = true;
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取全部链接失败"));
  }
}

async function handleCopyLink() {
  try {
    await navigator.clipboard.writeText(linkContent.value);
    toast.success("复制成功！");
  } catch {
    toast.error("复制链接失败");
  }
}

async function handleDelete(row: TellStatusResultDto) {
  const ok = await confirmDialog({
    title: "删除确认",
    message: `确定要删除记录 '${row.id}' 吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await aria2Api.delete(row.id);
    toast.success("删除成功！");
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除失败"));
  }
}

async function handleDeleteAll() {
  const ok = await confirmDialog({
    title: "删除全部确认",
    message: "确定要删除全部记录吗？",
    danger: true
  });
  if (!ok) return;

  try {
    await aria2Api.deleteAll();
    toast.success("删除全部成功！");
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除全部失败"));
  }
}

async function handleClearDownloadDirectory() {
  const ok = await confirmDialog({
    title: "清空下载目录确认",
    message:
      "确定要清空下载目录吗？此操作将删除目录下的所有文件和子文件夹，且不可恢复。",
    danger: true
  });
  if (!ok) return;

  try {
    await aria2Api.clearDownloadDirectory();
    toast.success("清空下载目录成功！");
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "清空下载目录失败"));
  }
}

onMounted(() => {
  loadTableData();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">Aria2管理</h1>
      <div class="flex flex-wrap items-center gap-2">
        <button
          v-permission="['DFApp.Aria2.Link']"
          type="button"
          class="btn btn-primary btn-sm"
          @click="handleGetAllLinks"
        >
          <LinkIcon class="h-3.5 w-3.5" />
          获取全部链接
        </button>
        <label
          v-permission="['DFApp.Aria2.Link']"
          class="inline-flex items-center gap-1.5 text-xs text-slate-600"
        >
          <input
            v-model="videoOnly"
            type="checkbox"
            class="h-4 w-4 accent-emerald-600"
          />
          只获取视频文件
        </label>
        <button
          v-permission="['DFApp.Aria2.Delete']"
          type="button"
          class="btn btn-danger btn-sm"
          @click="handleDeleteAll"
        >
          <Trash2 class="h-3.5 w-3.5" />
          删除全部
        </button>
        <button
          v-permission="['DFApp.Aria2.Delete']"
          type="button"
          class="btn btn-warning btn-sm"
          @click="handleClearDownloadDirectory"
        >
          <Trash2 class="h-3.5 w-3.5" />
          清空下载目录
        </button>
      </div>
    </div>

    <div class="card-body">
      <AppLoading v-if="loading" />
      <AppEmpty v-else-if="tableData.length === 0" />

      <template v-else>
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>ID</th>
                <th>GID</th>
                <th>状态</th>
                <th>大小</th>
                <th>文件</th>
                <th>创建时间</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="row.id">
                <td>{{ row.id }}</td>
                <td class="max-w-[140px] truncate">{{ row.gid }}</td>
                <td>{{ getStatusText(row.status) }}</td>
                <td class="whitespace-nowrap">
                  {{ convertBytes(row.totalLength) }}
                </td>
                <td class="max-w-xs truncate">
                  {{ row.files && row.files.length > 0 ? row.files[0].path : "-" }}
                </td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.creationTime) }}
                </td>
                <td class="whitespace-nowrap text-right">
                  <button
                    v-permission="['DFApp.Aria2.Link']"
                    type="button"
                    class="btn-link"
                    @click="handleGetLink(row)"
                  >
                    链接
                  </button>
                  <button
                    v-permission="['DFApp.Aria2.Delete']"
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
          v-model:page="pagination.currentPage"
          v-model:page-size="pagination.pageSize"
          :total="pagination.total"
          @change="loadTableData"
        />
      </template>
    </div>

    <AppModal v-model="linkDialogVisible" title="链接地址">
      <div>
        <label class="label">链接地址</label>
        <textarea
          v-model="linkContent"
          rows="6"
          readonly
          class="textarea font-mono text-xs"
        />
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-primary"
          @click="handleCopyLink"
        >
          <Copy class="h-4 w-4" />
          复制链接
        </button>
        <button
          type="button"
          class="btn btn-secondary"
          @click="linkDialogVisible = false"
        >
          关闭
        </button>
      </template>
    </AppModal>
  </div>
</template>

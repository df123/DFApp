<script setup lang="ts">
import { ref, reactive, onMounted } from "vue";
import { Search } from "lucide-vue-next";
import { mediaInfoApi } from "@/api/mediaInfo";
import type { MediaInfoDto } from "@/types/business";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { formatDateTime, formatFileSize } from "@/utils/format";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";

const loading = ref(false);
const mediaList = ref<MediaInfoDto[]>([]);
const searchKeyword = ref("");
const pagination = reactive({ currentPage: 1, pageSize: 10, total: 0 });

async function getMediaList() {
  loading.value = true;
  try {
    const result = await mediaInfoApi.getList({
      pageIndex: pagination.currentPage,
      pageSize: pagination.pageSize,
      filter: searchKeyword.value || undefined
    });
    mediaList.value = result.items || [];
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取媒体列表失败"));
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  pagination.currentPage = 1;
  getMediaList();
}

async function handleDeleteInvalidItems() {
  const ok = await confirmDialog({
    title: "删除确认",
    message: "确定要删除所有无效项目吗？",
    danger: true
  });
  if (!ok) return;

  try {
    await mediaInfoApi.deleteInvalidItems();
    toast.success("无效项目删除成功");
    await getMediaList();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除无效项目失败"));
  }
}

async function handleCleanupRetrievedFiles() {
  const ok = await confirmDialog({
    title: "清理确认",
    message:
      "将删除所有已标记取回但服务器仍保留的媒体文件（仍被有效外链引用的文件会跳过）。确定继续吗？",
    danger: true
  });
  if (!ok) return;

  try {
    const result = await mediaInfoApi.cleanupRetrievedFiles();
    toast.success(
      `清理完成：删除 ${result.deleted} 个文件，跳过 ${result.skipped} 个（被外链引用），${result.noFile} 个无需处理`
    );
    await getMediaList();
  } catch (error) {
    toast.error(extractErrorMessage(error, "清理已取回文件失败"));
  }
}

onMounted(() => {
  getMediaList();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">媒体管理</h1>
      <div class="flex flex-wrap gap-2">
        <button
          type="button"
          class="btn btn-warning btn-sm"
          @click="handleCleanupRetrievedFiles"
        >
          清理已取回文件
        </button>
        <button
          type="button"
          class="btn btn-danger btn-sm"
          @click="handleDeleteInvalidItems"
        >
          删除无效项目
        </button>
      </div>
    </div>

    <div class="card-body space-y-4">
      <div class="flex flex-wrap gap-2.5">
        <input
          v-model="searchKeyword"
          type="text"
          placeholder="搜索媒体ID、聊天标题或消息"
          class="input max-w-sm"
          @keyup.enter="handleSearch"
        />
        <button type="button" class="btn btn-primary" @click="handleSearch">
          <Search class="h-4 w-4" />
          搜索
        </button>
      </div>

      <AppLoading v-if="loading" />
      <AppEmpty v-else-if="mediaList.length === 0" />

      <template v-else>
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>媒体ID</th>
                <th>下载完成</th>
                <th>生成外链</th>
                <th>大小</th>
                <th>耗时</th>
                <th>速度</th>
                <th>类型</th>
                <th>创建时间</th>
                <th>聊天标题</th>
                <th>消息</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in mediaList" :key="row.id">
                <td class="font-mono text-xs">{{ row.mediaId }}</td>
                <td>
                  <AppBadge
                    :variant="row.isDownloadCompleted ? 'success' : 'neutral'"
                  >
                    {{ row.isDownloadCompleted ? "是" : "否" }}
                  </AppBadge>
                </td>
                <td>
                  <AppBadge
                    :variant="row.isExternalLinkGenerated ? 'primary' : 'neutral'"
                  >
                    {{ row.isExternalLinkGenerated ? "是" : "否" }}
                  </AppBadge>
                </td>
                <td class="whitespace-nowrap">
                  {{ formatFileSize(row.size || 0) }}
                </td>
                <td class="whitespace-nowrap">
                  {{
                    row.downloadTimeMs
                      ? `${(row.downloadTimeMs / 1000).toFixed(2)} s`
                      : "-"
                  }}
                </td>
                <td class="whitespace-nowrap">
                  {{
                    row.downloadSpeedBps
                      ? `${formatFileSize(row.downloadSpeedBps)}/s`
                      : "-"
                  }}
                </td>
                <td>{{ row.mimeType }}</td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.creationTime) }}
                </td>
                <td class="max-w-[140px] truncate">{{ row.chatTitle }}</td>
                <td class="max-w-xs truncate" :title="row.message">
                  {{ row.message || "-" }}
                </td>
              </tr>
            </tbody>
          </table>
        </div>

        <AppPagination
          v-model:page="pagination.currentPage"
          v-model:page-size="pagination.pageSize"
          :total="pagination.total"
          @change="getMediaList"
        />
      </template>
    </div>
  </div>
</template>

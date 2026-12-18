<script setup lang="ts">
import { ref, reactive, onMounted } from "vue";
import { Plus, Copy } from "lucide-vue-next";
import { useExternalLinkApi } from "@/api/externalLink";
import type { ExternalLinkDto } from "@/types/business";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";
import { formatDateTime } from "@/utils/format";

const externalLinkApi = useExternalLinkApi();

const loading = ref(false);
const linkDialogVisible = ref(false);
const linkContent = ref("");

const pagination = reactive({ pageSize: 10, currentPage: 1, total: 0 });
const tableData = ref<ExternalLinkDto[]>([]);

function convertBytes(bytes: number | string): string {
  const bytesNum =
    typeof bytes === "string" ? Number.parseInt(bytes, 10) : bytes;
  if (Number.isNaN(bytesNum)) return "-";
  const sizes = ["Bytes", "KB", "MB", "GB", "TB"];
  if (bytesNum === 0) return "0 Bytes";
  const i = Math.floor(Math.log(bytesNum) / Math.log(1024));
  return `${Math.round((bytesNum / Math.pow(1024, i)) * 100) / 100} ${sizes[i]}`;
}

async function loadTableData() {
  loading.value = true;
  try {
    const result = await externalLinkApi.getList({
      pageIndex: pagination.currentPage,
      pageSize: pagination.pageSize
    });
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载外部链接数据失败"));
  } finally {
    loading.value = false;
  }
}

async function handleCreateExternalLink() {
  try {
    await externalLinkApi.getExternalLinkStatus();
    toast.success("外链生成任务已提交，正在后台处理...");
    window.setTimeout(() => loadTableData(), 5000);
  } catch (error) {
    toast.error(extractErrorMessage(error, "添加外部链接失败"));
  }
}

async function handleViewLink(row: ExternalLinkDto) {
  try {
    const result = await externalLinkApi.get(row.id);
    linkContent.value = result.linkContent || "";
    linkDialogVisible.value = true;
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取链接内容失败"));
  }
}

async function handleCopyLink() {
  try {
    await navigator.clipboard.writeText(linkContent.value);
    toast.success("链接复制成功");
  } catch {
    toast.error("复制链接失败");
  }
}

async function handleRemoveFile(row: ExternalLinkDto) {
  const ok = await confirmDialog({
    title: "移除确认",
    message: `确定要移除文件 “${row.name}” 吗？`,
    danger: true
  });
  if (!ok) return;

  loading.value = true;
  try {
    await externalLinkApi.deleteFile(row.id);
    toast.success("文件移除成功");
    window.setTimeout(() => loadTableData(), 2000);
  } catch (error) {
    loading.value = false;
    toast.error(extractErrorMessage(error, "移除文件失败"));
  }
}

async function handleDelete(row: ExternalLinkDto) {
  const ok = await confirmDialog({
    title: "删除确认",
    message: `确定要删除记录 “${row.name}” 吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await externalLinkApi.delete(row.id);
    toast.success("删除成功");
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除记录失败"));
  }
}

onMounted(() => {
  loadTableData();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">外部链接管理</h1>
      <button
        v-permission="['DFApp.Medias.Create']"
        type="button"
        class="btn btn-primary btn-sm"
        @click="handleCreateExternalLink"
      >
        <Plus class="h-4 w-4" />
        新增外部链接
      </button>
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
                <th>名称</th>
                <th>大小</th>
                <th>耗时</th>
                <th>是否移除</th>
                <th>创建时间</th>
                <th>修改时间</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="row.id">
                <td>{{ row.id }}</td>
                <td class="max-w-xs truncate font-medium">{{ row.name }}</td>
                <td class="whitespace-nowrap">
                  {{ row.size ? convertBytes(row.size) : "-" }}
                </td>
                <td>{{ row.timeConsumed || "-" }}</td>
                <td>
                  <AppBadge :variant="row.isRemove ? 'warning' : 'success'">
                    {{ row.isRemove ? "是" : "否" }}
                  </AppBadge>
                </td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.creationTime) }}
                </td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.lastModificationTime) }}
                </td>
                <td class="whitespace-nowrap text-right">
                  <button
                    type="button"
                    class="btn-link"
                    @click="handleViewLink(row)"
                  >
                    查看链接
                  </button>
                  <button
                    v-permission="['DFApp.Medias.Delete']"
                    type="button"
                    class="btn-link ml-1.5 text-amber-600"
                    @click="handleRemoveFile(row)"
                  >
                    移除文件
                  </button>
                  <button
                    v-permission="['DFApp.Medias.Delete']"
                    type="button"
                    class="btn-link-danger ml-1.5"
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

    <AppModal v-model="linkDialogVisible" title="链接内容">
      <div>
        <label class="label">链接地址</label>
        <textarea
          v-model="linkContent"
          rows="4"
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

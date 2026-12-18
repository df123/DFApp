<script setup lang="ts">
import { ref, reactive, onMounted } from "vue";
import { Upload, RefreshCw, Download, Trash2 } from "lucide-vue-next";
import { fileUploadApi } from "@/api/fileUpload";
import type { FileUploadInfoDto, PagedRequestDto } from "@/types/business";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { formatDateTime, formatFileSize } from "@/utils/format";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";

const loading = ref(false);
const tableData = ref<FileUploadInfoDto[]>([]);
const pagination = reactive({ pageSize: 10, currentPage: 1, total: 0 });

const fileInputRef = ref<HTMLInputElement | null>(null);
const uploading = ref(false);
const uploadProgress = ref(0);
const isDragOver = ref(false);
const uploadModalVisible = ref(false);
const selectedFile = ref<File | null>(null);

async function loadData() {
  loading.value = true;
  try {
    const params: PagedRequestDto = {
      pageIndex: pagination.currentPage,
      pageSize: pagination.pageSize
    };
    const result = await fileUploadApi.getFileUploadInfos(params);
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载数据失败"));
  } finally {
    loading.value = false;
  }
}

function handleUpload() {
  uploadModalVisible.value = true;
  uploading.value = false;
  uploadProgress.value = 0;
  selectedFile.value = null;
  isDragOver.value = false;
}

function handleFileInputChange(e: Event) {
  const target = e.target as HTMLInputElement;
  if (target.files && target.files.length > 0) {
    selectedFile.value = target.files[0];
  }
}

function handleDrop(e: DragEvent) {
  isDragOver.value = false;
  if (e.dataTransfer?.files && e.dataTransfer.files.length > 0) {
    selectedFile.value = e.dataTransfer.files[0];
  }
}

function clearSelectedFile() {
  selectedFile.value = null;
  if (fileInputRef.value) fileInputRef.value.value = "";
}

async function submitUpload() {
  if (!selectedFile.value) {
    toast.warning("请先选择文件");
    return;
  }
  if (selectedFile.value.size / 1024 / 1024 > 1) {
    toast.error("文件大小不能超过 1MB!");
    return;
  }

  uploading.value = true;
  uploadProgress.value = 0;
  try {
    await fileUploadApi.uploadFile(selectedFile.value, progress => {
      uploadProgress.value = progress;
    });
    toast.success("文件上传成功!");
    uploadModalVisible.value = false;
    loadData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "上传失败"));
  } finally {
    uploading.value = false;
    selectedFile.value = null;
  }
}

async function handleDownload(row: FileUploadInfoDto) {
  try {
    const downloadUrl = await fileUploadApi.downloadFile(row.id);
    window.open(downloadUrl, "_blank");
  } catch (error) {
    toast.error(extractErrorMessage(error, "下载失败"));
  }
}

async function handleDelete(row: FileUploadInfoDto) {
  const ok = await confirmDialog({
    title: "确认删除",
    message: `确定要删除文件 “${row.fileName}” 吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await fileUploadApi.deleteFileUploadInfo(row.id);
    toast.success("删除成功");
    loadData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除失败"));
  }
}

onMounted(() => {
  loadData();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">文件上传管理</h1>
      <div class="flex gap-2">
        <button
          type="button"
          class="btn btn-primary btn-sm"
          @click="handleUpload"
        >
          <Upload class="h-3.5 w-3.5" />
          上传文件
        </button>
        <button type="button" class="btn btn-secondary btn-sm" @click="loadData">
          <RefreshCw class="h-3.5 w-3.5" />
          刷新列表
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
                <th>#</th>
                <th>文件名</th>
                <th>文件大小</th>
                <th>SHA1</th>
                <th>路径</th>
                <th>创建时间</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="(row, i) in tableData" :key="row.id">
                <td>{{ i + 1 }}</td>
                <td class="font-medium">{{ row.fileName }}</td>
                <td class="whitespace-nowrap">
                  {{ formatFileSize(row.fileSize) }}
                </td>
                <td class="max-w-xs truncate font-mono text-xs" :title="row.sha1">
                  {{ row.sha1 }}
                </td>
                <td class="max-w-xs truncate text-xs" :title="row.path">
                  {{ row.path }}
                </td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.creationTime) }}
                </td>
                <td class="whitespace-nowrap text-right">
                  <button
                    type="button"
                    class="btn-link"
                    @click="handleDownload(row)"
                  >
                    <Download class="h-3.5 w-3.5" />
                    下载
                  </button>
                  <button
                    type="button"
                    class="btn-link-danger ml-2"
                    @click="handleDelete(row)"
                  >
                    <Trash2 class="h-3.5 w-3.5" />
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
          @change="loadData"
        />
      </template>
    </div>

    <AppModal v-model="uploadModalVisible" title="上传文件">
      <div class="space-y-4">
        <div
          :class="[
            'flex cursor-pointer flex-col items-center justify-center rounded-xl border-2 border-dashed p-8 text-center transition-colors',
            isDragOver
              ? 'border-emerald-500 bg-emerald-50'
              : 'border-slate-300 bg-slate-50 hover:border-emerald-400'
          ]"
          @click="fileInputRef?.click()"
          @dragover.prevent="isDragOver = true"
          @dragleave.prevent="isDragOver = false"
          @drop.prevent="handleDrop"
        >
          <input
            ref="fileInputRef"
            type="file"
            class="hidden"
            @change="handleFileInputChange"
          />
          <Upload class="mb-2 h-8 w-8 text-slate-400" />
          <p class="text-sm text-slate-600">
            将文件拖到此处，或<span class="font-medium text-emerald-700">点击选择文件</span>
          </p>
          <p class="mt-1 text-xs text-slate-400">
            最大上传 1MB 的文件，支持计算文件 SHA1 值
          </p>
        </div>

        <div
          v-if="selectedFile"
          class="flex items-center justify-between rounded-xl bg-slate-50 px-3.5 py-2.5 text-sm"
        >
          <div class="min-w-0">
            <div class="truncate font-medium text-slate-900">
              {{ selectedFile.name }}
            </div>
            <div class="text-xs text-slate-500">
              {{ formatFileSize(selectedFile.size) }}
            </div>
          </div>
          <button
            type="button"
            class="btn btn-danger btn-sm shrink-0"
            @click="clearSelectedFile"
          >
            移除
          </button>
        </div>

        <div v-if="uploading" class="space-y-1.5">
          <div class="h-2 w-full rounded-full bg-slate-200">
            <div
              class="h-2 rounded-full bg-emerald-600 transition-all"
              :style="{ width: `${uploadProgress}%` }"
            />
          </div>
          <p class="text-xs text-slate-500">上传进度：{{ uploadProgress }}%</p>
        </div>
      </div>

      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="uploadModalVisible = false"
        >
          取消
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="uploading"
          @click="submitUpload"
        >
          {{ uploading ? "上传中..." : "开始上传" }}
        </button>
      </template>
    </AppModal>
  </div>
</template>

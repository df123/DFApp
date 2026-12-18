<script setup lang="ts">
import { ref, reactive, onMounted, computed } from "vue";
import { Plus, Search, RefreshCw } from "lucide-vue-next";
import { useDynamicIpApi } from "@/api/dynamicIp";
import type { DynamicIPDto, CreateUpdateDynamicIPDto } from "@/types/api";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";
import { formatDateTime } from "@/utils/format";

const dynamicIpApi = useDynamicIpApi();

const loading = ref(false);
const submitting = ref(false);
const dialogVisible = ref(false);

const searchForm = reactive({ ip: "", port: "" });
const pagination = reactive({ pageSize: 10, currentPage: 1, total: 0 });
const tableData = ref<DynamicIPDto[]>([]);
const formData = reactive<CreateUpdateDynamicIPDto>({ ip: "", port: "" });
const currentEditId = ref<string | null>(null);

const dialogTitle = computed(() =>
  currentEditId.value ? "编辑动态IP" : "新增动态IP"
);

async function loadTableData() {
  loading.value = true;
  try {
    const result = await dynamicIpApi.getDynamicIPs({
      pageIndex: pagination.currentPage,
      pageSize: pagination.pageSize,
      filter:
        searchForm.ip || searchForm.port
          ? `${searchForm.ip} ${searchForm.port}`.trim()
          : undefined
    });
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载动态IP数据失败"));
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  pagination.currentPage = 1;
  loadTableData();
}

function handleReset() {
  searchForm.ip = "";
  searchForm.port = "";
  pagination.currentPage = 1;
  loadTableData();
}

function handleCreate() {
  currentEditId.value = null;
  formData.ip = "";
  formData.port = "";
  dialogVisible.value = true;
}

function handleEdit(row: DynamicIPDto) {
  currentEditId.value = row.id;
  formData.ip = row.ip;
  formData.port = row.port;
  dialogVisible.value = true;
}

async function handleDelete(row: DynamicIPDto) {
  const ok = await confirmDialog({
    title: "删除确认",
    message: `确定要删除IP地址 “${row.ip}:${row.port}” 吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await dynamicIpApi.deleteDynamicIP(row.id);
    toast.success("删除成功");
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除动态IP失败"));
  }
}

async function handleSubmit() {
  if (!/^(\d{1,3}\.){3}\d{1,3}$/.test(formData.ip.trim())) {
    toast.warning("请输入正确的 IP 地址格式");
    return;
  }
  const portNum = Number(formData.port);
  if (!/^\d+$/.test(formData.port.trim()) || portNum < 1 || portNum > 65535) {
    toast.warning("端口必须为 1-65535 的数字");
    return;
  }

  submitting.value = true;
  try {
    if (currentEditId.value) {
      await dynamicIpApi.updateDynamicIP(currentEditId.value, formData);
      toast.success("更新成功");
    } else {
      await dynamicIpApi.createDynamicIP(formData);
      toast.success("创建成功");
    }
    dialogVisible.value = false;
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "保存动态IP失败"));
  } finally {
    submitting.value = false;
  }
}

onMounted(() => {
  loadTableData();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">动态IP管理</h1>
      <button
        v-permission="['DFApp.DynamicIP.Create']"
        type="button"
        class="btn btn-primary btn-sm"
        @click="handleCreate"
      >
        <Plus class="h-4 w-4" />
        新增IP
      </button>
    </div>

    <div class="card-body space-y-4">
      <div class="grid grid-cols-1 gap-2.5 sm:grid-cols-3">
        <input
          v-model="searchForm.ip"
          type="text"
          placeholder="请输入IP地址"
          class="input"
          @keyup.enter="handleSearch"
        />
        <input
          v-model="searchForm.port"
          type="text"
          placeholder="请输入端口"
          class="input"
          @keyup.enter="handleSearch"
        />
        <div class="flex gap-2">
          <button
            type="button"
            class="btn btn-primary flex-1"
            @click="handleSearch"
          >
            <Search class="h-4 w-4" />
            搜索
          </button>
          <button type="button" class="btn btn-secondary" @click="handleReset">
            <RefreshCw class="h-4 w-4" />
            重置
          </button>
        </div>
      </div>

      <AppLoading v-if="loading" />
      <AppEmpty v-else-if="tableData.length === 0" />

      <template v-else>
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>IP地址:端口</th>
                <th>IP地址</th>
                <th>端口</th>
                <th>创建时间</th>
                <th>修改时间</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="row.id">
                <td class="font-mono font-medium">{{ row.ip }}:{{ row.port }}</td>
                <td class="font-mono">{{ row.ip }}</td>
                <td>{{ row.port }}</td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.creationTime) }}
                </td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.lastModificationTime) }}
                </td>
                <td class="whitespace-nowrap text-right">
                  <button
                    v-permission="['DFApp.DynamicIP.Edit']"
                    type="button"
                    class="btn-link"
                    @click="handleEdit(row)"
                  >
                    编辑
                  </button>
                  <button
                    v-permission="['DFApp.DynamicIP.Delete']"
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

    <AppModal v-model="dialogVisible" :title="dialogTitle" width="sm">
      <div class="space-y-4">
        <div>
          <label class="label">IP地址 *</label>
          <input
            v-model="formData.ip"
            type="text"
            maxlength="15"
            placeholder="请输入IP地址"
            class="input"
          />
        </div>
        <div>
          <label class="label">端口 *</label>
          <input
            v-model="formData.port"
            type="text"
            maxlength="5"
            placeholder="请输入端口"
            class="input"
          />
        </div>
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="dialogVisible = false"
        >
          取消
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="submitting"
          @click="handleSubmit"
        >
          确定
        </button>
      </template>
    </AppModal>
  </div>
</template>

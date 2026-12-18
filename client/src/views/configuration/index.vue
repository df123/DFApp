<script setup lang="ts">
import { ref, reactive, onMounted, computed } from "vue";
import { Plus, Search, RefreshCw } from "lucide-vue-next";
import { useConfigurationApi } from "@/api/configuration";
import type {
  ConfigurationInfoDto,
  CreateUpdateConfigurationInfoDto
} from "@/types/api";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";
import { formatDateTime } from "@/utils/format";

const configurationApi = useConfigurationApi();

const loading = ref(false);
const submitting = ref(false);
const dialogVisible = ref(false);

const searchForm = reactive({ moduleName: "", configurationName: "" });
const pagination = reactive({ pageSize: 10, currentPage: 1, total: 0 });
const tableData = ref<ConfigurationInfoDto[]>([]);
const formData = reactive<CreateUpdateConfigurationInfoDto>({
  moduleName: "",
  configurationName: "",
  configurationValue: "",
  remark: ""
});
const currentEditId = ref<number | null>(null);

const dialogTitle = computed(() =>
  currentEditId.value ? "编辑配置" : "新增配置"
);

async function loadTableData() {
  loading.value = true;
  try {
    const result = await configurationApi.getConfigurations({
      pageIndex: pagination.currentPage,
      pageSize: pagination.pageSize,
      filter:
        searchForm.moduleName || searchForm.configurationName
          ? `${searchForm.moduleName} ${searchForm.configurationName}`.trim()
          : undefined
    });
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载配置数据失败"));
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  pagination.currentPage = 1;
  loadTableData();
}

function handleReset() {
  searchForm.moduleName = "";
  searchForm.configurationName = "";
  pagination.currentPage = 1;
  loadTableData();
}

function handleCreate() {
  currentEditId.value = null;
  Object.assign(formData, {
    moduleName: "",
    configurationName: "",
    configurationValue: "",
    remark: ""
  });
  dialogVisible.value = true;
}

function handleEdit(row: ConfigurationInfoDto) {
  currentEditId.value = row.id;
  Object.assign(formData, {
    moduleName: row.moduleName,
    configurationName: row.configurationName,
    configurationValue: row.configurationValue,
    remark: row.remark || ""
  });
  dialogVisible.value = true;
}

async function handleDelete(row: ConfigurationInfoDto) {
  const ok = await confirmDialog({
    title: "删除确认",
    message: `确定要删除配置 “${row.configurationName}” 吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await configurationApi.deleteConfiguration(row.id);
    toast.success("删除成功");
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除配置失败"));
  }
}

async function handleSubmit() {
  if (!formData.configurationName?.trim()) {
    toast.warning("请输入配置名称");
    return;
  }
  if (!formData.configurationValue?.trim()) {
    toast.warning("请输入配置值");
    return;
  }

  submitting.value = true;
  try {
    if (currentEditId.value) {
      await configurationApi.updateConfiguration(currentEditId.value, formData);
      toast.success("更新成功");
    } else {
      await configurationApi.createConfiguration(formData);
      toast.success("创建成功");
    }
    dialogVisible.value = false;
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "保存配置失败"));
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
      <h1 class="card-title">配置管理</h1>
      <button
        v-permission="['DFApp.ConfigurationInfo.Create']"
        type="button"
        class="btn btn-primary btn-sm"
        @click="handleCreate"
      >
        <Plus class="h-4 w-4" />
        新增配置
      </button>
    </div>

    <div class="card-body space-y-4">
      <div class="grid grid-cols-1 gap-2.5 sm:grid-cols-3">
        <input
          v-model="searchForm.moduleName"
          type="text"
          placeholder="请输入模块名称"
          class="input"
          @keyup.enter="handleSearch"
        />
        <input
          v-model="searchForm.configurationName"
          type="text"
          placeholder="请输入配置名称"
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
                <th>ID</th>
                <th>模块名称</th>
                <th>配置名称</th>
                <th>配置值</th>
                <th>备注</th>
                <th>创建时间</th>
                <th>修改时间</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="row.id">
                <td>{{ row.id }}</td>
                <td>{{ row.moduleName }}</td>
                <td class="font-medium">{{ row.configurationName }}</td>
                <td class="max-w-xs truncate" :title="row.configurationValue">
                  {{ row.configurationValue }}
                </td>
                <td class="max-w-xs truncate">{{ row.remark || "-" }}</td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.creationTime) }}
                </td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.lastModificationTime) }}
                </td>
                <td class="whitespace-nowrap text-right">
                  <button
                    v-permission="['DFApp.ConfigurationInfo.Edit']"
                    type="button"
                    class="btn-link"
                    @click="handleEdit(row)"
                  >
                    编辑
                  </button>
                  <button
                    v-permission="['DFApp.ConfigurationInfo.Delete']"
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

    <AppModal v-model="dialogVisible" :title="dialogTitle">
      <div class="space-y-4">
        <div>
          <label class="label">模块名称</label>
          <input
            v-model="formData.moduleName"
            type="text"
            maxlength="100"
            placeholder="请输入模块名称"
            class="input"
          />
        </div>
        <div>
          <label class="label">配置名称 *</label>
          <input
            v-model="formData.configurationName"
            type="text"
            maxlength="100"
            placeholder="请输入配置名称"
            class="input"
          />
        </div>
        <div>
          <label class="label">配置值 *</label>
          <textarea
            v-model="formData.configurationValue"
            rows="3"
            maxlength="500"
            placeholder="请输入配置值"
            class="textarea"
          />
        </div>
        <div>
          <label class="label">备注</label>
          <textarea
            v-model="formData.remark"
            rows="2"
            maxlength="200"
            placeholder="请输入备注信息"
            class="textarea"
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

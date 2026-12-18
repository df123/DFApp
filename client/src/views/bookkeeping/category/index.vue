<script setup lang="ts">
import { ref, reactive, onMounted, computed } from "vue";
import { Plus, Search, RefreshCw } from "lucide-vue-next";
import { useBookkeepingCategoryApi } from "@/api/bookkeeping";
import type {
  BookkeepingCategoryDto,
  CreateUpdateBookkeepingCategoryDto
} from "@/types/api";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";
import { formatDateTime } from "@/utils/format";

const bookkeepingCategoryApi = useBookkeepingCategoryApi();

const loading = ref(false);
const submitting = ref(false);
const dialogVisible = ref(false);

const searchForm = reactive({ category: "" });
const pagination = reactive({ pageSize: 10, currentPage: 1, total: 0 });
const tableData = ref<BookkeepingCategoryDto[]>([]);
const formData = reactive<CreateUpdateBookkeepingCategoryDto>({ category: "" });
const currentEditId = ref<number | null>(null);

const dialogTitle = computed(() =>
  currentEditId.value ? "编辑分类" : "新增分类"
);

async function loadTableData() {
  loading.value = true;
  try {
    const result = await bookkeepingCategoryApi.getCategories({
      pageIndex: pagination.currentPage,
      pageSize: pagination.pageSize,
      filter: searchForm.category || undefined
    });
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载记账分类数据失败"));
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  pagination.currentPage = 1;
  loadTableData();
}

function handleReset() {
  searchForm.category = "";
  pagination.currentPage = 1;
  loadTableData();
}

function handleCreate() {
  currentEditId.value = null;
  formData.category = "";
  dialogVisible.value = true;
}

function handleEdit(row: BookkeepingCategoryDto) {
  currentEditId.value = row.id;
  formData.category = row.category;
  dialogVisible.value = true;
}

async function handleDelete(row: BookkeepingCategoryDto) {
  const ok = await confirmDialog({
    title: "删除确认",
    message: `确定要删除分类 "${row.category}" 吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await bookkeepingCategoryApi.deleteCategory(row.id);
    toast.success("删除成功");
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除记账分类失败"));
  }
}

async function handleSubmit() {
  const name = (formData.category || "").trim();
  if (!name) {
    toast.warning("请输入分类名称");
    return;
  }
  if (name.length > 50) {
    toast.warning("分类名称长度不能超过 50 个字符");
    return;
  }

  submitting.value = true;
  try {
    if (currentEditId.value) {
      await bookkeepingCategoryApi.updateCategory(currentEditId.value, {
        category: name
      });
      toast.success("更新成功");
    } else {
      await bookkeepingCategoryApi.createCategory({ category: name });
      toast.success("创建成功");
    }
    dialogVisible.value = false;
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "保存记账分类失败"));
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
      <h1 class="card-title">记账分类管理</h1>
      <button
        v-permission="['DFApp.Bookkeeping.Category.Create']"
        type="button"
        class="btn btn-primary btn-sm"
        @click="handleCreate"
      >
        <Plus class="h-4 w-4" />
        新增分类
      </button>
    </div>

    <div class="card-body space-y-4">
      <div class="flex flex-wrap gap-2.5">
        <input
          v-model="searchForm.category"
          type="text"
          placeholder="请输入分类名称"
          class="input max-w-xs"
          @keyup.enter="handleSearch"
        />
        <button type="button" class="btn btn-primary" @click="handleSearch">
          <Search class="h-4 w-4" />
          搜索
        </button>
        <button type="button" class="btn btn-secondary" @click="handleReset">
          <RefreshCw class="h-4 w-4" />
          重置
        </button>
      </div>

      <AppLoading v-if="loading" />
      <AppEmpty v-else-if="tableData.length === 0" />

      <template v-else>
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>ID</th>
                <th>分类名称</th>
                <th>创建时间</th>
                <th>修改时间</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="row.id">
                <td>{{ row.id }}</td>
                <td class="font-medium text-slate-900">{{ row.category }}</td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.creationTime) }}
                </td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.lastModificationTime) }}
                </td>
                <td class="whitespace-nowrap text-right">
                  <button
                    v-permission="['DFApp.Bookkeeping.Category.Edit']"
                    type="button"
                    class="btn-link"
                    @click="handleEdit(row)"
                  >
                    编辑
                  </button>
                  <button
                    v-permission="['DFApp.Bookkeeping.Category.Delete']"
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
      <div>
        <label class="label">分类名称 *</label>
        <input
          v-model="formData.category"
          type="text"
          maxlength="50"
          placeholder="请输入分类名称"
          class="input"
          @keyup.enter="handleSubmit"
        />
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
          {{ submitting ? "提交中..." : "确定" }}
        </button>
      </template>
    </AppModal>
  </div>
</template>

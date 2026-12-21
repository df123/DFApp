<script setup lang="ts">
import { ref, reactive, onMounted } from "vue";
import { rssSourceApi } from "@/api/rssSource";
import type { RssSourceDto, CreateUpdateRssSourceDto } from "@/types/business";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";
import { formatDateTime } from "@/utils/format";

const searchForm = reactive({
  filter: "",
  isEnabled: undefined as boolean | undefined
});

const pagination = reactive({ page: 1, pageSize: 20, total: 0 });
const loading = ref(false);
const tableData = ref<RssSourceDto[]>([]);

const dialogVisible = ref(false);
const isEdit = ref(false);
const submitLoading = ref(false);
const formData = reactive<CreateUpdateRssSourceDto>({
  name: "",
  url: "",
  isEnabled: true,
  fetchIntervalMinutes: 5,
  maxItems: 50,
  query: "",
  remark: ""
});
let currentEditId: number | null = null;

async function fetchData() {
  loading.value = true;
  try {
    const result = await rssSourceApi.getList({
      pageIndex: pagination.page,
      pageSize: pagination.pageSize,
      filter: searchForm.filter || undefined,
      sorting: "CreationTime desc"
    });
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取RSS源列表失败"));
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  pagination.page = 1;
  fetchData();
}

function handleReset() {
  searchForm.filter = "";
  searchForm.isEnabled = undefined;
  handleSearch();
}

function handleAdd() {
  isEdit.value = false;
  currentEditId = null;
  Object.assign(formData, {
    name: "",
    url: "",
    isEnabled: true,
    fetchIntervalMinutes: 5,
    maxItems: 50,
    query: "",
    remark: ""
  });
  dialogVisible.value = true;
}

function handleEdit(row: RssSourceDto) {
  isEdit.value = true;
  currentEditId = row.id;
  Object.assign(formData, {
    name: row.name,
    url: row.url,
    isEnabled: row.isEnabled,
    fetchIntervalMinutes: row.fetchIntervalMinutes,
    maxItems: row.maxItems,
    query: row.query || "",
    remark: row.remark || ""
  });
  dialogVisible.value = true;
}

async function handleSubmit() {
  if (!formData.name.trim() || !formData.url.trim()) {
    toast.warning("请填写名称和 URL");
    return;
  }
  submitLoading.value = true;
  try {
    if (isEdit.value && currentEditId) {
      await rssSourceApi.update(currentEditId, formData);
      toast.success("更新成功");
    } else {
      await rssSourceApi.create(formData);
      toast.success("创建成功");
    }
    dialogVisible.value = false;
    fetchData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "提交失败"));
  } finally {
    submitLoading.value = false;
  }
}

async function handleDelete(row: RssSourceDto) {
  const ok = await confirmDialog({
    title: "确认删除",
    message: `确定要删除RSS源 “${row.name}” 吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await rssSourceApi.delete(row.id);
    toast.success("删除成功");
    fetchData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除失败"));
  }
}

async function handleTriggerFetch(row: RssSourceDto) {
  if (!row.isEnabled) {
    toast.warning("该RSS源未启用");
    return;
  }
  try {
    await rssSourceApi.triggerFetch(row.id);
    toast.success("已触发抓取任务");
    fetchData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "触发抓取失败"));
  }
}

onMounted(() => {
  fetchData();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">RSS源管理</h1>
      <button type="button" class="btn btn-primary btn-sm" @click="handleAdd">
        新增RSS源
      </button>
    </div>

    <div class="card-body space-y-4">
      <div class="flex flex-wrap gap-2.5">
        <input
          v-model="searchForm.filter"
          type="text"
          placeholder="搜索名称或URL"
          class="input max-w-xs"
          @keyup.enter="handleSearch"
        />
        <select
          v-model="searchForm.isEnabled"
          class="select w-32"
          @change="handleSearch"
        >
          <option :value="undefined">全部状态</option>
          <option :value="true">启用</option>
          <option :value="false">禁用</option>
        </select>
        <button type="button" class="btn btn-primary" @click="handleSearch">
          搜索
        </button>
        <button type="button" class="btn btn-secondary" @click="handleReset">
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
                <th>名称</th>
                <th>URL</th>
                <th>状态</th>
                <th>抓取间隔</th>
                <th>最大条目</th>
                <th>最后抓取时间</th>
                <th>抓取状态</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="row.id">
                <td class="font-medium">{{ row.name }}</td>
                <td class="max-w-xs truncate">{{ row.url }}</td>
                <td>
                  <AppBadge :variant="row.isEnabled ? 'success' : 'neutral'">
                    {{ row.isEnabled ? "启用" : "禁用" }}
                  </AppBadge>
                </td>
                <td>{{ row.fetchIntervalMinutes }} 分钟</td>
                <td>{{ row.maxItems }}</td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.lastFetchTime) }}
                </td>
                <td>
                  <div class="space-y-1">
                    <AppBadge
                      :variant="
                        row.fetchStatus === 1
                          ? 'success'
                          : row.fetchStatus === 2
                            ? 'danger'
                            : 'neutral'
                      "
                    >
                      {{
                        row.fetchStatus === 1
                          ? "成功"
                          : row.fetchStatus === 2
                            ? "失败"
                            : "未开始"
                      }}
                    </AppBadge>
                    <p
                      v-if="row.fetchStatus === 2 && row.errorMessage"
                      class="max-w-xs truncate text-xs text-rose-600"
                      :title="row.errorMessage"
                    >
                      {{ row.errorMessage }}
                    </p>
                  </div>
                </td>
                <td class="whitespace-nowrap text-right">
                  <button
                    type="button"
                    class="btn-link"
                    @click="handleTriggerFetch(row)"
                  >
                    立即抓取
                  </button>
                  <button
                    type="button"
                    class="btn-link ml-1.5"
                    @click="handleEdit(row)"
                  >
                    编辑
                  </button>
                  <button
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
          v-model:page="pagination.page"
          v-model:page-size="pagination.pageSize"
          :total="pagination.total"
          @change="fetchData"
        />
      </template>
    </div>

    <AppModal
      v-model="dialogVisible"
      :title="isEdit ? '编辑RSS源' : '新增RSS源'"
    >
      <div class="space-y-4">
        <div>
          <label class="label">名称 *</label>
          <input
            v-model="formData.name"
            type="text"
            placeholder="请输入RSS源名称"
            class="input"
          />
        </div>
        <div>
          <label class="label">URL *</label>
          <input
            v-model="formData.url"
            type="url"
            placeholder="请输入RSS Feed URL"
            class="input"
          />
        </div>
        <div class="flex items-center gap-2 text-sm">
          <input
            id="rss-enabled"
            v-model="formData.isEnabled"
            type="checkbox"
            class="h-4 w-4 accent-emerald-600"
          />
          <label for="rss-enabled">启用此 RSS 源</label>
        </div>
        <div class="grid grid-cols-2 gap-3">
          <div>
            <label class="label">抓取间隔(分钟)</label>
            <input
              v-model.number="formData.fetchIntervalMinutes"
              type="number"
              min="1"
              max="1440"
              class="input"
            />
          </div>
          <div>
            <label class="label">最大条目数</label>
            <input
              v-model.number="formData.maxItems"
              type="number"
              min="1"
              max="1000"
              class="input"
            />
          </div>
        </div>
        <div>
          <label class="label">搜索关键词（可选）</label>
          <input
            v-model="formData.query"
            type="text"
            placeholder="用于过滤RSS条目"
            class="input"
          />
        </div>
        <div>
          <label class="label">备注</label>
          <textarea
            v-model="formData.remark"
            rows="2"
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
          :disabled="submitLoading"
          @click="handleSubmit"
        >
          确定
        </button>
      </template>
    </AppModal>
  </div>
</template>

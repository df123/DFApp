<script setup lang="ts">
import { ref, reactive, onMounted } from "vue";
import { keywordFilterApi } from "@/api/keywordFilter";
import type {
  KeywordFilterRuleDto,
  CreateUpdateKeywordFilterRuleDto,
  KeywordFilterTestResultDto
} from "@/types/business";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";

const searchKeyword = ref("");
const searchFilterType = ref<number | null>(null);
const searchMatchMode = ref<number | null>(null);
const searchEnabled = ref<boolean | null>(null);

const loading = ref(false);
const tableData = ref<KeywordFilterRuleDto[]>([]);
const currentPage = ref(1);
const pageSize = ref(20);
const total = ref(0);

const dialogVisible = ref(false);
const dialogTitle = ref("");
const editingId = ref<number | null>(null);
const submitting = ref(false);
const formData = reactive<CreateUpdateKeywordFilterRuleDto>({
  keyword: "",
  matchMode: 0,
  filterType: 0,
  priority: 100,
  isEnabled: true,
  isCaseSensitive: false,
  remark: ""
});

const testDialogVisible = ref(false);
const testFileName = ref("");
const testResult = ref<KeywordFilterTestResultDto | null>(null);

function getMatchModeText(mode: number): string {
  return ["包含", "开头", "结尾", "完全匹配", "正则表达式"][mode] || "未知";
}

function getMatchModeVariant(mode: number) {
  return (["primary", "success", "warning", "info", "danger"] as const)[mode] || "primary";
}

function getPriorityVariant(priority: number) {
  if (priority <= 10) return "danger" as const;
  if (priority <= 50) return "warning" as const;
  if (priority <= 100) return "primary" as const;
  return "neutral" as const;
}

async function loadData() {
  loading.value = true;
  try {
    const response = await keywordFilterApi.getList({
      filter: searchKeyword.value,
      pageIndex: currentPage.value,
      pageSize: pageSize.value
    });
    tableData.value = response.items || [];
    total.value = response.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载数据失败"));
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  currentPage.value = 1;
  loadData();
}

function handleCreate() {
  dialogTitle.value = "新增过滤规则";
  editingId.value = null;
  Object.assign(formData, {
    keyword: "",
    matchMode: 0,
    filterType: 0,
    priority: 100,
    isEnabled: true,
    isCaseSensitive: false,
    remark: ""
  });
  dialogVisible.value = true;
}

function handleEdit(row: KeywordFilterRuleDto) {
  dialogTitle.value = "编辑过滤规则";
  editingId.value = row.id;
  Object.assign(formData, {
    keyword: row.keyword,
    matchMode: row.matchMode,
    filterType: row.filterType,
    priority: row.priority,
    isEnabled: row.isEnabled,
    isCaseSensitive: row.isCaseSensitive,
    remark: row.remark || ""
  });
  dialogVisible.value = true;
}

async function handleSubmit() {
  if (!formData.keyword.trim() || formData.keyword.length > 200) {
    toast.warning("请输入 1-200 字符的关键词");
    return;
  }
  submitting.value = true;
  try {
    if (editingId.value === null) {
      await keywordFilterApi.create(formData);
      toast.success("新增成功");
    } else {
      await keywordFilterApi.update(editingId.value, formData);
      toast.success("编辑成功");
    }
    dialogVisible.value = false;
    loadData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "保存失败"));
  } finally {
    submitting.value = false;
  }
}

async function handleDelete(row: KeywordFilterRuleDto) {
  const ok = await confirmDialog({
    title: "确认删除",
    message: "确定要删除这条规则吗？",
    danger: true
  });
  if (!ok) return;

  try {
    await keywordFilterApi.delete(row.id);
    toast.success("删除成功");
    loadData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除失败"));
  }
}

async function handleToggleStatus(row: KeywordFilterRuleDto) {
  const next = !row.isEnabled;
  row.isEnabled = next;
  try {
    await keywordFilterApi.toggleRule(row.id, next);
    toast.success(next ? "已启用" : "已禁用");
  } catch (error) {
    row.isEnabled = !next;
    toast.error(extractErrorMessage(error, "切换状态失败"));
  }
}

function handleTest(row: KeywordFilterRuleDto) {
  testResult.value = null;
  testFileName.value = `${row.keyword}_test.txt`;
  testDialogVisible.value = true;
}

async function handleTestFile() {
  if (!testFileName.value.trim()) {
    toast.warning("请输入要测试的文件名");
    return;
  }
  try {
    testResult.value = await keywordFilterApi.testFilter(testFileName.value);
  } catch (error) {
    toast.error(extractErrorMessage(error, "测试失败"));
  }
}

onMounted(() => {
  loadData();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">关键词过滤规则管理</h1>
      <button
        type="button"
        class="btn btn-primary btn-sm"
        @click="handleCreate"
      >
        新增规则
      </button>
    </div>

    <div class="card-body space-y-4">
      <div class="grid grid-cols-1 gap-2.5 sm:grid-cols-2 lg:grid-cols-4">
        <input
          v-model="searchKeyword"
          type="text"
          placeholder="搜索关键词"
          class="input"
          @keyup.enter="handleSearch"
        />
        <select
          v-model="searchFilterType"
          class="select"
          @change="handleSearch"
        >
          <option :value="null">全部过滤类型</option>
          <option :value="0">黑名单</option>
          <option :value="1">白名单</option>
        </select>
        <select v-model="searchMatchMode" class="select" @change="handleSearch">
          <option :value="null">全部匹配模式</option>
          <option :value="0">包含</option>
          <option :value="1">开头</option>
          <option :value="2">结尾</option>
          <option :value="3">完全匹配</option>
          <option :value="4">正则表达式</option>
        </select>
        <select v-model="searchEnabled" class="select" @change="handleSearch">
          <option :value="null">全部启用状态</option>
          <option :value="true">已启用</option>
          <option :value="false">已禁用</option>
        </select>
      </div>

      <AppLoading v-if="loading" />
      <AppEmpty v-else-if="tableData.length === 0" />

      <template v-else>
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>关键词</th>
                <th>匹配模式</th>
                <th>过滤类型</th>
                <th>启用</th>
                <th>优先级</th>
                <th>大小写敏感</th>
                <th>备注</th>
                <th>创建时间</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="row.id">
                <td class="font-medium">{{ row.keyword }}</td>
                <td>
                  <AppBadge :variant="getMatchModeVariant(row.matchMode)">
                    {{ getMatchModeText(row.matchMode) }}
                  </AppBadge>
                </td>
                <td>
                  <AppBadge :variant="row.filterType === 0 ? 'danger' : 'success'">
                    {{ row.filterType === 0 ? "黑名单" : "白名单" }}
                  </AppBadge>
                </td>
                <td>
                  <input
                    type="checkbox"
                    :checked="row.isEnabled"
                    class="h-4 w-4 accent-emerald-600"
                    @change="handleToggleStatus(row)"
                  />
                </td>
                <td>
                  <AppBadge :variant="getPriorityVariant(row.priority)">
                    {{ row.priority }}
                  </AppBadge>
                </td>
                <td>
                  <AppBadge :variant="row.isCaseSensitive ? 'warning' : 'neutral'">
                    {{ row.isCaseSensitive ? "是" : "否" }}
                  </AppBadge>
                </td>
                <td class="max-w-xs truncate">{{ row.remark || "-" }}</td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ row.creationTime }}
                </td>
                <td class="whitespace-nowrap text-right">
                  <button
                    type="button"
                    class="btn-link"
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
                  <button
                    type="button"
                    class="btn-link ml-1.5"
                    @click="handleTest(row)"
                  >
                    测试
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>

        <AppPagination
          v-model:page="currentPage"
          v-model:page-size="pageSize"
          :total="total"
          @change="loadData"
        />
      </template>
    </div>

    <AppModal v-model="dialogVisible" :title="dialogTitle">
      <div class="space-y-4">
        <div>
          <label class="label">关键词 *</label>
          <textarea
            v-if="formData.matchMode === 4"
            v-model="formData.keyword"
            rows="3"
            placeholder="请输入正则表达式"
            class="textarea"
          />
          <input
            v-else
            v-model="formData.keyword"
            type="text"
            placeholder="请输入关键词"
            class="input"
          />
        </div>
        <div class="grid grid-cols-2 gap-3">
          <div>
            <label class="label">匹配模式</label>
            <select v-model.number="formData.matchMode" class="select">
              <option :value="0">包含</option>
              <option :value="1">以...开头</option>
              <option :value="2">以...结尾</option>
              <option :value="3">完全匹配</option>
              <option :value="4">正则表达式</option>
            </select>
          </div>
          <div>
            <label class="label">过滤类型</label>
            <select v-model.number="formData.filterType" class="select">
              <option :value="0">黑名单（匹配将过滤）</option>
              <option :value="1">白名单（匹配才保留）</option>
            </select>
          </div>
        </div>
        <div>
          <label class="label">优先级 (0-999，越小越高)</label>
          <input
            v-model.number="formData.priority"
            type="number"
            min="0"
            max="999"
            class="input"
          />
        </div>
        <div class="flex gap-6 text-sm text-slate-700">
          <label class="inline-flex items-center gap-2">
            <input
              v-model="formData.isEnabled"
              type="checkbox"
              class="h-4 w-4 accent-emerald-600"
            />
            启用
          </label>
          <label class="inline-flex items-center gap-2">
            <input
              v-model="formData.isCaseSensitive"
              type="checkbox"
              class="h-4 w-4 accent-emerald-600"
            />
            大小写敏感
          </label>
        </div>
        <div>
          <label class="label">备注</label>
          <textarea
            v-model="formData.remark"
            rows="2"
            maxlength="500"
            placeholder="请输入备注信息（可选）"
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

    <AppModal v-model="testDialogVisible" title="过滤规则测试" width="lg">
      <div class="space-y-4">
        <div class="flex gap-2">
          <input
            v-model="testFileName"
            type="text"
            placeholder="请输入要测试的文件名"
            class="input"
            @keyup.enter="handleTestFile"
          />
          <button
            type="button"
            class="btn btn-primary shrink-0"
            @click="handleTestFile"
          >
            测试
          </button>
        </div>

        <div v-if="testResult" class="space-y-3">
          <div
            :class="[
              'rounded-xl px-4 py-3 text-sm font-medium',
              testResult.shouldFilter
                ? 'bg-rose-50 text-rose-800 ring-1 ring-rose-200'
                : 'bg-emerald-50 text-emerald-800 ring-1 ring-emerald-200'
            ]"
          >
            {{ testResult.shouldFilter ? "文件将被过滤" : "文件将被保留" }}
          </div>

          <div v-if="testResult.matchingRules.length > 0" class="table-wrap">
            <table class="data-table">
              <thead>
                <tr>
                  <th>关键词</th>
                  <th>匹配模式</th>
                  <th>过滤类型</th>
                  <th>优先级</th>
                  <th>匹配文本</th>
                </tr>
              </thead>
              <tbody>
                <tr
                  v-for="(r, idx) in testResult.matchingRules"
                  :key="idx"
                >
                  <td>{{ r.keyword }}</td>
                  <td>{{ getMatchModeText(r.matchMode) }}</td>
                  <td>
                    <AppBadge :variant="r.filterType === 0 ? 'danger' : 'success'">
                      {{ r.filterType === 0 ? "黑名单" : "白名单" }}
                    </AppBadge>
                  </td>
                  <td>{{ r.priority }}</td>
                  <td>{{ r.matchedText }}</td>
                </tr>
              </tbody>
            </table>
          </div>
          <div v-else class="text-xs text-slate-500">未匹配到任何规则</div>

          <div class="rounded-xl bg-slate-50 p-3 text-xs text-slate-700">
            <strong>判断理由：</strong> {{ testResult.reason }}
          </div>
        </div>
      </div>
    </AppModal>
  </div>
</template>

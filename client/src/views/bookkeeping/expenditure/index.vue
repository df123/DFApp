<script setup lang="ts">
import { ref, reactive, onMounted, computed } from "vue";
import { Plus, Search, RefreshCw } from "lucide-vue-next";
import {
  useBookkeepingExpenditureApi,
  useBookkeepingCategoryApi
} from "@/api/bookkeeping";
import {
  electricVehicleApi,
  electricVehicleCostApi
} from "@/api/electric-vehicle";
import type {
  BookkeepingExpenditureDto,
  CreateUpdateBookkeepingExpenditureDto,
  BookkeepingCategoryDto,
  ElectricVehicleDto,
  CreateUpdateElectricVehicleCostDto
} from "@/types/api";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";
import { formatDate, formatDateTime, formatMoney } from "@/utils/format";

const expenditureApi = useBookkeepingExpenditureApi();
const categoryApi = useBookkeepingCategoryApi();

const loading = ref(false);
const submitting = ref(false);
const dialogVisible = ref(false);

const searchForm = reactive({
  filter: "",
  categoryId: undefined as number | undefined,
  isBelongToSelf: undefined as boolean | undefined
});

const pagination = reactive({
  pageSize: 10,
  currentPage: 1,
  total: 0
});

const tableData = ref<BookkeepingExpenditureDto[]>([]);
const categories = ref<BookkeepingCategoryDto[]>([]);
const pageTotal = ref(0);
const currentMonthTotal = ref(0);
const total = ref(0);

const formData = ref<CreateUpdateBookkeepingExpenditureDto>({
  expenditureDate: null,
  expenditure: 0,
  remark: "",
  isBelongToSelf: true,
  categoryId: 0
});

const currentEditId = ref<number | null>(null);

const carCostDialogVisible = ref(false);
const carCostSubmitting = ref(false);
const carCostVehicles = ref<ElectricVehicleDto[]>([]);
const carCostFormData = ref<CreateUpdateElectricVehicleCostDto>({
  costDate: null,
  amount: 0,
  isBelongToSelf: true,
  costType: 3,
  vehicleId: "",
  remark: ""
});

const dialogTitle = computed(() =>
  currentEditId.value ? "编辑支出" : "新增支出"
);

async function loadCategories() {
  try {
    const result = await categoryApi.getCategories({ pageSize: 1000 });
    categories.value = result.items || [];
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载分类数据失败"));
  }
}

async function loadTableData() {
  loading.value = true;
  try {
    const result = await expenditureApi.getExpenditures({
      pageIndex: pagination.currentPage,
      pageSize: pagination.pageSize,
      filter: searchForm.filter || undefined,
      categoryId: searchForm.categoryId,
      isBelongToSelf: searchForm.isBelongToSelf,
      sorting: "ExpenditureDate DESC"
    });
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;

    const now = new Date();
    const year = now.getFullYear();
    const month = String(now.getMonth() + 1).padStart(2, "0");
    const lastDay = String(new Date(year, now.getMonth() + 1, 0).getDate()).padStart(2, "0");
    const monthStart = `${year}-${month}-01`;
    const monthEnd = `${year}-${month}-${lastDay}`;

    const filterParams = {
      filter: searchForm.filter || undefined,
      categoryId: searchForm.categoryId,
      isBelongToSelf: searchForm.isBelongToSelf
    };

    const [totalAmount, monthAmount] = await Promise.all([
      expenditureApi.getTotalExpenditure(filterParams),
      expenditureApi.getTotalExpenditure({
        ...filterParams,
        startDate: monthStart,
        endDate: monthEnd
      })
    ]);

    pageTotal.value = tableData.value.reduce(
      (sum, item) => sum + Number(item.expenditure || 0),
      0
    );
    currentMonthTotal.value = Number(monthAmount || 0);
    total.value = Number(totalAmount || 0);
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载支出数据失败"));
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  pagination.currentPage = 1;
  loadTableData();
}

function handleReset() {
  searchForm.filter = "";
  searchForm.categoryId = undefined;
  searchForm.isBelongToSelf = undefined;
  pagination.currentPage = 1;
  loadTableData();
}

function handleCreate() {
  currentEditId.value = null;
  const defaultCategory =
    categories.value.find(c => c.category === "食") ||
    categories.value.find(c => c.id === 1) ||
    categories.value[0];
  formData.value = {
    expenditureDate: new Date().toISOString().split("T")[0],
    expenditure: 0,
    remark: "",
    isBelongToSelf: true,
    categoryId: defaultCategory?.id ?? 1
  };
  dialogVisible.value = true;
}

function handleEdit(row: BookkeepingExpenditureDto) {
  currentEditId.value = row.id;
  formData.value = {
    expenditureDate: row.expenditureDate
      ? row.expenditureDate.split("T")[0]
      : null,
    expenditure: row.expenditure,
    remark: row.remark || "",
    isBelongToSelf: row.isBelongToSelf,
    categoryId: row.categoryId
  };
  dialogVisible.value = true;
}

async function handleDelete(row: BookkeepingExpenditureDto) {
  const ok = await confirmDialog({
    title: "删除确认",
    message: "确定要删除这条支出记录吗？",
    danger: true
  });
  if (!ok) return;

  try {
    await expenditureApi.deleteExpenditure(row.id);
    toast.success("删除成功");
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除支出记录失败"));
  }
}

async function loadCarCostVehicles() {
  try {
    const result = await electricVehicleApi.getVehicles({ pageSize: 1000 });
    carCostVehicles.value = result.items || [];
  } catch {
    // 忽略加载失败
  }
}

function openCarCostDialog(
  expenditureData: CreateUpdateBookkeepingExpenditureDto
) {
  carCostFormData.value = {
    costDate: expenditureData.expenditureDate,
    amount: expenditureData.expenditure,
    isBelongToSelf: expenditureData.isBelongToSelf,
    costType: 3,
    vehicleId:
      carCostVehicles.value.length === 1 ? carCostVehicles.value[0].id : "",
    remark: expenditureData.remark || ""
  };
  carCostDialogVisible.value = true;
}

async function handleCarCostSubmit() {
  if (!carCostFormData.value.costDate) {
    toast.warning("请选择日期");
    return;
  }
  if (!carCostFormData.value.amount || carCostFormData.value.amount <= 0) {
    toast.warning("金额必须大于 0");
    return;
  }
  if (!carCostFormData.value.vehicleId) {
    toast.warning("请选择车辆");
    return;
  }

  carCostSubmitting.value = true;
  try {
    await electricVehicleCostApi.createCost(carCostFormData.value);
    toast.success("已导入到车成本记录");
    carCostDialogVisible.value = false;
  } catch (error) {
    toast.error(extractErrorMessage(error, "导入车成本记录失败"));
  } finally {
    carCostSubmitting.value = false;
  }
}

async function handleSubmit() {
  if (!formData.value.expenditureDate) {
    toast.warning("请选择支出日期");
    return;
  }
  if (!formData.value.expenditure || formData.value.expenditure <= 0) {
    toast.warning("支出金额必须大于 0");
    return;
  }
  if (!formData.value.categoryId) {
    toast.warning("请选择分类");
    return;
  }

  const submittedSnapshot = { ...formData.value };
  submitting.value = true;
  try {
    if (currentEditId.value) {
      await expenditureApi.updateExpenditure(
        currentEditId.value,
        formData.value
      );
      toast.success("更新成功");
    } else {
      await expenditureApi.createExpenditure(formData.value);
      toast.success("创建成功");
    }

    dialogVisible.value = false;
    loadTableData();

    // 当分类名称为“车”时，提示同步导入车辆成本记录
    const selectedCategory = categories.value.find(
      c => c.id === submittedSnapshot.categoryId
    );
    if (selectedCategory && selectedCategory.category === "车") {
      const importOk = await confirmDialog({
        title: "导入提示",
        message: "是否将该支出导入到车的成本记录？",
        confirmText: "导入",
        cancelText: "不导入"
      });
      if (importOk) {
        await loadCarCostVehicles();
        openCarCostDialog(submittedSnapshot);
      }
    }
  } catch (error) {
    toast.error(extractErrorMessage(error, "保存支出记录失败"));
  } finally {
    submitting.value = false;
  }
}

onMounted(() => {
  loadCategories();
  loadTableData();
});
</script>

<template>
  <div class="space-y-4">
    <div class="card">
      <div class="card-header">
        <h1 class="card-title">支出管理</h1>
        <button
          v-permission="['DFApp.Bookkeeping.Expenditure.Create']"
          type="button"
          class="btn btn-primary btn-sm"
          @click="handleCreate"
        >
          <Plus class="h-4 w-4" />
          新增
        </button>
      </div>

      <div class="card-body space-y-4">
        <!-- 筛选条件 -->
        <div class="grid grid-cols-1 gap-2.5 sm:grid-cols-2 lg:grid-cols-4">
          <input
            v-model="searchForm.filter"
            type="text"
            placeholder="搜索关键词 / 备注"
            class="input"
            @keyup.enter="handleSearch"
          />
          <select v-model="searchForm.categoryId" class="select">
            <option :value="undefined">全部分类</option>
            <option v-for="c in categories" :key="c.id" :value="c.id">
              {{ c.category }}
            </option>
          </select>
          <select v-model="searchForm.isBelongToSelf" class="select">
            <option :value="undefined">全部归属</option>
            <option :value="true">个人</option>
            <option :value="false">家庭</option>
          </select>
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
          <!-- 桌面端表格 -->
          <div class="table-wrap hidden md:block">
            <table class="data-table">
              <thead>
                <tr>
                  <th>支出日期</th>
                  <th>支出金额</th>
                  <th>归属</th>
                  <th>分类</th>
                  <th>备注</th>
                  <th>创建时间</th>
                  <th class="text-right">操作</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="row in tableData" :key="row.id">
                  <td class="whitespace-nowrap">
                    {{ formatDate(row.expenditureDate) }}
                  </td>
                  <td class="font-semibold text-rose-600">
                    {{ formatMoney(row.expenditure) }}
                  </td>
                  <td>
                    <AppBadge
                      :variant="row.isBelongToSelf ? 'primary' : 'success'"
                    >
                      {{ row.isBelongToSelf ? "个人" : "家庭" }}
                    </AppBadge>
                  </td>
                  <td>{{ row.category?.category || "-" }}</td>
                  <td class="max-w-xs truncate" :title="row.remark || ''">
                    {{ row.remark || "-" }}
                  </td>
                  <td class="whitespace-nowrap text-xs text-slate-500">
                    {{ formatDateTime(row.creationTime) }}
                  </td>
                  <td class="whitespace-nowrap text-right">
                    <button
                      v-permission="['DFApp.Bookkeeping.Expenditure.Edit']"
                      type="button"
                      class="btn-link"
                      @click="handleEdit(row)"
                    >
                      编辑
                    </button>
                    <button
                      v-permission="['DFApp.Bookkeeping.Expenditure.Delete']"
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

          <!-- 移动端卡片列表 -->
          <div class="space-y-2.5 md:hidden">
            <div
              v-for="item in tableData"
              :key="item.id"
              class="rounded-xl border border-slate-200 bg-white p-3.5"
            >
              <div class="flex items-center justify-between">
                <span class="text-base font-bold text-rose-600">
                  {{ formatMoney(item.expenditure) }}
                </span>
                <AppBadge
                  :variant="item.isBelongToSelf ? 'primary' : 'success'"
                >
                  {{ item.isBelongToSelf ? "个人" : "家庭" }}
                </AppBadge>
              </div>
              <div class="mt-2 space-y-1 text-xs text-slate-600">
                <div class="flex justify-between">
                  <span class="text-slate-400">日期</span>
                  <span>{{ formatDate(item.expenditureDate) }}</span>
                </div>
                <div class="flex justify-between">
                  <span class="text-slate-400">分类</span>
                  <span>{{ item.category?.category || "-" }}</span>
                </div>
                <div v-if="item.remark" class="flex justify-between gap-4">
                  <span class="shrink-0 text-slate-400">备注</span>
                  <span class="truncate text-right">{{ item.remark }}</span>
                </div>
              </div>
              <div class="mt-3 flex gap-2 border-t border-slate-100 pt-2.5">
                <button
                  v-permission="['DFApp.Bookkeeping.Expenditure.Edit']"
                  type="button"
                  class="btn btn-secondary btn-sm flex-1"
                  @click="handleEdit(item)"
                >
                  编辑
                </button>
                <button
                  v-permission="['DFApp.Bookkeeping.Expenditure.Delete']"
                  type="button"
                  class="btn btn-danger btn-sm flex-1"
                  @click="handleDelete(item)"
                >
                  删除
                </button>
              </div>
            </div>
          </div>

          <AppPagination
            v-model:page="pagination.currentPage"
            v-model:page-size="pagination.pageSize"
            :total="pagination.total"
            @change="loadTableData"
          />
        </template>

        <!-- 汇总栏 -->
        <div
          class="grid grid-cols-1 gap-3 rounded-xl bg-emerald-50/70 p-3.5 ring-1 ring-emerald-100 sm:grid-cols-3"
        >
          <div>
            <div class="text-xs text-slate-500">本页合计</div>
            <div class="mt-0.5 text-lg font-bold text-emerald-700">
              {{ formatMoney(pageTotal) }}
            </div>
          </div>
          <div>
            <div class="text-xs text-slate-500">当月支出</div>
            <div class="mt-0.5 text-lg font-bold text-sky-700">
              {{ formatMoney(currentMonthTotal) }}
            </div>
          </div>
          <div>
            <div class="text-xs text-slate-500">筛选总计</div>
            <div class="mt-0.5 text-lg font-bold text-rose-600">
              {{ formatMoney(total) }}
            </div>
          </div>
        </div>
      </div>
    </div>

    <!-- 新增/编辑支出弹窗 -->
    <AppModal v-model="dialogVisible" :title="dialogTitle">
      <div class="space-y-4">
        <div>
          <label class="label">支出日期 *</label>
          <input
            v-model="formData.expenditureDate"
            type="date"
            class="input"
          />
        </div>
        <div>
          <label class="label">支出金额 *</label>
          <input
            v-model.number="formData.expenditure"
            type="number"
            step="0.01"
            min="0"
            placeholder="请输入支出金额"
            class="input"
          />
        </div>
        <div>
          <label class="label">分类 *</label>
          <select v-model="formData.categoryId" class="select">
            <option v-for="c in categories" :key="c.id" :value="c.id">
              {{ c.category }}
            </option>
          </select>
        </div>
        <div>
          <label class="label">归属 *</label>
          <div class="flex gap-4 pt-1 text-sm">
            <label class="inline-flex items-center gap-1.5">
              <input
                v-model="formData.isBelongToSelf"
                type="radio"
                :value="true"
                class="accent-emerald-600"
              />
              个人
            </label>
            <label class="inline-flex items-center gap-1.5">
              <input
                v-model="formData.isBelongToSelf"
                type="radio"
                :value="false"
                class="accent-emerald-600"
              />
              家庭
            </label>
          </div>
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
          {{ submitting ? "提交中..." : "确定" }}
        </button>
      </template>
    </AppModal>

    <!-- 导入到车成本记录弹窗 -->
    <AppModal v-model="carCostDialogVisible" title="导入到车成本记录">
      <div class="space-y-4">
        <div>
          <label class="label">日期 *</label>
          <input v-model="carCostFormData.costDate" type="date" class="input" />
        </div>
        <div>
          <label class="label">金额 *</label>
          <input
            v-model.number="carCostFormData.amount"
            type="number"
            step="0.01"
            min="0"
            class="input"
          />
        </div>
        <div>
          <label class="label">归属 *</label>
          <div class="flex gap-4 pt-1 text-sm">
            <label class="inline-flex items-center gap-1.5">
              <input
                v-model="carCostFormData.isBelongToSelf"
                type="radio"
                :value="true"
                class="accent-emerald-600"
              />
              个人
            </label>
            <label class="inline-flex items-center gap-1.5">
              <input
                v-model="carCostFormData.isBelongToSelf"
                type="radio"
                :value="false"
                class="accent-emerald-600"
              />
              家庭
            </label>
          </div>
        </div>
        <div>
          <label class="label">类型 *</label>
          <select v-model="carCostFormData.costType" class="select">
            <option :value="1">保养</option>
            <option :value="2">保险</option>
            <option :value="3">其他</option>
            <option :value="4">过路费</option>
            <option :value="5">停车</option>
            <option :value="6">维修</option>
          </select>
        </div>
        <div>
          <label class="label">车辆 *</label>
          <select v-model="carCostFormData.vehicleId" class="select">
            <option value="">请选择车辆</option>
            <option v-for="v in carCostVehicles" :key="v.id" :value="v.id">
              {{ v.name }}
            </option>
          </select>
        </div>
        <div>
          <label class="label">备注</label>
          <textarea
            v-model="carCostFormData.remark"
            rows="2"
            placeholder="请输入备注"
            class="textarea"
          />
        </div>
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="carCostDialogVisible = false"
        >
          取消
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="carCostSubmitting"
          @click="handleCarCostSubmit"
        >
          {{ carCostSubmitting ? "提交中..." : "确定" }}
        </button>
      </template>
    </AppModal>
  </div>
</template>

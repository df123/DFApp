<script setup lang="ts">
import { ref, reactive, onMounted } from "vue";
import { Plus } from "lucide-vue-next";
import {
  electricVehicleApi,
  electricVehicleCostApi
} from "@/api/electric-vehicle";
import { CostType } from "@/types/api";
import type {
  ElectricVehicleDto,
  ElectricVehicleCostDto,
  CreateUpdateElectricVehicleCostDto
} from "@/types/api";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";
import { formatMoney } from "@/utils/format";

const loading = ref(false);
const submitting = ref(false);
const dialogVisible = ref(false);
const tableData = ref<ElectricVehicleCostDto[]>([]);
const vehicles = ref<ElectricVehicleDto[]>([]);

const pagination = reactive({ pageSize: 10, currentPage: 1, total: 0 });

const formData = ref<CreateUpdateElectricVehicleCostDto>({
  costDate: null,
  amount: 0,
  isBelongToSelf: true,
  costType: 2,
  vehicleId: "",
  remark: ""
});

const currentEditId = ref<string | null>(null);
const dialogTitle = ref("新增成本");

function getCostTypeName(type: number) {
  const map: Record<number, string> = {
    0: "充电",
    1: "保养",
    2: "保险",
    3: "其他",
    4: "过路费",
    5: "停车",
    6: "维修"
  };
  return map[type] || "未知";
}

function formatRemark(remark?: string) {
  if (!remark) return "-";
  if (remark.startsWith("ChargingRecord:")) {
    const parts = remark.split("|");
    if (parts.length > 1) return parts[1];
  }
  return remark;
}

async function loadVehicles() {
  try {
    const result = await electricVehicleApi.getVehicles({ pageSize: 1000 });
    vehicles.value = result.items || [];
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载车辆列表失败"));
  }
}

async function loadTableData() {
  loading.value = true;
  try {
    const result = await electricVehicleCostApi.getCosts({
      pageIndex: pagination.currentPage,
      pageSize: pagination.pageSize
    });
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载成本数据失败"));
  } finally {
    loading.value = false;
  }
}

function handleCreate() {
  currentEditId.value = null;
  formData.value = {
    costDate: new Date().toISOString().split("T")[0],
    amount: 0,
    isBelongToSelf: true,
    costType: 1,
    vehicleId: vehicles.value.length === 1 ? vehicles.value[0].id : "",
    remark: ""
  };
  dialogTitle.value = "新增成本";
  dialogVisible.value = true;
}

function handleEdit(row: ElectricVehicleCostDto) {
  if (row.costType === CostType.Charging) {
    toast.warning("充电类型的成本记录不能直接编辑，请通过充电记录进行管理");
    return;
  }
  currentEditId.value = row.id;
  formData.value = {
    costDate: row.costDate ? row.costDate.split("T")[0] : null,
    amount: row.amount,
    isBelongToSelf: row.isBelongToSelf,
    costType: row.costType,
    vehicleId: row.vehicleId,
    remark: row.remark || ""
  };
  dialogTitle.value = "编辑成本";
  dialogVisible.value = true;
}

async function handleDelete(row: ElectricVehicleCostDto) {
  if (row.costType === CostType.Charging) {
    toast.warning("充电类型的成本记录不能直接删除，请通过充电记录进行管理");
    return;
  }
  const ok = await confirmDialog({
    title: "删除确认",
    message: "确定要删除这条成本记录吗？",
    danger: true
  });
  if (!ok) return;

  try {
    await electricVehicleCostApi.deleteCost(row.id);
    toast.success("删除成功");
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除失败"));
  }
}

async function handleSubmit() {
  if (!formData.value.costDate) {
    toast.warning("请选择日期");
    return;
  }
  if (!formData.value.amount || formData.value.amount <= 0) {
    toast.warning("金额必须大于 0");
    return;
  }
  if (!formData.value.vehicleId) {
    toast.warning("请选择车辆");
    return;
  }

  submitting.value = true;
  try {
    if (currentEditId.value) {
      await electricVehicleCostApi.updateCost(
        currentEditId.value,
        formData.value
      );
      toast.success("更新成功");
    } else {
      await electricVehicleCostApi.createCost(formData.value);
      toast.success("创建成功");
    }
    dialogVisible.value = false;
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "保存失败"));
  } finally {
    submitting.value = false;
  }
}

onMounted(() => {
  loadVehicles();
  loadTableData();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">成本记录</h1>
      <button type="button" class="btn btn-primary btn-sm" @click="handleCreate">
        <Plus class="h-4 w-4" />
        新增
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
                <th>日期</th>
                <th>金额</th>
                <th>归属</th>
                <th>类型</th>
                <th>车辆</th>
                <th>备注</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="row.id">
                <td class="whitespace-nowrap">
                  {{ row.costDate ? row.costDate.split("T")[0] : "-" }}
                </td>
                <td class="font-semibold text-rose-600">
                  {{ formatMoney(row.amount) }}
                </td>
                <td>
                  <AppBadge :variant="row.isBelongToSelf ? 'primary' : 'success'">
                    {{ row.isBelongToSelf ? "个人" : "家庭" }}
                  </AppBadge>
                </td>
                <td>{{ getCostTypeName(row.costType) }}</td>
                <td>{{ row.vehicle?.name || "-" }}</td>
                <td class="max-w-xs truncate">
                  {{ formatRemark(row.remark) }}
                </td>
                <td class="whitespace-nowrap text-right">
                  <template v-if="row.costType !== CostType.Charging">
                    <button
                      type="button"
                      class="btn-link"
                      @click="handleEdit(row)"
                    >
                      编辑
                    </button>
                    <button
                      type="button"
                      class="btn-link-danger ml-2"
                      @click="handleDelete(row)"
                    >
                      删除
                    </button>
                  </template>
                  <span v-else class="text-xs text-slate-400">自动同步</span>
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
          <label class="label">日期 *</label>
          <input v-model="formData.costDate" type="date" class="input" />
        </div>
        <div>
          <label class="label">金额 *</label>
          <input
            v-model.number="formData.amount"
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
          <label class="label">类型 *</label>
          <select v-model="formData.costType" class="select">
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
          <select v-model="formData.vehicleId" class="select">
            <option value="">请选择车辆</option>
            <option v-for="v in vehicles" :key="v.id" :value="v.id">
              {{ v.name }}
            </option>
          </select>
        </div>
        <div>
          <label class="label">备注</label>
          <textarea
            v-model="formData.remark"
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

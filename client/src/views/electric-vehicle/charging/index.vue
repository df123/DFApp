<script setup lang="ts">
import { ref, reactive, onMounted } from "vue";
import { Plus } from "lucide-vue-next";
import {
  electricVehicleApi,
  electricVehicleChargingRecordApi
} from "@/api/electric-vehicle";
import type {
  ElectricVehicleDto,
  ElectricVehicleChargingRecordDto,
  CreateUpdateElectricVehicleChargingRecordDto
} from "@/types/api";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";
import { formatMoney } from "@/utils/format";

const loading = ref(false);
const submitting = ref(false);
const dialogVisible = ref(false);
const tableData = ref<ElectricVehicleChargingRecordDto[]>([]);
const vehicles = ref<ElectricVehicleDto[]>([]);

const pagination = reactive({ pageSize: 10, currentPage: 1, total: 0 });

const formData = ref<CreateUpdateElectricVehicleChargingRecordDto>({
  chargingDate: "",
  energy: undefined,
  amount: 0,
  vehicleId: ""
});

const currentEditId = ref<string | null>(null);
const dialogTitle = ref("新增充电记录");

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
    const result = await electricVehicleChargingRecordApi.getChargingRecords({
      pageIndex: pagination.currentPage,
      pageSize: pagination.pageSize
    });
    tableData.value = (result.items || []).sort(
      (a, b) =>
        new Date(b.chargingDate).getTime() - new Date(a.chargingDate).getTime()
    );
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载充电数据失败"));
  } finally {
    loading.value = false;
  }
}

function handleCreate() {
  currentEditId.value = null;
  formData.value = {
    chargingDate: new Date().toISOString().split("T")[0],
    energy: undefined,
    amount: 0,
    vehicleId: vehicles.value.length === 1 ? vehicles.value[0].id : ""
  };
  dialogTitle.value = "新增充电记录";
  dialogVisible.value = true;
}

function handleEdit(row: ElectricVehicleChargingRecordDto) {
  currentEditId.value = row.id;
  formData.value = {
    chargingDate: row.chargingDate ? row.chargingDate.split("T")[0] : "",
    energy: row.energy,
    amount: row.amount,
    vehicleId: row.vehicleId
  };
  dialogTitle.value = "编辑充电记录";
  dialogVisible.value = true;
}

async function handleDelete(row: ElectricVehicleChargingRecordDto) {
  const ok = await confirmDialog({
    title: "删除确认",
    message: "确定要删除这条充电记录吗？",
    danger: true
  });
  if (!ok) return;

  try {
    await electricVehicleChargingRecordApi.deleteChargingRecord(row.id);
    toast.success("删除成功");
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除失败"));
  }
}

async function handleSubmit() {
  if (!formData.value.chargingDate) {
    toast.warning("请选择日期");
    return;
  }
  if (formData.value.amount === undefined || formData.value.amount < 0) {
    toast.warning("金额不能为负数");
    return;
  }
  if (!formData.value.vehicleId) {
    toast.warning("请选择车辆");
    return;
  }

  submitting.value = true;
  try {
    if (currentEditId.value) {
      await electricVehicleChargingRecordApi.updateChargingRecord(
        currentEditId.value,
        formData.value
      );
      toast.success("更新成功");
    } else {
      await electricVehicleChargingRecordApi.createChargingRecord(
        formData.value
      );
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
      <h1 class="card-title">充电记录</h1>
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
                <th>电量</th>
                <th>车辆</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="row.id">
                <td class="whitespace-nowrap">
                  {{ row.chargingDate ? row.chargingDate.split("T")[0] : "-" }}
                </td>
                <td class="font-semibold text-emerald-700">
                  {{ formatMoney(row.amount) }}
                </td>
                <td>{{ row.energy ? `${row.energy.toFixed(4)} kWh` : "-" }}</td>
                <td>{{ row.vehicle?.name || "-" }}</td>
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
          <label class="label">日期 *</label>
          <input v-model="formData.chargingDate" type="date" class="input" />
        </div>
        <div class="grid grid-cols-2 gap-3">
          <div>
            <label class="label">电量 (kWh)</label>
            <input
              v-model.number="formData.energy"
              type="number"
              step="0.0001"
              min="0"
              placeholder="请输入电量"
              class="input"
            />
          </div>
          <div>
            <label class="label">金额 (元) *</label>
            <input
              v-model.number="formData.amount"
              type="number"
              step="0.01"
              min="0"
              placeholder="请输入金额"
              class="input"
            />
          </div>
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

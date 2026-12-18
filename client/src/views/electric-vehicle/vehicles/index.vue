<script setup lang="ts">
import { ref, reactive, onMounted } from "vue";
import { Plus } from "lucide-vue-next";
import { electricVehicleApi } from "@/api/electric-vehicle";
import type {
  ElectricVehicleDto,
  CreateUpdateElectricVehicleDto,
  ElectricVehicleMileageRecordDto
} from "@/types/api";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";

const loading = ref(false);
const submitting = ref(false);
const dialogVisible = ref(false);
const tableData = ref<ElectricVehicleDto[]>([]);

const pagination = reactive({ pageSize: 10, currentPage: 1, total: 0 });

const formData = ref<CreateUpdateElectricVehicleDto>({
  name: "",
  brand: "",
  model: "",
  licensePlate: "",
  batteryCapacity: undefined,
  totalMileage: 0,
  purchaseDate: null,
  remark: ""
});

const currentEditId = ref<string | null>(null);
const dialogTitle = ref("新增车辆");

// 独立里程弹窗
const mileagePromptVisible = ref(false);
const mileagePromptVehicle = ref<ElectricVehicleDto | null>(null);
const mileagePromptValue = ref(0);
const mileagePromptSaving = ref(false);

// 里程记录弹窗
const mileageDialogVisible = ref(false);
const mileageLoading = ref(false);
const currentMileageVehicle = ref<ElectricVehicleDto | null>(null);
type MileageRecordRow = ElectricVehicleMileageRecordDto & {
  diff: number | null;
};
const mileageRecords = ref<MileageRecordRow[]>([]);

async function loadTableData() {
  loading.value = true;
  try {
    const result = await electricVehicleApi.getVehicles({
      pageIndex: pagination.currentPage,
      pageSize: pagination.pageSize
    });
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载数据失败"));
  } finally {
    loading.value = false;
  }
}

function handleCreate() {
  currentEditId.value = null;
  formData.value = {
    name: "",
    brand: "",
    model: "",
    licensePlate: "",
    batteryCapacity: undefined,
    totalMileage: 0,
    purchaseDate: null,
    remark: ""
  };
  dialogTitle.value = "新增车辆";
  dialogVisible.value = true;
}

function handleEdit(row: ElectricVehicleDto) {
  currentEditId.value = row.id;
  formData.value = {
    name: row.name,
    brand: row.brand || "",
    model: row.model || "",
    licensePlate: row.licensePlate || "",
    batteryCapacity: row.batteryCapacity,
    totalMileage: row.totalMileage,
    purchaseDate: row.purchaseDate ? row.purchaseDate.split("T")[0] : null,
    remark: row.remark || ""
  };
  dialogTitle.value = "编辑车辆";
  dialogVisible.value = true;
}

async function handleDelete(row: ElectricVehicleDto) {
  const ok = await confirmDialog({
    title: "删除确认",
    message: `确定要删除车辆“${row.name}”吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await electricVehicleApi.deleteVehicle(row.id);
    toast.success("删除成功");
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除失败"));
  }
}

function handleUpdateMileage(row: ElectricVehicleDto) {
  mileagePromptVehicle.value = row;
  mileagePromptValue.value = Number(row.totalMileage ?? 0);
  mileagePromptVisible.value = true;
}

async function submitMileageUpdate() {
  if (!mileagePromptVehicle.value) return;
  const val = Number(mileagePromptValue.value);
  if (!Number.isFinite(val) || val < 0) {
    toast.warning("请输入有效的里程数值");
    return;
  }
  mileagePromptSaving.value = true;
  try {
    await electricVehicleApi.updateVehicleMileage(
      mileagePromptVehicle.value.id,
      val
    );
    toast.success("里程已更新");
    mileagePromptVisible.value = false;
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "更新里程失败"));
  } finally {
    mileagePromptSaving.value = false;
  }
}

async function loadMileageRecords(vehicleId: string) {
  mileageLoading.value = true;
  try {
    const records = await electricVehicleApi.getMileageRecords(vehicleId);
    mileageRecords.value = records.map((record, index) => ({
      ...record,
      diff:
        index < records.length - 1
          ? record.mileage - records[index + 1].mileage
          : null
    }));
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载里程记录失败"));
  } finally {
    mileageLoading.value = false;
  }
}

async function handleShowMileageRecords(row: ElectricVehicleDto) {
  currentMileageVehicle.value = row;
  mileageDialogVisible.value = true;
  await loadMileageRecords(row.id);
}

async function handleDeleteMileageRecord(row: MileageRecordRow) {
  const ok = await confirmDialog({
    title: "删除确认",
    message: `确定要删除该条里程记录（${formatRecordTime(row.recordedTime)} / ${row.mileage.toFixed(0)} km）吗？删除后油电对比将不再使用该快照。`,
    danger: true
  });
  if (!ok) return;

  try {
    await electricVehicleApi.deleteMileageRecord(row.id);
    toast.success("删除成功");
    if (currentMileageVehicle.value) {
      await loadMileageRecords(currentMileageVehicle.value.id);
    }
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除里程记录失败"));
  }
}

function formatRecordTime(value: string) {
  const date = new Date(value);
  return Number.isNaN(date.getTime())
    ? value
    : date.toLocaleString("zh-CN", {
        year: "numeric",
        month: "2-digit",
        day: "2-digit",
        hour: "2-digit",
        minute: "2-digit"
      });
}

function formatMileageDate(value: string) {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? value : date.toLocaleDateString("zh-CN");
}

async function handleSubmit() {
  if (!formData.value.name?.trim()) {
    toast.warning("请输入车辆名称");
    return;
  }
  submitting.value = true;
  try {
    if (currentEditId.value) {
      await electricVehicleApi.updateVehicle(
        currentEditId.value,
        formData.value
      );
      toast.success("更新成功");
    } else {
      await electricVehicleApi.createVehicle(formData.value);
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
  loadTableData();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">车辆管理</h1>
      <button type="button" class="btn btn-primary btn-sm" @click="handleCreate">
        <Plus class="h-4 w-4" />
        新增车辆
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
                <th>车辆名称</th>
                <th>品牌</th>
                <th>型号</th>
                <th>车牌号</th>
                <th>电池容量</th>
                <th>总里程</th>
                <th>备注</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="row.id">
                <td class="font-medium text-slate-900">{{ row.name }}</td>
                <td>{{ row.brand || "-" }}</td>
                <td>{{ row.model || "-" }}</td>
                <td>{{ row.licensePlate || "-" }}</td>
                <td>
                  {{ row.batteryCapacity ? `${row.batteryCapacity} kWh` : "-" }}
                </td>
                <td>
                  <div>{{ row.totalMileage.toFixed(0) }} km</div>
                  <div
                    v-if="row.mileageLastUpdatedTime"
                    class="text-xs text-slate-400"
                  >
                    更新于 {{ formatMileageDate(row.mileageLastUpdatedTime) }}
                  </div>
                </td>
                <td class="max-w-xs truncate">{{ row.remark || "-" }}</td>
                <td class="whitespace-nowrap text-right">
                  <button
                    type="button"
                    class="btn-link"
                    @click="handleUpdateMileage(row)"
                  >
                    里程
                  </button>
                  <button
                    type="button"
                    class="btn-link ml-1.5"
                    @click="handleShowMileageRecords(row)"
                  >
                    记录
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
          <label class="label">车辆名称 *</label>
          <input
            v-model="formData.name"
            type="text"
            placeholder="请输入车辆名称"
            class="input"
          />
        </div>
        <div class="grid grid-cols-2 gap-3">
          <div>
            <label class="label">品牌</label>
            <input
              v-model="formData.brand"
              type="text"
              placeholder="请输入品牌"
              class="input"
            />
          </div>
          <div>
            <label class="label">型号</label>
            <input
              v-model="formData.model"
              type="text"
              placeholder="请输入型号"
              class="input"
            />
          </div>
        </div>
        <div>
          <label class="label">车牌号</label>
          <input
            v-model="formData.licensePlate"
            type="text"
            placeholder="请输入车牌号"
            class="input"
          />
        </div>
        <div class="grid grid-cols-2 gap-3">
          <div>
            <label class="label">电池容量 (kWh)</label>
            <input
              v-model.number="formData.batteryCapacity"
              type="number"
              step="0.1"
              min="0"
              class="input"
            />
          </div>
          <div>
            <label class="label">总里程 (km)</label>
            <input
              v-model.number="formData.totalMileage"
              type="number"
              step="1"
              min="0"
              class="input"
            />
          </div>
        </div>
        <div>
          <label class="label">购买日期</label>
          <input v-model="formData.purchaseDate" type="date" class="input" />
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

    <AppModal
      v-model="mileagePromptVisible"
      :title="`更新里程 - ${mileagePromptVehicle?.name ?? ''}`"
      width="sm"
    >
      <div>
        <label class="label">当前总里程 (km)</label>
        <input
          v-model.number="mileagePromptValue"
          type="number"
          step="1"
          min="0"
          class="input"
          @keyup.enter="submitMileageUpdate"
        />
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="mileagePromptVisible = false"
        >
          取消
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="mileagePromptSaving"
          @click="submitMileageUpdate"
        >
          确定
        </button>
      </template>
    </AppModal>

    <AppModal
      v-model="mileageDialogVisible"
      :title="`里程记录 - ${currentMileageVehicle?.name ?? ''}`"
      width="lg"
    >
      <AppLoading v-if="mileageLoading" />
      <AppEmpty v-else-if="mileageRecords.length === 0" />
      <div v-else class="table-wrap">
        <table class="data-table">
          <thead>
            <tr>
              <th>记录时间</th>
              <th>里程 (km)</th>
              <th>较上次</th>
              <th>备注</th>
              <th class="text-right">操作</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="row in mileageRecords" :key="row.id">
              <td class="whitespace-nowrap">
                {{ formatRecordTime(row.recordedTime) }}
              </td>
              <td>{{ row.mileage.toFixed(0) }}</td>
              <td>
                <span
                  v-if="row.diff !== null"
                  :class="row.diff >= 0 ? 'text-emerald-600' : 'text-rose-600'"
                >
                  {{ `${row.diff >= 0 ? "+" : ""}${row.diff.toFixed(0)} km` }}
                </span>
                <span v-else>-</span>
              </td>
              <td>{{ row.remark || "-" }}</td>
              <td class="text-right">
                <button
                  type="button"
                  class="btn-link-danger"
                  @click="handleDeleteMileageRecord(row)"
                >
                  删除
                </button>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </AppModal>
  </div>
</template>

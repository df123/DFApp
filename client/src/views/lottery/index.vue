<script setup lang="ts">
import { ref, reactive, onMounted, computed, nextTick, watch } from "vue";
import { lotteryApi } from "@/api/lottery";
import CompoundLotteryInput from "./components/CompoundLotteryInput.vue";
import type { PagedRequestDto, PagedResultDto } from "@/types/api";
import type {
  LotteryGroupDto,
  CreateUpdateLotteryDto,
  ConstsDto
} from "@/types/business";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";
import { formatDateTime } from "@/utils/format";

const formLotteryTypeValue = ref("kl8");
const formLotteryTypeItems = ref<{ value: string; label: string }[]>([]);

const loading = ref(false);
const tableData = ref<LotteryGroupDto[]>([]);
const totalCount = ref(0);
const currentPage = ref(1);
const pageSize = ref(10);
const sortField = ref("indexNo");
const sortOrder = ref("desc");
const compoundInputRef = ref<InstanceType<typeof CompoundLotteryInput>>();

const singleDialogVisible = ref(false);
const compoundDialogVisible = ref(false);
const formDialogVisible = ref(false);
const formLoading = ref(false);
const formDialogTitle = ref("");
const isEditMode = ref(false);
const currentEditId = ref<number | null>(null);

const formData = reactive({
  indexNo: "",
  reds: "",
  blues: "",
  numbers: ""
});

const numberInputValue = computed({
  get: () =>
    formLotteryTypeValue.value === "ssq" ? formData.numbers : formData.reds,
  set: value => {
    if (formLotteryTypeValue.value === "ssq") {
      formData.numbers = value;
    } else {
      formData.reds = value;
    }
  }
});

const numberInputPlaceholder = computed(() =>
  formLotteryTypeValue.value === "ssq"
    ? "红球+蓝球 (例如: 01 02 03 04 05 06+07 或每行一组)"
    : "红球号码，多个号码用空格或逗号分隔，每行一组"
);

async function fetchTableData() {
  loading.value = true;
  try {
    const params: PagedRequestDto = {
      pageIndex: currentPage.value,
      pageSize: pageSize.value,
      sorting: `${sortField.value} ${sortOrder.value}`
    };
    const result: PagedResultDto<LotteryGroupDto> =
      await lotteryApi.getLotteryGroups(params);
    tableData.value = result.items || [];
    totalCount.value = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取数据失败"));
  } finally {
    loading.value = false;
  }
}

function toggleSort(field: string) {
  if (sortField.value === field) {
    sortOrder.value = sortOrder.value === "asc" ? "desc" : "asc";
  } else {
    sortField.value = field;
    sortOrder.value = "desc";
  }
  fetchTableData();
}

async function loadLatestIndexNo() {
  if (!formLotteryTypeValue.value) return;
  try {
    const lotteryType = formLotteryTypeItems.value.find(
      item => item.value === formLotteryTypeValue.value
    );
    if (lotteryType) {
      const latestIndexNo = await lotteryApi.getLatestIndexNoByType(
        lotteryType.label
      );
      if (latestIndexNo > 0) {
        formData.indexNo = String(latestIndexNo);
      }
    }
  } catch {
    // 静默失败
  }
}

function resetForm() {
  formData.indexNo = "";
  formData.reds = "";
  formData.blues = "";
  formData.numbers = "";
  formLotteryTypeValue.value = "kl8";
  currentEditId.value = null;
}

async function handleSingleBet() {
  resetForm();
  isEditMode.value = false;
  singleDialogVisible.value = true;
  await nextTick();
  loadLatestIndexNo();
}

function handleCompoundBet() {
  compoundDialogVisible.value = true;
  nextTick(() => {
    compoundInputRef.value?.resetForm();
  });
}

function handleEdit(row: LotteryGroupDto) {
  resetForm();
  isEditMode.value = true;
  formDialogTitle.value = "编辑彩票记录";
  currentEditId.value = row.id ?? null;
  formData.indexNo = String(row.indexNo || "");
  const typeMatch = formLotteryTypeItems.value.find(
    item => item.label === row.lotteryType || item.value === row.lotteryType
  );
  if (typeMatch) {
    formLotteryTypeValue.value = typeMatch.value;
  }
  if (formLotteryTypeValue.value === "ssq") {
    formData.numbers = row.blueNumber
      ? `${row.redNumbers || ""}+${row.blueNumber}`
      : row.redNumbers || "";
  } else {
    formData.reds = row.redNumbers || "";
  }
  formDialogVisible.value = true;
}

async function handleDelete(indexNo: number, groupId: number) {
  const ok = await confirmDialog({
    title: "确认删除",
    message: "确定要删除整组记录吗？此操作不可恢复。",
    confirmText: "确认删除组",
    danger: true
  });
  if (!ok) return;

  try {
    await lotteryApi.deleteLotteryGroupByIndexNoAndGroupId(indexNo, groupId);
    toast.success("删除成功");
    fetchTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除失败"));
  }
}

async function handleFormSubmit() {
  const lotteryType = formLotteryTypeItems.value.find(
    item => item.value === formLotteryTypeValue.value
  );
  if (!lotteryType) {
    toast.error("未找到对应的彩票类型");
    return;
  }

  const createDtos: CreateUpdateLotteryDto[] = [];
  if (formLotteryTypeValue.value === "ssq") {
    if (!formData.indexNo.trim() || !formData.numbers.trim()) {
      toast.warning("请输入期号和号码");
      return;
    }
    const numberGroups = formData.numbers
      .split(/\n+/)
      .filter(group => group.trim() !== "");
    numberGroups.forEach((group, groupIndex) => {
      if (group.includes("+")) {
        const parts = group.split("+");
        if (parts.length >= 2) {
          parts[0]
            .trim()
            .split(/[\s,]+/)
            .filter(Boolean)
            .forEach(element => {
              createDtos.push({
                indexNo: Number.parseInt(formData.indexNo, 10),
                number: element,
                colorType: "0",
                lotteryType: lotteryType.label,
                groupId: groupIndex + 1
              });
            });
          parts[1]
            .trim()
            .split(/[\s,]+/)
            .filter(Boolean)
            .forEach(element => {
              createDtos.push({
                indexNo: Number.parseInt(formData.indexNo, 10),
                number: element,
                colorType: "1",
                lotteryType: lotteryType.label,
                groupId: groupIndex + 1
              });
            });
        }
      } else {
        const numbers = group.split(/[\s,]+/).filter(Boolean);
        if (numbers.length > 0) {
          for (let i = 0; i < numbers.length - 1; i++) {
            createDtos.push({
              indexNo: Number.parseInt(formData.indexNo, 10),
              number: numbers[i],
              colorType: "0",
              lotteryType: lotteryType.label,
              groupId: groupIndex + 1
            });
          }
          createDtos.push({
            indexNo: Number.parseInt(formData.indexNo, 10),
            number: numbers[numbers.length - 1],
            colorType: "1",
            lotteryType: lotteryType.label,
            groupId: groupIndex + 1
          });
        }
      }
    });
  } else {
    if (!formData.indexNo.trim() || !formData.reds.trim()) {
      toast.warning("请输入期号和号码");
      return;
    }
    const redGroups = formData.reds
      .split(/\n+/)
      .filter(group => group.trim() !== "");
    redGroups.forEach((group, groupIndex) => {
      group
        .split(/[\s,]+/)
        .filter(Boolean)
        .forEach(element => {
          createDtos.push({
            indexNo: Number.parseInt(formData.indexNo, 10),
            number: element,
            colorType: "0",
            lotteryType: lotteryType.label,
            groupId: groupIndex + 1
          });
        });
    });
  }

  formLoading.value = true;
  try {
    for (const dto of createDtos) {
      await lotteryApi.createLottery(dto);
    }
    toast.success(isEditMode.value ? "更新成功" : "创建成功");
    singleDialogVisible.value = false;
    formDialogVisible.value = false;
    fetchTableData();
  } catch (error) {
    toast.error(
      extractErrorMessage(error, isEditMode.value ? "更新失败" : "创建失败")
    );
  } finally {
    formLoading.value = false;
  }
}

function handleCompoundCreated(result: any) {
  const totalCombinations =
    result?.TotalCombinations || result?.totalCombinations || 0;
  toast.success(`复式投注创建成功，共 ${totalCombinations} 种组合`);
  compoundDialogVisible.value = false;
  fetchTableData();
}

watch(formLotteryTypeValue, () => {
  if (singleDialogVisible.value || formDialogVisible.value) {
    loadLatestIndexNo();
  }
});

onMounted(async () => {
  try {
    const consts: ConstsDto[] = await lotteryApi.getLotteryConsts();
    if (Array.isArray(consts) && consts.length > 0) {
      formLotteryTypeItems.value = consts.map(item => ({
        value: item.lotteryTypeEng,
        label: item.lotteryType
      }));
    } else {
      formLotteryTypeItems.value = [
        { value: "ssq", label: "双色球" },
        { value: "kl8", label: "快乐8" }
      ];
    }
  } catch {
    formLotteryTypeItems.value = [
      { value: "ssq", label: "双色球" },
      { value: "kl8", label: "快乐8" }
    ];
  }
  fetchTableData();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">彩票购买</h1>
      <div class="flex gap-2">
        <button
          type="button"
          class="btn btn-primary btn-sm"
          @click="handleSingleBet"
        >
          单式投注
        </button>
        <button
          type="button"
          class="btn btn-secondary btn-sm"
          @click="handleCompoundBet"
        >
          复式投注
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
                <th class="cursor-pointer" @click="toggleSort('indexNo')">
                  期号 {{ sortField === "indexNo" ? (sortOrder === "asc" ? "↑" : "↓") : "" }}
                </th>
                <th class="cursor-pointer" @click="toggleSort('lotteryType')">
                  彩票类型 {{ sortField === "lotteryType" ? (sortOrder === "asc" ? "↑" : "↓") : "" }}
                </th>
                <th>红球号码</th>
                <th>蓝球号码</th>
                <th class="cursor-pointer" @click="toggleSort('groupId')">
                  组号 {{ sortField === "groupId" ? (sortOrder === "asc" ? "↑" : "↓") : "" }}
                </th>
                <th class="cursor-pointer" @click="toggleSort('creationTime')">
                  创建时间 {{ sortField === "creationTime" ? (sortOrder === "asc" ? "↑" : "↓") : "" }}
                </th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="`${row.indexNo}-${row.groupId}-${row.id}`">
                <td class="font-medium">{{ row.indexNo }}</td>
                <td>{{ row.lotteryType }}</td>
                <td class="font-semibold text-rose-600">{{ row.redNumbers }}</td>
                <td class="font-semibold text-sky-600">{{ row.blueNumber || "-" }}</td>
                <td>{{ row.groupId }}</td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime((row as any).creationTime) }}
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
                    class="btn-link-danger ml-2"
                    @click="handleDelete(row.indexNo, row.groupId)"
                  >
                    删除组
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>

        <AppPagination
          v-model:page="currentPage"
          v-model:page-size="pageSize"
          :total="totalCount"
          @change="fetchTableData"
        />
      </template>
    </div>

    <AppModal v-model="singleDialogVisible" title="单式投注">
      <div class="space-y-4">
        <div>
          <label class="label">彩票类型</label>
          <select v-model="formLotteryTypeValue" class="select">
            <option
              v-for="item in formLotteryTypeItems"
              :key="item.value"
              :value="item.value"
            >
              {{ item.label }}
            </option>
          </select>
        </div>
        <div>
          <label class="label">期号</label>
          <input
            v-model="formData.indexNo"
            type="text"
            placeholder="请输入期号"
            class="input"
          />
        </div>
        <div>
          <label class="label">号码</label>
          <textarea
            v-model="numberInputValue"
            rows="5"
            :placeholder="numberInputPlaceholder"
            class="textarea"
          />
        </div>
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="singleDialogVisible = false"
        >
          取消
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="formLoading"
          @click="handleFormSubmit"
        >
          确认
        </button>
      </template>
    </AppModal>

    <AppModal v-model="compoundDialogVisible" title="复式投注" width="lg">
      <CompoundLotteryInput
        ref="compoundInputRef"
        @created="handleCompoundCreated"
      />
    </AppModal>

    <AppModal v-model="formDialogVisible" :title="formDialogTitle">
      <div class="space-y-4">
        <div>
          <label class="label">彩票类型</label>
          <select v-model="formLotteryTypeValue" class="select">
            <option
              v-for="item in formLotteryTypeItems"
              :key="item.value"
              :value="item.value"
            >
              {{ item.label }}
            </option>
          </select>
        </div>
        <div>
          <label class="label">期号</label>
          <input
            v-model="formData.indexNo"
            type="text"
            placeholder="请输入期号"
            class="input"
          />
        </div>
        <div>
          <label class="label">号码</label>
          <textarea
            v-model="numberInputValue"
            rows="5"
            :placeholder="numberInputPlaceholder"
            class="textarea"
          />
        </div>
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="formDialogVisible = false"
        >
          取消
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="formLoading"
          @click="handleFormSubmit"
        >
          确认
        </button>
      </template>
    </AppModal>
  </div>
</template>

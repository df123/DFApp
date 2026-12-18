<script setup lang="ts">
import { ref, reactive, onMounted, nextTick, watch, onUnmounted } from "vue";
import { Trash2, Plus, TrendingUp } from "lucide-vue-next";
import Chart from "chart.js/auto";
import { lotteryKL8SimulationApi } from "@/api/lottery";
import type {
  LotterySimulationDto,
  GenerateRandomNumbersDto,
  DeleteByTermNumberDto,
  StatisticsDto,
  PagedRequestDto
} from "@/types/business";
import { LotteryKL8PlayType } from "@/types/business";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";

const loading = ref(false);
const tableData = ref<LotterySimulationDto[]>([]);
const pagination = reactive({ currentPage: 1, pageSize: 10, total: 0 });
const sortField = ref("");
const sortOrder = ref("");

const generateModalVisible = ref(false);
const generateLoading = ref(false);
const generateForm = reactive<GenerateRandomNumbersDto>({
  count: 200,
  gameType: 1,
  termNumber: 0
});

const deleteModalVisible = ref(false);
const deleteLoading = ref(false);
const deleteForm = reactive<DeleteByTermNumberDto>({ termNumber: 0 });

const statisticsModalVisible = ref(false);
const statisticsLoading = ref(false);
const statisticsData = ref<StatisticsDto>({
  terms: [],
  purchaseAmounts: [],
  winningAmounts: []
});
const statisticsChart = ref<HTMLCanvasElement | null>(null);
let chartInstance: Chart | null = null;

const playTypeNames: Record<LotteryKL8PlayType, string> = {
  [LotteryKL8PlayType.Select1]: "选一",
  [LotteryKL8PlayType.Select2]: "选二",
  [LotteryKL8PlayType.Select3]: "选三",
  [LotteryKL8PlayType.Select4]: "选四",
  [LotteryKL8PlayType.Select5]: "选五",
  [LotteryKL8PlayType.Select6]: "选六",
  [LotteryKL8PlayType.Select7]: "选七",
  [LotteryKL8PlayType.Select8]: "选八",
  [LotteryKL8PlayType.Select9]: "选九",
  [LotteryKL8PlayType.Select10]: "选十"
};

function getNumberBadgeVariant(num: string) {
  const n = Number.parseInt(num, 10);
  if (n >= 1 && n <= 20) return "danger" as const;
  if (n >= 21 && n <= 40) return "info" as const;
  if (n >= 41 && n <= 60) return "success" as const;
  if (n >= 61 && n <= 80) return "warning" as const;
  return "neutral" as const;
}

async function loadData() {
  loading.value = true;
  try {
    const params: PagedRequestDto = {
      pageIndex: pagination.currentPage,
      pageSize: pagination.pageSize,
      sorting: sortField.value ? `${sortField.value} ${sortOrder.value}` : ""
    };
    const result = await lotteryKL8SimulationApi.getKL8Simulations(params);
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载数据失败"));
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
  loadData();
}

function handleGenerateRandomNumbers() {
  generateForm.count = 200;
  generateForm.gameType = 1;
  generateForm.termNumber = 0;
  generateModalVisible.value = true;
}

async function handleGenerateSubmit() {
  if (!generateForm.count || generateForm.count < 1 || generateForm.count > 1000) {
    toast.warning("生成组数必须在 1-1000 之间");
    return;
  }
  if (!generateForm.termNumber || generateForm.termNumber < 2023001) {
    toast.warning("请输入正确的期号（如 2023001）");
    return;
  }
  generateLoading.value = true;
  try {
    await lotteryKL8SimulationApi.generateKL8Simulation(generateForm);
    toast.success("生成成功");
    generateModalVisible.value = false;
    loadData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "生成失败"));
  } finally {
    generateLoading.value = false;
  }
}

function handleDeleteByTermNumber() {
  deleteForm.termNumber = 0;
  deleteModalVisible.value = true;
}

async function handleDeleteSubmit() {
  if (!deleteForm.termNumber || deleteForm.termNumber < 2023001) {
    toast.warning("请输入正确的期号");
    return;
  }
  const ok = await confirmDialog({
    title: "确认删除",
    message: `确定要删除期号为 ${deleteForm.termNumber} 的数据吗？`,
    danger: true
  });
  if (!ok) return;

  deleteLoading.value = true;
  try {
    await lotteryKL8SimulationApi.deleteKL8ByTermNumber(deleteForm);
    toast.success("删除成功");
    deleteModalVisible.value = false;
    loadData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除失败"));
  } finally {
    deleteLoading.value = false;
  }
}

function initChart() {
  if (
    !statisticsChart.value ||
    !statisticsData.value.terms ||
    statisticsData.value.terms.length === 0
  ) {
    return;
  }
  if (chartInstance) {
    chartInstance.destroy();
    chartInstance = null;
  }

  const datasets: any[] = [];
  const palette = [
    ["rgba(255, 99, 132, 0.5)", "rgb(255, 99, 132)"],
    ["rgba(54, 162, 235, 0.5)", "rgb(54, 162, 235)"],
    ["rgba(255, 206, 86, 0.5)", "rgb(255, 206, 86)"],
    ["rgba(75, 192, 192, 0.5)", "rgb(75, 192, 192)"],
    ["rgba(153, 102, 255, 0.5)", "rgb(153, 102, 255)"],
    ["rgba(255, 159, 64, 0.5)", "rgb(255, 159, 64)"],
    ["rgba(199, 199, 199, 0.5)", "rgb(199, 199, 199)"],
    ["rgba(83, 102, 255, 0.5)", "rgb(83, 102, 255)"],
    ["rgba(255, 99, 255, 0.5)", "rgb(255, 99, 255)"],
    ["rgba(159, 255, 64, 0.5)", "rgb(159, 255, 64)"]
  ];

  if (
    statisticsData.value.purchaseAmountsByType &&
    statisticsData.value.winningAmountsByType
  ) {
    const pByType = statisticsData.value.purchaseAmountsByType as Record<
      string,
      number[]
    >;
    const wByType = statisticsData.value.winningAmountsByType as Record<
      string,
      number[]
    >;
    Object.keys(pByType).forEach((type, index) => {
      const playTypeNumber = Number.parseInt(type, 10) as LotteryKL8PlayType;
      const playTypeName = playTypeNames[playTypeNumber] || `玩法${type}`;
      const c1 = palette[index % palette.length];
      const c2 = palette[(index + 1) % palette.length];
      if (pByType[type] && wByType[type]) {
        datasets.push({
          label: `购买金额-${playTypeName}`,
          data: pByType[type],
          backgroundColor: c1[0],
          borderColor: c1[1],
          borderWidth: 1
        });
        datasets.push({
          label: `中奖金额-${playTypeName}`,
          data: wByType[type],
          backgroundColor: c2[0],
          borderColor: c2[1],
          borderWidth: 1
        });
      }
    });
  } else {
    datasets.push(
      {
        label: "购买金额",
        data: statisticsData.value.purchaseAmounts,
        backgroundColor: "rgba(75, 192, 192, 0.5)",
        borderColor: "rgb(75, 192, 192)",
        borderWidth: 1
      },
      {
        label: "中奖金额",
        data: statisticsData.value.winningAmounts,
        backgroundColor: "rgba(255, 99, 132, 0.5)",
        borderColor: "rgb(255, 99, 132)",
        borderWidth: 1
      }
    );
  }

  chartInstance = new Chart(statisticsChart.value, {
    type: "bar",
    data: {
      labels: statisticsData.value.terms.map(t => `${t}`),
      datasets
    },
    options: {
      responsive: true,
      maintainAspectRatio: false,
      plugins: {
        title: { display: true, text: "快乐8统计分析" },
        legend: { position: "top" }
      },
      scales: {
        y: { beginAtZero: true, title: { display: true, text: "金额" } },
        x: { title: { display: true, text: "期号" } }
      }
    }
  });
}

async function loadStatisticsData() {
  statisticsLoading.value = true;
  try {
    statisticsData.value = await lotteryKL8SimulationApi.getKL8Statistics();
    await nextTick();
    initChart();
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载统计数据失败"));
  } finally {
    statisticsLoading.value = false;
  }
}

watch(statisticsModalVisible, async val => {
  if (val) {
    await nextTick();
    await loadStatisticsData();
  }
});

onMounted(() => {
  loadData();
});

onUnmounted(() => {
  chartInstance?.destroy();
  chartInstance = null;
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">快乐8模拟</h1>
      <div class="flex flex-wrap gap-2">
        <button
          type="button"
          class="btn btn-danger btn-sm"
          @click="handleDeleteByTermNumber"
        >
          <Trash2 class="h-3.5 w-3.5" />
          按期号删除
        </button>
        <button
          type="button"
          class="btn btn-secondary btn-sm"
          @click="statisticsModalVisible = true"
        >
          <TrendingUp class="h-3.5 w-3.5" />
          统计分析
        </button>
        <button
          type="button"
          class="btn btn-primary btn-sm"
          @click="handleGenerateRandomNumbers"
        >
          <Plus class="h-3.5 w-3.5" />
          生成随机号码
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
                <th class="cursor-pointer" @click="toggleSort('termNumber')">
                  期号
                </th>
                <th>号码</th>
                <th>游戏类型</th>
                <th class="cursor-pointer" @click="toggleSort('groupId')">
                  组号
                </th>
              </tr>
            </thead>
            <tbody>
              <tr
                v-for="(row, idx) in tableData"
                :key="`${row.termNumber}-${row.groupId}-${idx}`"
              >
                <td class="font-medium">{{ row.termNumber }}</td>
                <td>
                  <div class="flex flex-wrap gap-1">
                    <AppBadge
                      v-for="(num, i) in (row.redNumbers || '').split(',')"
                      :key="i"
                      :variant="getNumberBadgeVariant(num)"
                    >
                      {{ num }}
                    </AppBadge>
                  </div>
                </td>
                <td>{{ row.gameType === 0 ? "双色球" : "快乐8" }}</td>
                <td>{{ row.groupId }}</td>
              </tr>
            </tbody>
          </table>
        </div>

        <AppPagination
          v-model:page="pagination.currentPage"
          v-model:page-size="pagination.pageSize"
          :total="pagination.total"
          @change="loadData"
        />
      </template>
    </div>

    <AppModal v-model="generateModalVisible" title="生成随机号码" width="sm">
      <div class="space-y-4">
        <div>
          <label class="label">生成组数 (1-1000)</label>
          <input
            v-model.number="generateForm.count"
            type="number"
            min="1"
            max="1000"
            class="input"
          />
        </div>
        <div>
          <label class="label">游戏类型</label>
          <select v-model.number="generateForm.gameType" class="select">
            <option :value="0">双色球</option>
            <option :value="1">快乐8</option>
          </select>
        </div>
        <div>
          <label class="label">期号（如 2023001）</label>
          <input
            v-model.number="generateForm.termNumber"
            type="number"
            placeholder="请输入期号，格式：2023001"
            class="input"
          />
        </div>
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="generateModalVisible = false"
        >
          取消
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="generateLoading"
          @click="handleGenerateSubmit"
        >
          确定
        </button>
      </template>
    </AppModal>

    <AppModal v-model="deleteModalVisible" title="按期号删除" width="sm">
      <div>
        <label class="label">期号</label>
        <input
          v-model.number="deleteForm.termNumber"
          type="number"
          placeholder="请输入要删除的期号"
          class="input"
        />
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="deleteModalVisible = false"
        >
          取消
        </button>
        <button
          type="button"
          class="btn btn-danger"
          :disabled="deleteLoading"
          @click="handleDeleteSubmit"
        >
          删除
        </button>
      </template>
    </AppModal>

    <AppModal v-model="statisticsModalVisible" title="统计分析" width="xl">
      <AppLoading v-if="statisticsLoading" />
      <AppEmpty
        v-else-if="!statisticsData.terms || statisticsData.terms.length === 0"
        text="暂无统计数据"
      />
      <div v-else class="relative h-80 w-full sm:h-96">
        <canvas ref="statisticsChart" />
      </div>
    </AppModal>
  </div>
</template>

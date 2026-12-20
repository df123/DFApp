<script setup lang="ts">
import { onMounted, onUnmounted, ref } from "vue";
import { Chart } from "chart.js/auto";
import { ArrowUp, ArrowDown } from "lucide-vue-next";
import { useBookkeepingExpenditureApi } from "@/api/bookkeeping";
import type { ChartJSDto } from "@/types/api";
import { toast, extractErrorMessage } from "@/utils/toast";

const bookkeepingExpenditureApi = useBookkeepingExpenditureApi();

function formatDateInput(date: Date): string {
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, "0");
  const day = String(date.getDate()).padStart(2, "0");
  return `${year}-${month}-${day}`;
}

const now = new Date();
const startDate = ref(
  formatDateInput(new Date(now.getFullYear(), now.getMonth(), 1))
);
const endDate = ref(
  formatDateInput(new Date(now.getFullYear(), now.getMonth() + 1, 0))
);

const isBelongToSelf = ref("null");
const compareTypeValue = ref(0);
const chartTypeItemValue = ref("bar");
const numberTypeValue = ref("0");

const compareTypeItem = [
  { label: "禁用", value: 0 },
  { label: "天", value: 1 },
  { label: "月", value: 2 },
  { label: "年", value: 3 }
];

const canvasRef = ref<HTMLCanvasElement | null>(null);
let chartInstance: Chart | null = null;

const sumText = ref(0);
const thanText = ref("");
const differenceText = ref("");

function updateCompareText() {
  const found = compareTypeItem.find(x => x.value === compareTypeValue.value);
  if (compareTypeValue.value === 3) {
    thanText.value = `对比去${found?.label || ""}`;
  } else if (compareTypeValue.value === 1) {
    thanText.value = `对比昨${found?.label || ""}`;
  } else if (compareTypeValue.value === 2) {
    thanText.value = `对比上${found?.label || ""}`;
  } else {
    thanText.value = "";
  }
}

async function runChartDraw() {
  if (!startDate.value || !endDate.value) return;
  const isBelongToSelfParam =
    isBelongToSelf.value === "null" ? null : isBelongToSelf.value === "true";

  try {
    const dto: ChartJSDto = await bookkeepingExpenditureApi.getChartData({
      start: startDate.value,
      end: endDate.value,
      compareType: compareTypeValue.value,
      numberType: numberTypeValue.value,
      isBelongToSelf: isBelongToSelfParam
    });

    if (chartInstance) {
      chartInstance.destroy();
      chartInstance = null;
    }

    if (canvasRef.value) {
      chartInstance = new Chart(canvasRef.value, {
        type: chartTypeItemValue.value as any,
        data: dto,
        options: {
          responsive: true,
          maintainAspectRatio: false
        }
      });
    }

    sumText.value = Number(dto.total || 0);
    updateCompareText();
    differenceText.value = String(dto.differenceTotal ?? "");
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取图表数据失败"));
  }
}

onMounted(() => {
  runChartDraw();
});

onUnmounted(() => {
  if (chartInstance) {
    chartInstance.destroy();
    chartInstance = null;
  }
});
</script>

<template>
  <div class="space-y-4">
    <div class="card">
      <div class="card-header">
        <h1 class="card-title">支出分析</h1>
      </div>

      <div class="card-body space-y-5">
        <div
          class="grid grid-cols-2 gap-2.5 sm:grid-cols-3 lg:grid-cols-6"
        >
          <div>
            <label class="label">归属</label>
            <select
              v-model="isBelongToSelf"
              class="select"
              @change="runChartDraw"
            >
              <option value="true">自用</option>
              <option value="false">非自用</option>
              <option value="null">全部</option>
            </select>
          </div>

          <div>
            <label class="label">对比模式</label>
            <select
              v-model.number="compareTypeValue"
              class="select"
              @change="runChartDraw"
            >
              <option
                v-for="item in compareTypeItem"
                :key="item.value"
                :value="item.value"
              >
                {{ item.label }}
              </option>
            </select>
          </div>

          <div>
            <label class="label">图类型</label>
            <select
              v-model="chartTypeItemValue"
              class="select"
              @change="runChartDraw"
            >
              <option value="bar">柱状图</option>
              <option value="pie">饼状图</option>
            </select>
          </div>

          <div>
            <label class="label">数字模式</label>
            <select
              v-model="numberTypeValue"
              class="select"
              @change="runChartDraw"
            >
              <option value="0">数值</option>
              <option value="1">百分数</option>
            </select>
          </div>

          <div>
            <label class="label">开始日期</label>
            <input
              v-model="startDate"
              type="date"
              class="input"
              @change="runChartDraw"
            />
          </div>

          <div>
            <label class="label">结束日期</label>
            <input
              v-model="endDate"
              type="date"
              class="input"
              @change="runChartDraw"
            />
          </div>
        </div>

        <div class="relative h-80 min-h-[360px] w-full sm:h-[50vh] lg:h-[calc(100vh-25rem)]">
          <canvas ref="canvasRef" />
        </div>

        <div
          class="flex flex-wrap items-center justify-between gap-4 rounded-xl bg-slate-50 p-4 ring-1 ring-slate-200/70"
        >
          <div>
            <div class="text-xs text-slate-500">合计</div>
            <div class="mt-0.5 text-2xl font-bold text-slate-900">
              {{ sumText }}
            </div>
          </div>
          <div v-if="thanText" class="flex items-center gap-1.5 text-sm">
            <span class="text-slate-500">{{ thanText }}</span>
            <span
              v-if="parseFloat(differenceText) > 0"
              class="inline-flex items-center font-semibold text-emerald-600"
            >
              {{ differenceText }}
              <ArrowUp class="ml-0.5 h-4 w-4" />
            </span>
            <span
              v-else-if="parseFloat(differenceText) < 0"
              class="inline-flex items-center font-semibold text-rose-600"
            >
              {{ differenceText }}
              <ArrowDown class="ml-0.5 h-4 w-4" />
            </span>
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

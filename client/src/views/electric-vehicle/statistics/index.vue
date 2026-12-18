<script setup lang="ts">
import { ref, onMounted, onUnmounted, nextTick } from "vue";
import Chart from "chart.js/auto";
import { electricVehicleCostApi } from "@/api/electric-vehicle";
import type { OilCostComparisonDto } from "@/types/api";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";

const data = ref<OilCostComparisonDto | null>(null);
const loading = ref(false);
const timeRange = ref("all");
const customStart = ref("");
const customEnd = ref("");

const comparisonCanvas = ref<HTMLCanvasElement | null>(null);
const breakdownCanvas = ref<HTMLCanvasElement | null>(null);
const fuelComparisonCanvas = ref<HTMLCanvasElement | null>(null);

let comparisonChart: Chart | null = null;
let breakdownChart: Chart | null = null;
let fuelComparisonChart: Chart | null = null;

const rangeOptions = [
  { label: "全部时间", value: "all" },
  { label: "最近30天", value: "30" },
  { label: "最近90天", value: "90" },
  { label: "最近一年", value: "365" },
  { label: "自定义", value: "custom" }
];

function getDateRange() {
  const now = new Date();
  let startDate: Date;

  if (timeRange.value === "all") {
    startDate = new Date("2000-01-01");
  } else if (timeRange.value === "30") {
    startDate = new Date(now);
    startDate.setDate(now.getDate() - 30);
  } else if (timeRange.value === "90") {
    startDate = new Date(now);
    startDate.setDate(now.getDate() - 90);
  } else if (timeRange.value === "365") {
    startDate = new Date(now);
    startDate.setDate(now.getDate() - 365);
  } else if (timeRange.value === "custom" && customStart.value && customEnd.value) {
    return {
      startDate: customStart.value,
      endDate: customEnd.value
    };
  } else {
    startDate = new Date(now);
    startDate.setDate(now.getDate() - 30);
  }

  return {
    startDate: startDate.toISOString().split("T")[0],
    endDate: now.toISOString().split("T")[0]
  };
}

function destroyCharts() {
  comparisonChart?.destroy();
  comparisonChart = null;
  breakdownChart?.destroy();
  breakdownChart = null;
  fuelComparisonChart?.destroy();
  fuelComparisonChart = null;
}

function renderCharts() {
  if (!data.value) return;
  destroyCharts();

  const evTotal = Number(data.value.electricVehicleTotalCost || 0);
  const oilTotal = Number(data.value.oilVehicleTotalCost || 0);
  const evPerKm = Number((data.value.electricVehicleCostPerKm || 0).toFixed(2));
  const oilPerKm = Number((data.value.oilVehicleCostPerKm || 0).toFixed(2));

  if (comparisonCanvas.value) {
    comparisonChart = new Chart(comparisonCanvas.value, {
      type: "bar",
      data: {
        labels: ["总成本", "每公里成本"],
        datasets: [
          {
            label: "电车总成本",
            data: [evTotal, null],
            backgroundColor: "rgba(16, 185, 129, 0.75)",
            yAxisID: "y"
          },
          {
            label: "油车总成本",
            data: [oilTotal, null],
            backgroundColor: "rgba(244, 63, 94, 0.75)",
            yAxisID: "y"
          },
          {
            label: "电车每公里成本",
            data: [null, evPerKm],
            backgroundColor: "rgba(52, 211, 153, 0.85)",
            yAxisID: "y1"
          },
          {
            label: "油车每公里成本",
            data: [null, oilPerKm],
            backgroundColor: "rgba(251, 113, 133, 0.85)",
            yAxisID: "y1"
          }
        ]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        scales: {
          y: {
            type: "linear",
            position: "left",
            beginAtZero: true,
            title: { display: true, text: "总成本 (元)" }
          },
          y1: {
            type: "linear",
            position: "right",
            beginAtZero: true,
            grid: { drawOnChartArea: false },
            title: { display: true, text: "每公里 (元)" }
          }
        }
      }
    });
  }

  if (breakdownCanvas.value) {
    breakdownChart = new Chart(breakdownCanvas.value, {
      type: "doughnut",
      data: {
        labels: ["充电费用", "其他费用"],
        datasets: [
          {
            data: [
              Number(data.value.electricChargingCost || 0),
              Number(data.value.electricOtherCost || 0)
            ],
            backgroundColor: ["#10b981", "#f59e0b"],
            borderWidth: 2,
            borderColor: "#ffffff"
          }
        ]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false
      }
    });
  }

  if (fuelComparisonCanvas.value) {
    const mileage = data.value.electricVehicleMileage || 1;
    const evFuel = Number(data.value.electricChargingCost || 0);
    const oilFuel = Number(data.value.oilVehicleFuelCost || 0);
    const evFuelPerKm = Number((evFuel / mileage).toFixed(2));
    const oilFuelPerKm = Number((oilFuel / mileage).toFixed(2));

    fuelComparisonChart = new Chart(fuelComparisonCanvas.value, {
      type: "bar",
      data: {
        labels: ["总费用", "每公里成本"],
        datasets: [
          {
            label: "电费总费用",
            data: [evFuel, null],
            backgroundColor: "rgba(16, 185, 129, 0.75)",
            yAxisID: "y"
          },
          {
            label: "油费总费用",
            data: [oilFuel, null],
            backgroundColor: "rgba(244, 63, 94, 0.75)",
            yAxisID: "y"
          },
          {
            label: "电费每公里成本",
            data: [null, evFuelPerKm],
            backgroundColor: "rgba(110, 231, 183, 0.85)",
            yAxisID: "y1"
          },
          {
            label: "油费每公里成本",
            data: [null, oilFuelPerKm],
            backgroundColor: "rgba(253, 164, 175, 0.85)",
            yAxisID: "y1"
          }
        ]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        scales: {
          y: {
            type: "linear",
            position: "left",
            beginAtZero: true,
            title: { display: true, text: "总费用 (元)" }
          },
          y1: {
            type: "linear",
            position: "right",
            beginAtZero: true,
            grid: { drawOnChartArea: false },
            title: { display: true, text: "每公里 (元)" }
          }
        }
      }
    });
  }
}

async function loadData() {
  loading.value = true;
  try {
    const { startDate, endDate } = getDateRange();
    data.value = await electricVehicleCostApi.getOilCostComparison({
      startDate,
      endDate
    });
    await nextTick();
    renderCharts();
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载对比数据失败"));
  } finally {
    loading.value = false;
  }
}

function selectRange(val: string) {
  timeRange.value = val;
  if (val !== "custom") {
    loadData();
  }
}

function onCustomDateChange() {
  if (customStart.value && customEnd.value) {
    loadData();
  }
}

onMounted(() => {
  loadData();
});

onUnmounted(() => {
  destroyCharts();
});
</script>

<template>
  <div class="space-y-4">
    <div class="card">
      <div class="card-header">
        <h1 class="card-title">统计分析</h1>
        <div class="flex flex-wrap gap-1.5">
          <button
            v-for="opt in rangeOptions"
            :key="opt.value"
            type="button"
            :class="[
              'btn btn-sm',
              timeRange === opt.value ? 'btn-primary' : 'btn-secondary'
            ]"
            @click="selectRange(opt.value)"
          >
            {{ opt.label }}
          </button>
        </div>
      </div>

      <div class="card-body space-y-5">
        <div
          v-if="timeRange === 'custom'"
          class="flex flex-wrap items-center gap-2.5"
        >
          <input
            v-model="customStart"
            type="date"
            class="input w-40"
            @change="onCustomDateChange"
          />
          <span class="text-xs text-slate-400">至</span>
          <input
            v-model="customEnd"
            type="date"
            class="input w-40"
            @change="onCustomDateChange"
          />
        </div>

        <AppLoading v-if="loading && !data" />

        <template v-else>
          <div class="grid grid-cols-2 gap-3 lg:grid-cols-4">
            <div class="rounded-xl bg-slate-50 p-4 ring-1 ring-slate-200/70">
              <div class="text-xs text-slate-500">电车总花费</div>
              <div class="mt-1 text-xl font-bold text-slate-900">
                ¥{{ Number(data?.electricVehicleTotalCost ?? 0).toFixed(2) }}
              </div>
            </div>
            <div class="rounded-xl bg-slate-50 p-4 ring-1 ring-slate-200/70">
              <div class="text-xs text-slate-500">电车行驶里程</div>
              <div class="mt-1 text-xl font-bold text-slate-900">
                {{ Number(data?.electricVehicleMileage ?? 0).toFixed(0) }} km
              </div>
            </div>
            <div class="rounded-xl bg-slate-50 p-4 ring-1 ring-slate-200/70">
              <div class="text-xs text-slate-500">电车每公里成本</div>
              <div class="mt-1 text-xl font-bold text-slate-900">
                ¥{{ Number(data?.electricVehicleCostPerKm ?? 0).toFixed(2) }}
              </div>
            </div>
            <div
              class="rounded-xl bg-emerald-50 p-4 ring-1 ring-emerald-200/70"
            >
              <div class="text-xs text-emerald-700">节省金额</div>
              <div class="mt-1 text-xl font-bold text-emerald-700">
                ¥{{ Number(data?.savings ?? 0).toFixed(2) }}
              </div>
            </div>
          </div>

          <div class="grid grid-cols-1 gap-4 lg:grid-cols-2">
            <div class="rounded-xl border border-slate-200 p-4">
              <h2 class="mb-3 text-sm font-semibold text-slate-800">
                油电成本对比
              </h2>
              <div class="relative h-72 w-full">
                <canvas ref="comparisonCanvas" />
              </div>
            </div>
            <div class="rounded-xl border border-slate-200 p-4">
              <h2 class="mb-3 text-sm font-semibold text-slate-800">
                成本构成分析
              </h2>
              <div class="relative h-72 w-full">
                <canvas ref="breakdownCanvas" />
              </div>
            </div>
          </div>

          <div class="rounded-xl border border-slate-200 p-4">
            <h2 class="mb-3 text-sm font-semibold text-slate-800">
              电费油费对比
            </h2>
            <div class="relative h-72 w-full">
              <canvas ref="fuelComparisonCanvas" />
            </div>
          </div>

          <div class="grid grid-cols-1 gap-4 md:grid-cols-2">
            <div class="rounded-xl border border-slate-200 p-4 text-sm">
              <h3 class="mb-2.5 font-semibold text-slate-800">电车成本明细</h3>
              <dl class="space-y-1.5 text-slate-600">
                <div class="flex justify-between">
                  <dt>充电费用</dt>
                  <dd class="font-medium text-slate-900">
                    ¥{{ data?.electricChargingCost?.toFixed(2) ?? "0.00" }}
                  </dd>
                </div>
                <div class="flex justify-between">
                  <dt>其他费用</dt>
                  <dd class="font-medium text-slate-900">
                    ¥{{ data?.electricOtherCost?.toFixed(2) ?? "0.00" }}
                  </dd>
                </div>
                <div class="flex justify-between">
                  <dt>每公里成本</dt>
                  <dd class="font-medium text-slate-900">
                    ¥{{ data?.electricVehicleCostPerKm?.toFixed(2) ?? "0.00" }}
                  </dd>
                </div>
              </dl>
            </div>

            <div class="rounded-xl border border-slate-200 p-4 text-sm">
              <h3 class="mb-2.5 font-semibold text-slate-800">
                油车成本（相同里程）
              </h3>
              <dl class="space-y-1.5 text-slate-600">
                <div class="flex justify-between">
                  <dt>油费</dt>
                  <dd class="font-medium text-slate-900">
                    ¥{{ data?.oilVehicleFuelCost?.toFixed(2) ?? "0.00" }}
                  </dd>
                </div>
                <div class="flex justify-between">
                  <dt>每公里成本</dt>
                  <dd class="font-medium text-slate-900">
                    ¥{{ data?.oilVehicleCostPerKm?.toFixed(3) ?? "0.000" }}
                  </dd>
                </div>
                <div class="flex justify-between">
                  <dt>总花费</dt>
                  <dd class="font-medium text-slate-900">
                    ¥{{ data?.oilVehicleTotalCost?.toFixed(2) ?? "0.00" }}
                  </dd>
                </div>
              </dl>
            </div>
          </div>

          <div class="rounded-xl bg-slate-50 p-4 text-sm text-slate-600">
            <div class="grid grid-cols-2 gap-2 sm:grid-cols-4">
              <div>省份：{{ data?.province || "-" }}</div>
              <div>汽油标号：{{ data?.gasolineGrade ?? "-" }}号</div>
              <div>百公里油耗：{{ data?.fuelConsumption ?? "-" }}升</div>
              <div>
                最新参考油价：¥{{
                  data?.currentGasolinePrice?.toFixed(2) ?? "-"
                }}/升
              </div>
            </div>
            <p class="mt-2 text-xs text-slate-500">
              油车费用根据充电日期对应的实际油价计算，而非使用单一最新油价。节省比例：{{
                data?.savingsPercentage?.toFixed(1) ?? "0.0"
              }}%
            </p>
          </div>
        </template>
      </div>
    </div>
  </div>
</template>

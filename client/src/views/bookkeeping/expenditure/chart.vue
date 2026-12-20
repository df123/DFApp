<script setup lang="ts">
import { ref, onMounted, onUnmounted, nextTick } from "vue";
import Chart from "chart.js/auto";
import { bookkeepingExpenditureApi } from "@/api/bookkeeping";
import type { MonthlyExpenditureDto } from "@/types/api";
import { toast, extractErrorMessage } from "@/utils/toast";

const selectedYear = ref(new Date().getFullYear());
const chartCanvas = ref<HTMLCanvasElement | null>(null);
let chartInstance: Chart | null = null;

const yearOptions: number[] = [];
for (let year = new Date().getFullYear(); year >= 2024; year--) {
  yearOptions.push(year);
}

function initChart() {
  if (!chartCanvas.value) return;
  const ctx = chartCanvas.value.getContext("2d");
  if (!ctx) return;

  chartInstance = new Chart(ctx, {
    type: "bar",
    data: { labels: [], datasets: [] },
    options: {
      responsive: true,
      maintainAspectRatio: false,
      scales: {
        y: {
          beginAtZero: true,
          title: { display: true, text: "金额 (元)" }
        },
        x: {
          title: { display: true, text: "月份" }
        }
      },
      plugins: {
        legend: {
          position: "top",
          labels: { usePointStyle: true }
        },
        tooltip: {
          mode: "point",
          intersect: true,
          callbacks: {
            title: context => `月份: ${context[0].label}`,
            label: context =>
              `${context.dataset.label}: ${Number(context.parsed.y || 0).toFixed(2)} 元`
          }
        }
      }
    }
  });

  loadChartData();
}

async function loadChartData() {
  try {
    const result = await bookkeepingExpenditureApi.getMonthlyExpenditure(
      selectedYear.value
    );
    updateChart(result);
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载图表数据失败"));
  }
}

function updateChart(data: MonthlyExpenditureDto) {
  if (!chartInstance) return;
  chartInstance.data = {
    labels: data.labels || [],
    datasets: [
      {
        label: "总支出",
        data: data.totalData || [],
        backgroundColor: "rgba(54, 162, 235, 0.5)",
        borderColor: "rgba(54, 162, 235, 1)",
        borderWidth: 1
      },
      {
        label: "个人支出",
        data: data.selfData || [],
        backgroundColor: "rgba(75, 192, 192, 0.5)",
        borderColor: "rgba(75, 192, 192, 1)",
        borderWidth: 1
      },
      {
        label: "非个人支出",
        data: data.nonSelfData || [],
        backgroundColor: "rgba(255, 99, 132, 0.5)",
        borderColor: "rgba(255, 99, 132, 1)",
        borderWidth: 1
      },
      {
        label: "总支出平均值",
        data: Array(12).fill(data.totalAverage || 0),
        type: "line",
        borderColor: "rgba(54, 162, 235, 1)",
        borderWidth: 2,
        borderDash: [5, 5],
        fill: false
      },
      {
        label: "个人支出平均值",
        data: Array(12).fill(data.selfAverage || 0),
        type: "line",
        borderColor: "rgba(75, 192, 192, 1)",
        borderWidth: 2,
        borderDash: [5, 5],
        fill: false
      },
      {
        label: "非个人支出平均值",
        data: Array(12).fill(data.nonSelfAverage || 0),
        type: "line",
        borderColor: "rgba(255, 99, 132, 1)",
        borderWidth: 2,
        borderDash: [5, 5],
        fill: false
      }
    ]
  };
  chartInstance.update();
}

onMounted(() => {
  nextTick(() => initChart());
});

onUnmounted(() => {
  if (chartInstance) {
    chartInstance.destroy();
    chartInstance = null;
  }
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">支出图表 - 月度统计</h1>
      <select
        v-model.number="selectedYear"
        class="select w-32"
        @change="loadChartData"
      >
        <option v-for="year in yearOptions" :key="year" :value="year">
          {{ year }}年
        </option>
      </select>
    </div>

    <div class="card-body">
      <div class="relative h-80 min-h-[380px] w-full sm:h-[60vh] lg:h-[calc(100vh-14rem)]">
        <canvas ref="chartCanvas" />
      </div>
    </div>
  </div>
</template>

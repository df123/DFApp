<script setup lang="ts">
import { ref, onMounted, nextTick, onUnmounted } from "vue";
import Chart from "chart.js/auto";
import type { ConstsDto, StatisticsWinDto } from "@/types/business";
import { lotteryApi } from "@/api/lottery";
import AppLoading from "@/components/ui/AppLoading.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import { toast, extractErrorMessage } from "@/utils/toast";

const loading = ref(false);
const lotteryTypes = ref<ConstsDto[]>([]);
const statisticsData = ref<StatisticsWinDto[]>([]);
const chartCanvas = ref<HTMLCanvasElement | null>(null);
let chart: Chart | null = null;

const filterParams = ref({
  lotteryType: "",
  purchasedPeriod: "",
  winningPeriod: ""
});

function renderChart() {
  if (!chartCanvas.value || statisticsData.value.length === 0) return;
  if (chart) {
    chart.destroy();
    chart = null;
  }

  chart = new Chart(chartCanvas.value, {
    type: "bar",
    data: {
      labels: statisticsData.value.map(item => item.code),
      datasets: [
        {
          label: "购买金额",
          data: statisticsData.value.map(item => item.buyAmount),
          backgroundColor: "rgba(54, 162, 235, 0.8)",
          borderColor: "rgba(54, 162, 235, 1)",
          borderWidth: 1,
          borderRadius: 4
        },
        {
          label: "中奖金额",
          data: statisticsData.value.map(item => item.winAmount),
          backgroundColor: "rgba(255, 99, 132, 0.8)",
          borderColor: "rgba(255, 99, 132, 1)",
          borderWidth: 1,
          borderRadius: 4
        }
      ]
    },
    options: {
      responsive: true,
      maintainAspectRatio: false,
      scales: {
        y: {
          beginAtZero: true,
          title: { display: true, text: "金额" },
          ticks: { callback: value => `¥${value}` }
        },
        x: {
          title: { display: true, text: "期号" }
        }
      },
      plugins: {
        legend: { position: "top" },
        title: { display: true, text: "彩票购买与中奖金额统计" }
      }
    }
  });
}

async function updateChart() {
  try {
    const { purchasedPeriod, winningPeriod, lotteryType } = filterParams.value;
    const data = await lotteryApi.getStatisticsWin(
      purchasedPeriod,
      winningPeriod,
      lotteryType
    );
    statisticsData.value = Array.isArray(data) ? data : [];
    await nextTick();
    renderChart();
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取统计数据失败"));
    statisticsData.value = [];
  }
}

function handlePeriodChange() {
  const { purchasedPeriod, winningPeriod } = filterParams.value;
  if (purchasedPeriod.trim() && !winningPeriod.trim()) {
    filterParams.value.winningPeriod = purchasedPeriod;
  }
  if (winningPeriod.trim() && !purchasedPeriod.trim()) {
    filterParams.value.purchasedPeriod = winningPeriod;
  }
  updateChart();
}

onMounted(async () => {
  loading.value = true;
  try {
    const consts = await lotteryApi.getLotteryConsts();
    lotteryTypes.value = Array.isArray(consts) ? consts : [];
    if (lotteryTypes.value.length > 0) {
      filterParams.value.lotteryType = lotteryTypes.value[0].lotteryType;
    }
    await updateChart();
  } catch (error) {
    toast.error(extractErrorMessage(error, "初始化数据失败"));
  } finally {
    loading.value = false;
  }
});

onUnmounted(() => {
  chart?.destroy();
  chart = null;
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">彩票统计分析</h1>
    </div>

    <div class="card-body space-y-5">
      <div class="grid grid-cols-1 gap-2.5 sm:grid-cols-3">
        <select
          v-model="filterParams.lotteryType"
          class="select"
          @change="updateChart"
        >
          <option
            v-for="t in lotteryTypes"
            :key="t.lotteryTypeEng"
            :value="t.lotteryType"
          >
            {{ t.lotteryType }}
          </option>
        </select>
        <input
          v-model="filterParams.purchasedPeriod"
          type="text"
          placeholder="购买期号"
          class="input"
          @change="handlePeriodChange"
        />
        <input
          v-model="filterParams.winningPeriod"
          type="text"
          placeholder="开奖期号"
          class="input"
          @change="handlePeriodChange"
        />
      </div>

      <AppLoading v-if="loading" />
      <AppEmpty v-else-if="statisticsData.length === 0" text="暂无统计数据" />
      <div v-else class="relative h-96 w-full">
        <canvas ref="chartCanvas" />
      </div>
    </div>
  </div>
</template>

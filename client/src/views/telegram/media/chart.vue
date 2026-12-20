<script setup lang="ts">
import { ref, onMounted, onUnmounted, nextTick } from "vue";
import Chart from "chart.js/auto";
import { mediaInfoApi } from "@/api/mediaInfo";
import type { ChartDataDto } from "@/types/business";
import { toast, extractErrorMessage } from "@/utils/toast";

const chartCanvas = ref<HTMLCanvasElement | null>(null);
let chartInstance: Chart | null = null;

async function loadChartData() {
  try {
    const data: ChartDataDto = await mediaInfoApi.getChartData();
    if (!chartInstance) return;
    chartInstance.data = {
      labels: data.labels || [],
      datasets: [
        {
          label: "媒体数量",
          data: data.datas || [],
          backgroundColor: "rgba(54, 162, 235, 0.5)",
          borderColor: "rgba(54, 162, 235, 1)",
          borderWidth: 1
        }
      ]
    };
    chartInstance.update();
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载图表数据失败"));
  }
}

onMounted(() => {
  nextTick(() => {
    if (!chartCanvas.value) return;
    chartInstance = new Chart(chartCanvas.value, {
      type: "bar",
      data: { labels: [], datasets: [] },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        scales: {
          y: { beginAtZero: true, title: { display: true, text: "数量" } },
          x: { title: { display: true, text: "类别" } }
        }
      }
    });
    loadChartData();
  });
});

onUnmounted(() => {
  chartInstance?.destroy();
  chartInstance = null;
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">媒体图表</h1>
    </div>

    <div class="card-body">
      <div class="relative h-80 min-h-[380px] w-full sm:h-[60vh] lg:h-[calc(100vh-14rem)]">
        <canvas ref="chartCanvas" />
      </div>
    </div>
  </div>
</template>

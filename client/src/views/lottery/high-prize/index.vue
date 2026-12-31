<script setup lang="ts">
import { ref, computed, onMounted, onUnmounted, nextTick } from "vue";
import { Chart } from "chart.js/auto";
import {
  Trophy,
  Sparkles,
  Target,
  Scale,
  RefreshCw,
  AlertTriangle,
  Database,
  ChevronDown,
  ChevronUp,
  Info,
  ArrowUpDown
} from "lucide-vue-next";
import { lotteryAnalysisApi } from "@/api/lottery";
import type {
  LotteryComparisonResponseDto,
  LotteryHistoryPayoutResponseDto,
  LotteryDataStatusDto,
  PlayComparisonRowDto
} from "@/types/business";
import AppLoading from "@/components/ui/AppLoading.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { formatDateTime } from "@/utils/format";

const BUDGET_PRESETS = [20, 100, 500, 1000, 5000];
const LOTTERY_TABS = [
  "双色球",
  "超级大乐透",
  "快乐8",
  "七乐彩",
  "7星彩",
  "排列5",
  "香港六合彩"
];

const SERIES_COLORS = [
  "#059669",
  "#0284c7",
  "#7c3aed",
  "#d97706",
  "#e11d48",
  "#0d9488",
  "#4f46e5",
  "#ea580c",
  "#64748b"
];

type SortField =
  | "normalizedScore"
  | "topPrizeAmount"
  | "topPrizeSingleBetProbability"
  | "topPrizeBudgetHitProbability"
  | "meanTopPrizeEfficiency"
  | "medianTopPrizeEfficiency"
  | "millionEquivalentExpectationIndex"
  | "expectedCostPerMillionTopPrize";

// 控制参数
const budget = ref<number>(100);
const windowKey = ref<string>("currentRule");
const basis = ref<
  "historicalMean" | "historicalMedian" | "historicalMax" | "theoreticalCap"
>("historicalMean");
const minTopPrize = ref<number>(0);
const sortField = ref<SortField>("normalizedScore");
const sortDesc = ref<boolean>(true);
const activeLotteryTab = ref<string>("超级大乐透");
const showMethodology = ref<boolean>(false);

// 数据状态
const loadingCompare = ref(false);
const loadingHistory = ref(false);
const loadingStatus = ref(false);
const syncing = ref(false);

const compareData = ref<LotteryComparisonResponseDto | null>(null);
const historyData = ref<LotteryHistoryPayoutResponseDto | null>(null);
const dataStatus = ref<LotteryDataStatusDto | null>(null);

// 图表实例
const scoreCanvasRef = ref<HTMLCanvasElement | null>(null);
const scatterCanvasRef = ref<HTMLCanvasElement | null>(null);
const trendCanvasRef = ref<HTMLCanvasElement | null>(null);
const distCanvasRef = ref<HTMLCanvasElement | null>(null);
let scoreChart: Chart | null = null;
let scatterChart: Chart | null = null;
let trendChart: Chart | null = null;
let distChart: Chart | null = null;

function formatMoneyWan(val?: number | null, currency = "CNY"): string {
  if (val == null || val <= 0) return "-";
  const unitYi = currency === "HKD" ? "亿港元" : "亿";
  const unitWan = currency === "HKD" ? "万港元" : "万";
  const unitYuan = currency === "HKD" ? "港元" : "元";
  if (val >= 100000000) return `${(val / 100000000).toFixed(2)} ${unitYi}`;
  if (val >= 10000) {
    const w = val / 10000;
    return w >= 100 ? `${w.toFixed(0)} ${unitWan}` : `${w.toFixed(1)} ${unitWan}`;
  }
  return `${Math.round(val).toLocaleString()} ${unitYuan}`;
}

function sourceLabel(source: string): string {
  if (source === "CWL") return "福彩官网";
  if (source === "HKJC") return "香港马会";
  return "体彩官方";
}

function sourceShortLabel(source: string): string {
  if (source === "CWL") return "福彩";
  if (source === "HKJC") return "港马会";
  return "体彩";
}

function formatProbability(p?: number | null): string {
  if (!p || p <= 0) return "-";
  const pct = p * 100;
  if (pct >= 1) return `${pct.toFixed(3)}%`;
  if (pct >= 0.01) return `${pct.toFixed(4)}%`;
  if (pct >= 0.0001) return `${pct.toFixed(5)}%`;
  return `${pct.toFixed(6)}%`;
}

function formatOneIn(inv?: number | null): string {
  if (!inv || !Number.isFinite(inv) || inv <= 0) return "-";
  if (inv >= 100000000) return `1 / ${(inv / 100000000).toFixed(2)}亿`;
  if (inv >= 10000) return `1 / ${(inv / 10000).toFixed(1)}万`;
  return `1 / ${Math.round(inv).toLocaleString()}`;
}

function formatEfficiency(val?: number | null): string {
  if (val == null || val <= 0) return "-";
  return `${(val * 100).toFixed(2)}%`;
}

const sortedPlays = computed(() => {
  if (!compareData.value) return [];
  const field = sortField.value;
  const factor = sortDesc.value ? -1 : 1;
  return [...compareData.value.plays].sort((a, b) => {
    const va = Number(a[field] ?? 0);
    const vb = Number(b[field] ?? 0);
    if (va !== vb) return (va - vb) * factor;
    return b.topPrizeEfficiency - a.topPrizeEfficiency;
  });
});

function toggleSort(field: SortField) {
  if (sortField.value === field) {
    sortDesc.value = !sortDesc.value;
  } else {
    sortField.value = field;
    sortDesc.value = field !== "expectedCostPerMillionTopPrize";
  }
}

function destroyChart(instance: Chart | null): null {
  if (instance) instance.destroy();
  return null;
}

function renderScoreChart() {
  scoreChart = destroyChart(scoreChart);
  if (!scoreCanvasRef.value || !compareData.value?.plays.length) return;

  const list = [...compareData.value.plays].sort(
    (a, b) => b.normalizedScore - a.normalizedScore
  );

  scoreChart = new Chart(scoreCanvasRef.value, {
    type: "bar",
    data: {
      labels: list.map(
        p => `${p.displayName}（${formatMoneyWan(p.topPrizeAmount)}）`
      ),
      datasets: [
        {
          label: "头奖效率相对分（0~100）",
          data: list.map(p => p.normalizedScore),
          backgroundColor: list.map((_, idx) =>
            idx === 0
              ? "#059669"
              : idx === 1
                ? "#0284c7"
                : "#94a3b8"
          ),
          borderRadius: 6
        }
      ]
    },
    options: {
      responsive: true,
      maintainAspectRatio: false,
      indexAxis: "y",
      scales: {
        x: {
          min: 0,
          max: 105,
          title: { display: true, text: "头奖效率相对分（最高者 = 100 分，非中奖概率）" }
        }
      },
      plugins: {
        legend: { display: false },
        tooltip: {
          callbacks: {
            label: ctx => {
              const row: PlayComparisonRowDto = list[ctx.dataIndex];
              return [
                `相对分: ${row.normalizedScore.toFixed(2)} 分（非中奖概率）`,
                `头奖期望回报效率: ${formatEfficiency(row.topPrizeEfficiency)}`,
                `均值排名 #${row.meanRank} · 中位排名 #${row.medianRank}`,
                `最高奖金: ${formatMoneyWan(row.topPrizeAmount)} · 单注 ${formatOneIn(row.topPrizeOneInTickets)}`
              ];
            }
          }
        }
      }
    }
  });
}

function renderScatterChart() {
  scatterChart = destroyChart(scatterChart);
  if (!scatterCanvasRef.value || !compareData.value?.plays.length) return;

  const list = compareData.value.plays;
  const datasets = list.map((p, idx) => ({
    label: p.displayName,
    data: [
      {
        x: +(p.topPrizeAmount / 10000).toFixed(2),
        y: p.topPrizeBudgetHitProbability * 100
      }
    ],
    backgroundColor: SERIES_COLORS[idx % SERIES_COLORS.length],
    borderColor: "#ffffff",
    borderWidth: 1.5,
    pointRadius: Math.max(6, Math.min(13, 5 + p.normalizedScore / 14)),
    pointHoverRadius: 14
  }));

  scatterChart = new Chart(scatterCanvasRef.value, {
    type: "scatter",
    data: { datasets },
    options: {
      responsive: true,
      maintainAspectRatio: false,
      scales: {
        x: {
          type: "logarithmic",
          title: { display: true, text: "各自最高奖金（万元，对数刻度）" },
          ticks: {
            callback: v => {
              const n = Number(v);
              if (n >= 100) return `${n}万`;
              return `${n}万`;
            }
          }
        },
        y: {
          type: "logarithmic",
          title: {
            display: true,
            text: `${budget.value}元命中各自头奖概率（%，对数刻度）`
          },
          ticks: {
            callback: v => `${Number(v).toPrecision(2)}%`
          }
        }
      },
      plugins: {
        legend: {
          position: "bottom",
          labels: { boxWidth: 10, font: { size: 11 } }
        },
        tooltip: {
          callbacks: {
            label: ctx => {
              const row = list[ctx.datasetIndex];
              return [
                `${row.displayName}（${row.topPrizeTierName}）`,
                `最高奖金: ${formatMoneyWan(row.topPrizeAmount)}`,
                `${budget.value}元命中概率: ${formatProbability(row.topPrizeBudgetHitProbability)}（${formatOneIn(row.topPrizeOneInBudgets)}）`,
                `归一化得分: ${row.normalizedScore.toFixed(2)} 分（E_top=${formatEfficiency(row.topPrizeEfficiency)}）`
              ];
            }
          }
        }
      }
    }
  });
}

function renderHistoryCharts() {
  trendChart = destroyChart(trendChart);
  distChart = destroyChart(distChart);
  if (!historyData.value) return;

  if (trendCanvasRef.value && historyData.value.trend.length > 0) {
    const trend = historyData.value.trend;
    const isHkd = historyData.value.currency === "HKD";
    const unitLabel = isHkd ? "万港元" : "万元";
    const datasets: any[] = [
      {
        label: `头奖单注（${unitLabel}）`,
        data: trend.map(t =>
          t.firstPrizeMoney != null
            ? +(t.firstPrizeMoney / 10000).toFixed(1)
            : null
        ),
        borderColor: "#059669",
        backgroundColor: "rgba(5,150,105,0.1)",
        borderWidth: 2,
        pointRadius: 2,
        spanGaps: true
      }
    ];
    if (historyData.value.lotteryName === "超级大乐透") {
      datasets.push({
        label: "头奖+追加（万元）",
        data: trend.map(t =>
          t.firstAddTotalMoney != null
            ? +(t.firstAddTotalMoney / 10000).toFixed(1)
            : null
        ),
        borderColor: "#e11d48",
        borderWidth: 2,
        pointRadius: 2,
        spanGaps: true
      });
    }
    trendChart = new Chart(trendCanvasRef.value, {
      type: "line",
      data: {
        labels: trend.map(t => t.code),
        datasets
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        scales: {
          x: { ticks: { maxTicksLimit: 10, font: { size: 10 } } },
          y: { title: { display: true, text: `单注奖金（${unitLabel}）` } }
        },
        plugins: {
          legend: {
            position: "bottom",
            labels: { boxWidth: 12, font: { size: 11 } }
          }
        }
      }
    });
  }

  if (distCanvasRef.value && historyData.value.topPrizeDistribution.length > 0) {
    const dist = historyData.value.topPrizeDistribution;
    distChart = new Chart(distCanvasRef.value, {
      type: "bar",
      data: {
        labels: dist.map(b => b.label),
        datasets: [
          {
            label: "有效开出期数",
            data: dist.map(b => b.count),
            backgroundColor: "#0284c7",
            borderRadius: 6
          }
        ]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        scales: {
          y: { beginAtZero: true, title: { display: true, text: "期数" } }
        },
        plugins: {
          legend: { display: false },
          tooltip: {
            callbacks: {
              label: ctx => {
                const b = dist[ctx.dataIndex];
                return `${b.count} 期（占比 ${b.ratio}%）`;
              }
            }
          }
        }
      }
    });
  }
}

async function fetchCompare() {
  if (!budget.value || budget.value < 2) {
    budget.value = 2;
  }
  loadingCompare.value = true;
  try {
    compareData.value = await lotteryAnalysisApi.compare({
      budget: budget.value,
      window: windowKey.value,
      basis: basis.value,
      minTopPrize: minTopPrize.value
    });
    await nextTick();
    renderScoreChart();
    renderScatterChart();
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载高奖金归一化分析失败"));
  } finally {
    loadingCompare.value = false;
  }
}

async function fetchHistory() {
  loadingHistory.value = true;
  try {
    historyData.value = await lotteryAnalysisApi.getHistoryPayouts({
      lotteryName: activeLotteryTab.value,
      window: windowKey.value
    });
    await nextTick();
    renderHistoryCharts();
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载历史派奖数据失败"));
  } finally {
    loadingHistory.value = false;
  }
}

async function fetchDataStatus() {
  loadingStatus.value = true;
  try {
    dataStatus.value = await lotteryAnalysisApi.getDataStatus();
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载采集状态失败"));
  } finally {
    loadingStatus.value = false;
  }
}

function selectBudgetPreset(amount: number) {
  budget.value = amount;
  fetchCompare();
}

function handleWindowChange() {
  fetchCompare();
  fetchHistory();
}

async function handleSync(fullHistory: boolean) {
  syncing.value = true;
  try {
    const res = await lotteryAnalysisApi.syncData({
      fullHistory,
      backfillMissingPrizegrades: true
    });
    if (res.skippedDueToLock) {
      toast.info(res.message);
    } else {
      toast.success(res.message);
    }
    await Promise.all([fetchDataStatus(), fetchCompare(), fetchHistory()]);
  } catch (error) {
    toast.error(extractErrorMessage(error, "触发数据采集失败"));
  } finally {
    syncing.value = false;
  }
}

function syncStatusVariant(
  status: string
): "success" | "warning" | "danger" | "info" {
  if (status === "Success") return "success";
  if (status === "NoNewData") return "info";
  if (status === "Failed") return "danger";
  return "warning";
}

onMounted(() => {
  fetchCompare();
  fetchHistory();
  fetchDataStatus();
});

onUnmounted(() => {
  scoreChart = destroyChart(scoreChart);
  scatterChart = destroyChart(scatterChart);
  trendChart = destroyChart(trendChart);
  distChart = destroyChart(distChart);
});
</script>

<template>
  <div class="space-y-4">
    <!-- 顶部控制面板 -->
    <div class="card">
      <div class="card-header">
        <div>
          <h1 class="card-title">高奖金概率与头奖期望回报效率分析</h1>
          <p class="mt-0.5 text-xs text-slate-500">
            先标出各玩法各自最高奖金与精确概率，再按「头奖期望回报效率（均值主排名 + 中位辅排名）」归一化对比
          </p>
        </div>
        <button
          type="button"
          class="btn btn-secondary btn-sm"
          @click="showMethodology = !showMethodology"
        >
          <Info class="h-3.5 w-3.5" />
          归一化算法说明
          <ChevronUp v-if="showMethodology" class="h-3.5 w-3.5" />
          <ChevronDown v-else class="h-3.5 w-3.5" />
        </button>
      </div>

      <div class="card-body space-y-4">
        <div
          v-if="showMethodology"
          class="rounded-xl border border-slate-200 bg-slate-50 p-3.5 text-xs leading-relaxed text-slate-600"
        >
          <p class="font-medium text-slate-800">核心公式、口径与现行规则版本：</p>
          <ul class="mt-1.5 list-disc space-y-1 pl-4">
            <li>
              <strong>各自最高奖精确概率</strong>：基于
              <code class="rounded bg-white px-1 py-0.5 text-slate-800">BigInteger</code>
              组合数精确计算单注命中头奖概率
              <code class="rounded bg-white px-1 py-0.5 text-slate-800">p_top</code>；
              预算命中概率采用独立随机选号模型
              <code class="rounded bg-white px-1 py-0.5 text-slate-800">1 - exp(N · ln(1 - p_top))</code>
              （允许重复选号；唯一头奖玩法若同盘不重复买 N 注，互斥精确概率为 <code class="rounded bg-white px-1 py-0.5 text-slate-800">min(1, N·p_top)</code>）。
            </li>
            <li>
              <strong>头奖期望回报效率（归一化基准）</strong>：
              <code class="rounded bg-white px-1 py-0.5 text-slate-800">E_top = p_top × V_top / c</code>
              ，表示每投入 1 元来自头奖的理论期望奖金（剔除小奖干扰）。<strong>均值口径（E_mean）为数学期望主排名</strong>，<strong>中位口径（E_median）为典型回报辅助排名</strong>。
            </li>
            <li>
              <strong>头奖效率相对分（0~100）</strong>：将当前范围最高 <code class="rounded bg-white px-1 py-0.5 text-slate-800">E_top</code> 记为 100 分，其余按比例折算；<strong>100 分不代表中奖概率或整体返奖率 100%</strong>。
            </li>
            <li>
              <strong>百万奖金等价头奖期望指数</strong>：
              <code class="rounded bg-white px-1 py-0.5 text-slate-800">P_top(B) × (V_top / 1,000,000)</code>
              ，属于按奖金金额加权的期望指数，<strong>不是实际中 100 万元的概率</strong>。
            </li>
            <li>
              <strong>现行规则生效日（与历史采集起点已解耦）</strong>：快乐8 选九/选十自 <strong>2025-12-30（2025350期）</strong> 起（选九改为浮动封顶25万）；超级大乐透自 <strong>2026-01-31（26014期）</strong> 起（7奖级+一/二等奖单期总奖1亿封顶）；双色球自 <strong>2026-02-01（2026014期）</strong> 起（计提比例 51%）。
            </li>
          </ul>
        </div>

        <div class="grid grid-cols-1 gap-3 md:grid-cols-2 lg:grid-cols-4">
          <div>
            <label class="label">投入预算（元）</label>
            <div class="flex gap-1.5">
              <input
                v-model.number="budget"
                type="number"
                min="2"
                max="10000000"
                step="10"
                class="input input-sm"
                @change="fetchCompare"
              />
              <button
                type="button"
                class="btn btn-primary btn-sm shrink-0"
                @click="fetchCompare"
              >
                计算
              </button>
            </div>
            <div class="mt-1.5 flex flex-wrap gap-1">
              <button
                v-for="preset in BUDGET_PRESETS"
                :key="preset"
                type="button"
                class="rounded-md px-2 py-0.5 text-[11px] font-medium transition-colors"
                :class="
                  budget === preset
                    ? 'bg-emerald-600 text-white'
                    : 'bg-slate-100 text-slate-600 hover:bg-slate-200'
                "
                @click="selectBudgetPreset(preset)"
              >
                {{ preset }}元
              </button>
            </div>
          </div>

          <div>
            <label class="label">头奖金额口径</label>
            <select
              v-model="basis"
              class="select select-sm"
              @change="fetchCompare"
            >
              <option value="historicalMean">历史实派均值（期望主排名）</option>
              <option value="historicalMedian">历史实派中位数（典型辅助）</option>
              <option value="historicalMax">历史实派最高值</option>
              <option value="theoreticalCap">官方理论封顶</option>
            </select>
          </div>

          <div>
            <label class="label">历史时间窗口</label>
            <select
              v-model="windowKey"
              class="select select-sm"
              @change="handleWindowChange"
            >
              <option value="currentRule">现行规则期（推荐）</option>
              <option value="recent3y">近 3 年</option>
              <option value="recent1y">近 1 年</option>
              <option value="all">全部历史</option>
            </select>
          </div>

          <div>
            <label class="label">参与对比玩法范围</label>
            <select
              v-model.number="minTopPrize"
              class="select select-sm"
              @change="fetchCompare"
            >
              <option :value="0">全部 10 种玩法</option>
              <option :value="1000000">仅看头奖 ≥ 100 万</option>
              <option :value="5000000">仅看头奖 ≥ 500 万</option>
            </select>
            <div v-if="compareData" class="mt-1 text-[11px] text-slate-400">
              港币汇率：1 HKD = {{ compareData.hkdToCnyRate.toFixed(4) }} CNY（{{
                compareData.hkdRateSource === "Live" ? "实时" : "参考"
              }}）
            </div>
          </div>
        </div>

        <div
          v-if="compareData && compareData.riskWarnings.length > 0"
          class="space-y-1 rounded-xl border border-amber-200/80 bg-amber-50/70 px-3.5 py-2.5 text-xs text-amber-800"
        >
          <div
            v-for="(w, i) in compareData.riskWarnings"
            :key="i"
            class="flex items-start gap-1.5"
          >
            <AlertTriangle class="mt-0.5 h-3.5 w-3.5 shrink-0" />
            <span>{{ w }}</span>
          </div>
        </div>
      </div>
    </div>

    <!-- 4张核心摘要卡片 -->
    <div
      v-if="compareData"
      class="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4"
    >
      <div class="card border-emerald-200 bg-emerald-50/30 p-4">
        <div class="flex items-center justify-between">
          <span class="text-xs font-semibold text-emerald-700">归一化效率第 1 名</span>
          <Trophy class="h-4 w-4 text-emerald-600" />
        </div>
        <template v-if="compareData.highlights.bestNormalized">
          <div class="mt-1.5 text-base font-bold text-slate-900">
            {{ compareData.highlights.bestNormalized.displayName }}
          </div>
          <div class="mt-1 text-xl font-extrabold text-emerald-700">
            {{ compareData.highlights.bestNormalized.normalizedScore.toFixed(1) }} 分
            <span class="text-xs font-normal text-slate-500">
              （效率 {{ formatEfficiency(compareData.highlights.bestNormalized.topPrizeEfficiency) }}）
            </span>
          </div>
          <div class="mt-1 text-[11px] text-slate-500">
            最高奖 {{ formatMoneyWan(compareData.highlights.bestNormalized.topPrizeAmount) }} ·
            单注 {{ formatOneIn(compareData.highlights.bestNormalized.topPrizeOneInTickets) }}
          </div>
        </template>
      </div>

      <div class="card p-4">
        <div class="flex items-center justify-between">
          <span class="text-xs font-semibold text-slate-500">百万级头奖归一化第 1</span>
          <Scale class="h-4 w-4 text-sky-600" />
        </div>
        <template v-if="compareData.highlights.bestMillionPlusNormalized">
          <div class="mt-1.5 text-base font-bold text-slate-900">
            {{ compareData.highlights.bestMillionPlusNormalized.displayName }}
          </div>
          <div class="mt-1 text-xl font-extrabold text-sky-700">
            {{ compareData.highlights.bestMillionPlusNormalized.normalizedScore.toFixed(1) }} 分
            <span class="text-xs font-normal text-slate-500">
              （效率 {{ formatEfficiency(compareData.highlights.bestMillionPlusNormalized.topPrizeEfficiency) }}）
            </span>
          </div>
          <div class="mt-1 text-[11px] text-slate-500">
            最高奖 {{ formatMoneyWan(compareData.highlights.bestMillionPlusNormalized.topPrizeAmount) }} ·
            单注 {{ formatOneIn(compareData.highlights.bestMillionPlusNormalized.topPrizeOneInTickets) }}
          </div>
        </template>
        <div v-else class="mt-2 text-xs text-slate-400">当前筛选范围无百万级玩法</div>
      </div>

      <div class="card p-4">
        <div class="flex items-center justify-between">
          <span class="text-xs font-semibold text-slate-500">单注最高奖金</span>
          <Sparkles class="h-4 w-4 text-amber-500" />
        </div>
        <template v-if="compareData.highlights.highestTopPrize">
          <div class="mt-1.5 text-base font-bold text-slate-900">
            {{ compareData.highlights.highestTopPrize.displayName }}
          </div>
          <div class="mt-1 text-xl font-extrabold text-amber-600">
            {{ formatMoneyWan(compareData.highlights.highestTopPrize.topPrizeAmount) }}
          </div>
          <div class="mt-1 text-[11px] text-slate-500">
            单注 {{ formatOneIn(compareData.highlights.highestTopPrize.topPrizeOneInTickets) }} ·
            {{ budget }}元 {{ formatProbability(compareData.highlights.highestTopPrize.topPrizeBudgetHitProbability) }}
          </div>
        </template>
      </div>

      <div class="card p-4">
        <div class="flex items-center justify-between">
          <span class="text-xs font-semibold text-slate-500">最高头奖命中概率</span>
          <Target class="h-4 w-4 text-violet-600" />
        </div>
        <template v-if="compareData.highlights.highestTopPrizeProbability">
          <div class="mt-1.5 text-base font-bold text-slate-900">
            {{ compareData.highlights.highestTopPrizeProbability.displayName }}
          </div>
          <div class="mt-1 text-xl font-extrabold text-violet-700">
            {{ formatProbability(compareData.highlights.highestTopPrizeProbability.topPrizeBudgetHitProbability) }}
          </div>
          <div class="mt-1 text-[11px] text-slate-500">
            约 {{ formatOneIn(compareData.highlights.highestTopPrizeProbability.topPrizeOneInBudgets) }} ·
            头奖 {{ formatMoneyWan(compareData.highlights.highestTopPrizeProbability.topPrizeAmount) }}
          </div>
        </template>
      </div>
    </div>

    <!-- 核心对比主表 -->
    <div class="card">
      <div class="card-header">
        <div>
          <h2 class="card-title">
            各玩法最高奖金、对应概率与归一化对比
            <span class="ml-1.5 text-xs font-normal text-slate-500">
              （点击表头可切换排序，默认按归一化得分降序）
            </span>
          </h2>
        </div>
      </div>

      <div class="card-body">
        <AppLoading v-if="loadingCompare && !compareData" />
        <AppEmpty v-else-if="!compareData || sortedPlays.length === 0" text="当前筛选范围暂无玩法" />

        <div v-else class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>玩法</th>
                <th>单注 / 可买</th>
                <th
                  class="cursor-pointer whitespace-nowrap hover:text-emerald-700"
                  @click="toggleSort('topPrizeAmount')"
                >
                  <span class="inline-flex items-center gap-1">
                    各自最高奖金
                    <ArrowUpDown class="h-3 w-3" />
                  </span>
                </th>
                <th
                  class="cursor-pointer whitespace-nowrap hover:text-emerald-700"
                  @click="toggleSort('topPrizeSingleBetProbability')"
                >
                  <span class="inline-flex items-center gap-1">
                    单注头奖概率
                    <ArrowUpDown class="h-3 w-3" />
                  </span>
                </th>
                <th
                  class="cursor-pointer whitespace-nowrap hover:text-emerald-700"
                  @click="toggleSort('topPrizeBudgetHitProbability')"
                >
                  <span class="inline-flex items-center gap-1">
                    {{ budget }}元命中头奖
                    <ArrowUpDown class="h-3 w-3" />
                  </span>
                </th>
                <th
                  class="cursor-pointer whitespace-nowrap bg-emerald-50/70 text-emerald-800 hover:text-emerald-900"
                  @click="toggleSort('normalizedScore')"
                >
                  <span class="inline-flex items-center gap-1">
                    效率相对分
                    <ArrowUpDown class="h-3 w-3" />
                  </span>
                </th>
                <th
                  class="cursor-pointer whitespace-nowrap hover:text-emerald-700"
                  @click="toggleSort('meanTopPrizeEfficiency')"
                >
                  <span class="inline-flex items-center gap-1">
                    均值回报效率(主)
                    <ArrowUpDown class="h-3 w-3" />
                  </span>
                </th>
                <th
                  class="cursor-pointer whitespace-nowrap hover:text-emerald-700"
                  @click="toggleSort('medianTopPrizeEfficiency')"
                >
                  <span class="inline-flex items-center gap-1">
                    中位回报效率(辅)
                    <ArrowUpDown class="h-3 w-3" />
                  </span>
                </th>
                <th
                  class="cursor-pointer whitespace-nowrap hover:text-emerald-700"
                  @click="toggleSort('millionEquivalentExpectationIndex')"
                >
                  <span class="inline-flex items-center gap-1">
                    百万等价期望指数
                    <ArrowUpDown class="h-3 w-3" />
                  </span>
                </th>
                <th>样本期数</th>
                <th class="text-slate-400">总返奖率(辅助)</th>
              </tr>
            </thead>
            <tbody>
              <tr
                v-for="(row, idx) in sortedPlays"
                :key="row.playKey"
                :class="idx === 0 && sortField === 'normalizedScore' ? 'bg-emerald-50/30' : ''"
              >
                <td class="whitespace-nowrap">
                  <div class="flex items-center gap-2">
                    <span
                      class="inline-flex h-5 w-5 shrink-0 items-center justify-center rounded-full text-[11px] font-bold"
                      :class="
                        idx === 0
                          ? 'bg-emerald-600 text-white'
                          : 'bg-slate-100 text-slate-500'
                      "
                    >
                      {{ idx + 1 }}
                    </span>
                    <div>
                      <div class="font-semibold text-slate-900">
                        {{ row.displayName }}
                      </div>
                      <div class="text-[11px] text-slate-400">
                        {{ sourceShortLabel(row.source) }} · {{ row.topPrizeTierName }}
                      </div>
                    </div>
                  </div>
                </td>
                <td class="whitespace-nowrap text-xs">
                  <div class="font-medium text-slate-800">
                    {{ row.currency === "HKD" ? `约 ${row.betCost.toFixed(2)} 元` : `${row.betCost} 元` }}
                  </div>
                  <div class="text-slate-500">
                    {{ row.maxTicketsForBudget.toLocaleString() }} 注<span v-if="row.currency === 'HKD'" class="text-slate-400"> ({{ row.originalBetCost }} HKD)</span>
                  </div>
                </td>
                <td class="whitespace-nowrap text-xs">
                  <div class="font-bold text-slate-900">
                    {{ formatMoneyWan(row.topPrizeAmount) }}
                    <span
                      v-if="row.topPrizeIsFixed"
                      class="ml-1 rounded bg-slate-100 px-1 py-0.5 text-[10px] font-normal text-slate-500"
                    >
                      固定
                    </span>
                  </div>
                  <div v-if="row.currency === 'HKD'" class="text-[10px] text-slate-400">
                    原币 {{ formatMoneyWan(row.originalTopPrizeAmount, "HKD") }} · 无封顶
                  </div>
                  <div v-else class="text-[10px] text-slate-400">
                    中位 {{ formatMoneyWan(row.historicalMedianTopPrize) }} / 封顶 {{ formatMoneyWan(row.theoreticalCapTopPrize) }}
                  </div>
                </td>
                <td class="whitespace-nowrap text-xs">
                  <div class="font-medium text-slate-800">
                    {{ formatProbability(row.topPrizeSingleBetProbability) }}
                  </div>
                  <div class="text-[11px] text-slate-500">
                    {{ formatOneIn(row.topPrizeOneInTickets) }}
                  </div>
                </td>
                <td class="whitespace-nowrap text-xs">
                  <div class="font-semibold text-sky-700">
                    {{ formatProbability(row.topPrizeBudgetHitProbability) }}
                  </div>
                  <div class="text-[11px] text-slate-500">
                    {{ formatOneIn(row.topPrizeOneInBudgets) }}
                  </div>
                  <div
                    v-if="row.isExclusiveTopPrize"
                    class="text-[10px] text-slate-400"
                    title="唯一头奖玩法若同盘不重复选号，头奖事件互斥，精确概率 = min(1, N·p)"
                  >
                    不重复 {{ formatProbability(row.topPrizeDistinctBudgetProbability) }}
                  </div>
                </td>
                <td class="min-w-[125px] bg-emerald-50/40 text-xs">
                  <div class="flex items-center justify-between gap-2 font-bold text-emerald-700">
                    <span>{{ row.normalizedScore.toFixed(1) }}</span>
                    <span class="text-[10px] font-normal text-slate-400">/100</span>
                  </div>
                  <div class="mt-1 h-1.5 w-full overflow-hidden rounded-full bg-slate-200">
                    <div
                      class="h-full rounded-full bg-emerald-600 transition-all"
                      :style="{ width: `${Math.min(100, row.normalizedScore)}%` }"
                    />
                  </div>
                  <div class="mt-0.5 text-[10px] text-slate-400">
                    占总返奖 {{ (row.topPrizeShareOfReturn * 100).toFixed(0) }}%
                  </div>
                </td>
                <td class="whitespace-nowrap text-xs">
                  <div class="font-semibold text-slate-900">
                    {{ formatEfficiency(row.meanTopPrizeEfficiency) }}
                    <span class="ml-1 rounded bg-emerald-100 px-1 py-0.5 text-[10px] font-semibold text-emerald-800">
                      #{{ row.meanRank }}
                    </span>
                  </div>
                  <div class="text-[10px] text-slate-400">
                    均值 {{ formatMoneyWan(row.historicalMeanTopPrize) }}
                  </div>
                </td>
                <td class="whitespace-nowrap text-xs">
                  <div class="font-medium text-slate-700">
                    {{ formatEfficiency(row.medianTopPrizeEfficiency) }}
                    <span class="ml-1 rounded bg-slate-100 px-1 py-0.5 text-[10px] text-slate-600">
                      #{{ row.medianRank }}
                    </span>
                  </div>
                  <div class="text-[10px] text-slate-400">
                    中位 {{ formatMoneyWan(row.historicalMedianTopPrize) }}
                  </div>
                </td>
                <td class="whitespace-nowrap text-xs">
                  <div class="font-medium text-slate-800">
                    {{ row.millionEquivalentExpectationIndex.toExponential(2) }}
                  </div>
                  <div class="text-[10px] text-slate-400">
                    期望成本参考 {{ formatMoneyWan(row.expectedCostPerMillionTopPrize) }}
                  </div>
                </td>
                <td class="whitespace-nowrap text-xs text-slate-600">
                  <div>{{ row.sampleDraws }} 期</div>
                  <div class="text-[10px] text-slate-400">
                    开出 {{ row.validTopPrizeDraws }} / 轮空 {{ row.rolloverTopPrizeDraws }}
                  </div>
                </td>
                <td class="whitespace-nowrap text-xs text-slate-400">
                  {{ (row.theoreticalReturnRate * 100).toFixed(0) }}%
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </div>

    <!-- 双图表可视化 -->
    <div class="grid grid-cols-1 gap-4 lg:grid-cols-2">
      <div class="card">
        <div class="card-header">
          <h2 class="card-title">各玩法归一化头奖效率排行</h2>
          <span class="text-xs text-slate-400">第 1 名 = 100 分</span>
        </div>
        <div class="card-body">
          <div class="relative h-80 w-full">
            <canvas ref="scoreCanvasRef" />
          </div>
        </div>
      </div>

      <div class="card">
        <div class="card-header">
          <h2 class="card-title">最高奖金 vs 命中概率（双对数散点）</h2>
          <span class="text-xs text-slate-400">越靠右上代表性价比越高</span>
        </div>
        <div class="card-body">
          <div class="relative h-80 w-full">
            <canvas ref="scatterCanvasRef" />
          </div>
        </div>
      </div>
    </div>

    <!-- 历史实际派奖深度分析 -->
    <div class="card">
      <div class="card-header">
        <h2 class="card-title">历史实际派奖深度分析</h2>
        <div class="flex flex-wrap gap-1">
          <button
            v-for="name in LOTTERY_TABS"
            :key="name"
            type="button"
            class="rounded-lg px-2.5 py-1 text-xs font-medium transition-colors"
            :class="
              activeLotteryTab === name
                ? 'bg-emerald-600 text-white'
                : 'bg-slate-100 text-slate-600 hover:bg-slate-200'
            "
            @click="
              activeLotteryTab = name;
              fetchHistory();
            "
          >
            {{ name }}
          </button>
        </div>
      </div>

      <div class="card-body space-y-5">
        <AppLoading v-if="loadingHistory" />
        <AppEmpty
          v-else-if="!historyData || historyData.totalDraws === 0"
          :text="`暂无 ${activeLotteryTab} 历史数据，请先在下方触发采集同步`"
        />
        <template v-else>
          <div class="flex flex-wrap gap-4 text-xs text-slate-500">
            <span>样本期数：<strong class="text-slate-800">{{ historyData.totalDraws }}</strong></span>
            <span>含奖级期数：<strong class="text-slate-800">{{ historyData.drawsWithPrizegrades }}</strong></span>
            <span>币种：<strong class="text-slate-800">{{ historyData.currency === "HKD" ? "港币 (HKD)" : "人民币 (CNY)" }}</strong></span>
            <span>现行规则起点：<strong class="text-slate-800">{{ historyData.ruleEffectiveDate }}</strong></span>
            <span>范围：<strong class="text-slate-800">{{ historyData.earliestDate || "-" }} ~ {{ historyData.latestDate || "-" }}</strong></span>
          </div>

          <div class="table-wrap">
            <table class="data-table">
              <thead>
                <tr>
                  <th>奖级</th>
                  <th>单注精确概率</th>
                  <th>有效/轮空</th>
                  <th>最低</th>
                  <th>中位数</th>
                  <th>均值</th>
                  <th>最高</th>
                  <th>资金效率(中位)</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="t in historyData.tiers" :key="t.tierCode">
                  <td class="whitespace-nowrap font-medium text-slate-900">
                    {{ t.tierName }}
                    <span
                      v-if="t.isFixed"
                      class="ml-1 rounded bg-slate-100 px-1 py-0.5 text-[10px] text-slate-500"
                    >
                      固定
                    </span>
                  </td>
                  <td class="whitespace-nowrap text-xs">
                    <div class="font-medium text-slate-800">
                      {{ formatProbability(t.exactProbability) }}
                    </div>
                    <div class="text-[11px] text-slate-400">
                      {{ formatOneIn(t.oneInTickets) }}
                    </div>
                  </td>
                  <td class="whitespace-nowrap text-xs">
                    {{ t.validDraws }} / <span class="text-slate-400">{{ t.rolloverDraws }}</span>
                  </td>
                  <td class="whitespace-nowrap text-xs">{{ formatMoneyWan(t.minMoney, historyData.currency) }}</td>
                  <td class="whitespace-nowrap text-xs font-semibold text-emerald-700">
                    {{ formatMoneyWan(t.medianMoney, historyData.currency) }}
                  </td>
                  <td class="whitespace-nowrap text-xs">{{ formatMoneyWan(t.meanMoney, historyData.currency) }}</td>
                  <td class="whitespace-nowrap text-xs">{{ formatMoneyWan(t.maxMoney, historyData.currency) }}</td>
                  <td class="whitespace-nowrap text-xs font-semibold text-sky-700">
                    {{ formatEfficiency(t.tierEfficiency) }}
                  </td>
                </tr>
              </tbody>
            </table>
          </div>

          <div class="grid grid-cols-1 gap-4 lg:grid-cols-2">
            <div>
              <h3 class="mb-2 text-xs font-semibold text-slate-600">
                近期头奖单注金额走势（近120期）
              </h3>
              <div class="relative h-64 w-full">
                <canvas ref="trendCanvasRef" />
              </div>
            </div>
            <div>
              <h3 class="mb-2 text-xs font-semibold text-slate-600">
                历史头奖金额区间分布
              </h3>
              <div class="relative h-64 w-full">
                <canvas ref="distCanvasRef" />
              </div>
            </div>
          </div>
        </template>
      </div>
    </div>

    <!-- 数据采集与积累状态 -->
    <div class="card">
      <div class="card-header">
        <div class="flex items-center gap-2">
          <Database class="h-4 w-4 text-emerald-600" />
          <h2 class="card-title">数据采集与历史积累状态</h2>
          <span v-if="dataStatus" class="text-xs text-slate-500">
            总计 {{ dataStatus.totalDraws.toLocaleString() }} 期（含奖级
            {{ dataStatus.totalDrawsWithPrizegrades.toLocaleString() }} 期）
          </span>
        </div>
        <div class="flex flex-wrap gap-2">
          <button
            v-permission="['DFApp.Lottery.Create']"
            type="button"
            class="btn btn-primary btn-sm"
            :disabled="syncing"
            @click="handleSync(false)"
          >
            <RefreshCw class="h-3.5 w-3.5" :class="{ 'animate-spin': syncing }" />
            {{ syncing ? "同步中..." : "增量同步最新" }}
          </button>
          <button
            v-permission="['DFApp.Lottery.Create']"
            type="button"
            class="btn btn-secondary btn-sm"
            :disabled="syncing"
            @click="handleSync(true)"
          >
            补齐历史数据
          </button>
        </div>
      </div>

      <div class="card-body space-y-4">
        <AppLoading v-if="loadingStatus && !dataStatus" />
        <template v-else-if="dataStatus">
          <div class="table-wrap">
            <table class="data-table">
              <thead>
                <tr>
                  <th>彩种</th>
                  <th>数据源</th>
                  <th>总期数</th>
                  <th>现行规则期数</th>
                  <th>奖级覆盖率</th>
                  <th>历史起点 / 现行规则</th>
                  <th>最早开奖</th>
                  <th>最新开奖</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="g in dataStatus.games" :key="g.lotteryName">
                  <td class="font-medium text-slate-900">{{ g.lotteryName }}</td>
                  <td class="text-xs">
                    <AppBadge :variant="g.source === 'CWL' ? 'info' : g.source === 'HKJC' ? 'warning' : 'success'">
                      {{ sourceLabel(g.source) }}
                    </AppBadge>
                  </td>
                  <td class="text-xs">{{ g.totalDraws.toLocaleString() }}</td>
                  <td class="text-xs">{{ g.currentRuleDraws.toLocaleString() }}</td>
                  <td class="text-xs">
                    <span
                      :class="
                        g.prizeCoverageRate >= 95
                          ? 'font-medium text-emerald-700'
                          : 'font-medium text-amber-600'
                      "
                    >
                      {{ g.prizeCoverageRate }}%
                    </span>
                    <span class="text-slate-400">
                      ({{ g.drawsWithPrizegrades }}/{{ g.totalDraws }})
                    </span>
                  </td>
                  <td class="whitespace-nowrap text-xs text-slate-500">
                    <div>采：{{ g.historyStartDate }}</div>
                    <div>规：{{ g.ruleEffectiveDate }}</div>
                  </td>
                  <td class="whitespace-nowrap text-xs text-slate-500">
                    {{ g.earliestCode ? `${g.earliestCode} (${g.earliestDate})` : "-" }}
                  </td>
                  <td class="whitespace-nowrap text-xs text-slate-700">
                    {{ g.latestCode ? `${g.latestCode} (${g.latestDate})` : "-" }}
                  </td>
                </tr>
              </tbody>
            </table>
          </div>

          <div v-if="dataStatus.recentLogs.length > 0">
            <h3 class="mb-2 text-xs font-semibold text-slate-600">最近采集日志</h3>
            <div class="table-wrap">
              <table class="data-table">
                <thead>
                  <tr>
                    <th>时间</th>
                    <th>彩种</th>
                    <th>触发</th>
                    <th>状态</th>
                    <th>抓取/新增/补奖</th>
                    <th>最新期号</th>
                    <th>耗时</th>
                    <th>备注</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="log in dataStatus.recentLogs" :key="log.id">
                    <td class="whitespace-nowrap text-xs text-slate-500">
                      {{ formatDateTime(log.creationTime) }}
                    </td>
                    <td class="whitespace-nowrap text-xs font-medium">
                      {{ log.lotteryName }}
                    </td>
                    <td class="text-xs text-slate-500">
                      {{ log.triggerType === "Scheduled" ? "定时" : "手动" }}
                    </td>
                    <td>
                      <AppBadge :variant="syncStatusVariant(log.status)">
                        {{ log.status }}
                      </AppBadge>
                    </td>
                    <td class="whitespace-nowrap text-xs">
                      {{ log.fetchedCount }} / {{ log.insertedCount }} / {{ log.prizeUpdatedCount }}
                    </td>
                    <td class="text-xs">{{ log.latestCode || "-" }}</td>
                    <td class="whitespace-nowrap text-xs text-slate-500">
                      {{ log.durationMs }} ms
                    </td>
                    <td class="max-w-xs truncate text-xs text-rose-600">
                      {{ log.errorMessage || "-" }}
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
          </div>
        </template>
      </div>
    </div>
  </div>
</template>

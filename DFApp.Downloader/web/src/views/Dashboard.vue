<script setup lang="ts">
import { ref, onMounted, onUnmounted, nextTick } from 'vue'
import {
  downloadApi,
  type GlobalStatus,
  type SpeedHistory,
  type SpeedHistoryRange,
  type HostRouteStatus,
} from '../api/downloader'
import { ElMessage } from 'element-plus'
import * as echarts from 'echarts'

const status = ref<GlobalStatus>({
  isConnected: false,
  activeDownloads: 0,
  pending: 0,
  downloading: 0,
  completed: 0,
  failed: 0,
  totalSpeedBytesPerSecond: 0,
  lastError: null,
  totalDownloadedBytes: 0,
  videoCount: 0,
  routes: [],
})
const reconnecting = ref(false)
const switchingHost = ref<string | null>(null)
let timer: ReturnType<typeof setInterval> | null = null

const speedRange = ref<SpeedHistoryRange>('24h')
const chartLoading = ref(false)
const speedChartEl = ref<HTMLElement | null>(null)
let chartInstance: echarts.ECharts | null = null
let resizeObserver: ResizeObserver | null = null
let speedTimer: ReturnType<typeof setInterval> | null = null

const speedRangeOptions: { label: string; shortLabel: string; value: SpeedHistoryRange }[] = [
  { label: '1小时', shortLabel: '1时', value: '1h' },
  { label: '6小时', shortLabel: '6时', value: '6h' },
  { label: '24小时', shortLabel: '24时', value: '24h' },
  { label: '7天', shortLabel: '7天', value: '7d' },
  { label: '30天', shortLabel: '30天', value: '30d' },
]

const formatSpeed = (bytesPerSec: number) => {
  if (!bytesPerSec || bytesPerSec <= 0) return '0 B/s'
  if (bytesPerSec < 1024) return bytesPerSec.toFixed(0) + ' B/s'
  if (bytesPerSec < 1024 * 1024) return (bytesPerSec / 1024).toFixed(1) + ' KB/s'
  if (bytesPerSec < 1024 * 1024 * 1024) return (bytesPerSec / 1024 / 1024).toFixed(2) + ' MB/s'
  return (bytesPerSec / 1024 / 1024 / 1024).toFixed(2) + ' GB/s'
}

const formatBytes = (bytes: number) => {
  if (!bytes || bytes <= 0) return '0 B'
  const k = 1024
  const sizes = ['B', 'KB', 'MB', 'GB', 'TB']
  const i = Math.min(Math.floor(Math.log(bytes) / Math.log(k)), sizes.length - 1)
  return parseFloat((bytes / Math.pow(k, i)).toFixed(2)) + ' ' + sizes[i]
}

const formatShortTime = (iso?: string | null) => {
  if (!iso) return ''
  const d = new Date(iso)
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${pad(d.getMonth() + 1)}-${pad(d.getDate())} ${pad(d.getHours())}:${pad(d.getMinutes())}`
}

const formatClockTime = (iso?: string | null) => {
  if (!iso) return ''
  const d = new Date(iso)
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${pad(d.getHours())}:${pad(d.getMinutes())}`
}

const fetchStatus = async () => {
  try {
    const { data } = await downloadApi.getStatus()
    status.value = data
  } catch {
    // 静默处理
  }
}

const handleReconnect = async () => {
  reconnecting.value = true
  try {
    const { data } = await downloadApi.reconnect()
    status.value.isConnected = data.isConnected
    status.value.lastError = data.lastError
    if (data.isConnected) {
      ElMessage.success('已连接 DFApp 后端')
    } else {
      ElMessage.warning(data.lastError || '连接失败')
    }
  } catch {
    ElMessage.error('重连请求失败')
  } finally {
    reconnecting.value = false
  }
}

const handleSwitchRoute = async (route: HostRouteStatus) => {
  switchingHost.value = route.host
  try {
    const next = route.activeRoute === 'Direct' ? 'Cdn' : 'Direct'
    await downloadApi.switchRoute(route.host, next)
    ElMessage.success(`${route.host} 已切换为${next === 'Direct' ? '直连源站' : 'Cloudflare'}`)
    await fetchStatus()
  } catch {
    ElMessage.error('切换线路失败')
  } finally {
    switchingHost.value = null
  }
}

const selectSpeedRange = (range: SpeedHistoryRange) => {
  if (speedRange.value === range) return
  speedRange.value = range
  fetchSpeedHistory()
}

const fetchSpeedHistory = async () => {
  chartLoading.value = true
  try {
    const { data } = await downloadApi.getSpeedHistory(speedRange.value)
    renderSpeedChart(data)
  } catch {
    // 静默处理
  } finally {
    chartLoading.value = false
  }
}

const renderSpeedChart = (history: SpeedHistory) => {
  if (!speedChartEl.value) return
  if (!chartInstance) {
    chartInstance = echarts.init(speedChartEl.value)
  }

  const pad = (n: number) => String(n).padStart(2, '0')
  const withDate = history.bucketSeconds > 900
  const labels = history.items.map((p) => {
    const d = new Date(p.time)
    const hm = `${pad(d.getHours())}:${pad(d.getMinutes())}`
    return withDate ? `${pad(d.getMonth() + 1)}-${pad(d.getDate())} ${hm}` : hm
  })

  chartInstance.setOption({
    grid: { left: 8, right: 12, top: 36, bottom: 8, containLabel: true },
    tooltip: {
      trigger: 'axis',
      backgroundColor: 'rgba(15, 23, 42, 0.92)',
      borderWidth: 0,
      textStyle: { color: '#fff', fontSize: 12 },
      formatter: (params: unknown) => {
        const list = Array.isArray(params) ? params : [params]
        const idx = (list[0] as { dataIndex: number }).dataIndex
        const point = history.items[idx]
        if (!point) return ''
        return `${labels[idx]}<br/>平均：${formatSpeed(point.avgSpeed)}<br/>峰值：${formatSpeed(point.maxSpeed)}`
      },
    },
    legend: {
      data: ['平均速度', '峰值速度'],
      top: 0,
      right: 0,
      icon: 'roundRect',
      itemWidth: 12,
      itemHeight: 4,
      textStyle: { color: '#64748b', fontSize: 12 },
    },
    xAxis: {
      type: 'category',
      boundaryGap: false,
      data: labels,
      axisLine: { lineStyle: { color: '#e2e8f0' } },
      axisLabel: { color: '#94a3b8', fontSize: 11, hideOverlap: true },
      axisTick: { show: false },
    },
    yAxis: {
      type: 'value',
      axisLabel: {
        color: '#94a3b8',
        fontSize: 11,
        formatter: (v: number) => formatSpeed(v),
      },
      splitLine: { lineStyle: { type: 'dashed', color: '#e2e8f0' } },
    },
    series: [
      {
        name: '平均速度',
        type: 'line',
        smooth: true,
        symbol: 'none',
        data: history.items.map((p) => p.avgSpeed),
        itemStyle: { color: '#2563eb' },
        lineStyle: { width: 2.5, color: '#2563eb' },
        areaStyle: {
          color: new echarts.graphic.LinearGradient(0, 0, 0, 1, [
            { offset: 0, color: 'rgba(37, 99, 235, 0.24)' },
            { offset: 1, color: 'rgba(37, 99, 235, 0.01)' },
          ]),
        },
      },
      {
        name: '峰值速度',
        type: 'line',
        smooth: true,
        symbol: 'none',
        data: history.items.map((p) => p.maxSpeed),
        itemStyle: { color: '#f59e0b' },
        lineStyle: { width: 1.5, type: 'dashed', color: '#f59e0b' },
      },
    ],
  })
}

const handleResize = () => chartInstance?.resize()

onMounted(async () => {
  fetchStatus()
  timer = setInterval(fetchStatus, 3000)

  await nextTick()
  if (speedChartEl.value && typeof ResizeObserver !== 'undefined') {
    resizeObserver = new ResizeObserver(() => chartInstance?.resize())
    resizeObserver.observe(speedChartEl.value)
  }
  fetchSpeedHistory()
  speedTimer = setInterval(fetchSpeedHistory, 60000)
  window.addEventListener('resize', handleResize)
})

onUnmounted(() => {
  if (timer) clearInterval(timer)
  if (speedTimer) clearInterval(speedTimer)
  window.removeEventListener('resize', handleResize)
  resizeObserver?.disconnect()
  resizeObserver = null
  chartInstance?.dispose()
  chartInstance = null
})
</script>

<template>
  <div class="page-shell">
    <div class="page-header desktop-only-header">
      <div>
        <h2 class="page-title">仪表盘</h2>
        <p class="page-subtitle">实时下载速度、任务统计与双路网络状态</p>
      </div>
    </div>

    <!-- Hero 实时总览卡片 -->
    <section class="hero-card">
      <div class="hero-main">
        <div class="hero-badge-row">
          <span class="conn-pill" :class="status.isConnected ? 'online' : 'offline'">
            <span class="pulse-dot"></span>
            {{ status.isConnected ? 'DFApp 已连接' : 'DFApp 未连接' }}
          </span>
          <span class="active-chip tabular-nums">
            活跃 {{ status.activeDownloads }} 个
          </span>
          <span v-if="status.isQuietHours" class="quiet-chip tabular-nums">
            静默中（{{ status.quietHoursWindow }}）· 仅排队
          </span>
        </div>

        <div class="hero-speed-block">
          <div class="hero-speed-label">当前总下载速度</div>
          <div class="hero-speed-value tabular-nums">
            {{ formatSpeed(status.totalSpeedBytesPerSecond) }}
          </div>
        </div>
      </div>

      <div class="hero-actions">
        <button
          type="button"
          class="hero-btn"
          :disabled="reconnecting"
          @click="handleReconnect"
        >
          <el-icon :class="{ 'is-loading': reconnecting }"><Refresh /></el-icon>
          <span>{{ reconnecting ? '重连中...' : '重新连接' }}</span>
        </button>
      </div>

      <el-alert
        v-if="!status.isConnected && status.lastError"
        :title="status.lastError"
        type="error"
        :closable="false"
        show-icon
        class="hero-alert"
      />
    </section>

    <!-- 下载线路状态卡片（方案 2：直连源站 ↔ Cloudflare 自动切换） -->
    <section v-if="status.routes && status.routes.length > 0" class="surface-card route-card">
      <div class="section-head">
        <div class="section-title-wrap">
          <span class="section-icon blue"><el-icon><Connection /></el-icon></span>
          <div>
            <div class="section-title">下载线路状态</div>
            <div class="section-sub">直连源站与 Cloudflare 自动切换（均不经 ia 代理）</div>
          </div>
        </div>
      </div>

      <div class="route-list">
        <div v-for="r in status.routes" :key="r.host" class="route-item">
          <div class="route-info">
            <div class="route-host-row">
              <span class="route-host">{{ r.host }}</span>
              <span v-if="r.mode === 'Parallel'" class="route-badge parallel">
                双线并行
              </span>
              <span v-else class="route-badge" :class="r.activeRoute === 'Direct' ? 'direct' : 'cdn'">
                {{ r.activeRoute === 'Direct' ? '直连源站' : 'Cloudflare' }}
              </span>
            </div>
            <div class="route-meta tabular-nums">
              源站 {{ r.directIp }}
              <span v-if="r.mode === 'Parallel'">
                · 活跃 直连{{ r.activeDirect ?? 0 }} / CF{{ r.activeCdn ?? 0 }}
              </span>
              <span v-if="r.directCooldownUntilUtc">
                · 直连冷却至 {{ formatClockTime(r.directCooldownUntilUtc) }}
              </span>
              <span v-if="r.cdnCooldownUntilUtc">
                · CF冷却至 {{ formatClockTime(r.cdnCooldownUntilUtc) }}
              </span>
              <span v-if="r.directFailures > 0 || r.cdnFailures > 0">
                · 异常 直连{{ r.directFailures }} / CF{{ r.cdnFailures }}
              </span>
              <span v-if="r.lastSwitchedAtUtc">
                · 切换 {{ formatShortTime(r.lastSwitchedAtUtc) }}
              </span>
            </div>
            <div v-if="r.lastReason" class="route-reason">{{ r.lastReason }}</div>
          </div>

          <el-button
            v-if="r.mode !== 'Parallel'"
            size="small"
            plain
            round
            :loading="switchingHost === r.host"
            @click="handleSwitchRoute(r)"
          >
            切到{{ r.activeRoute === 'Direct' ? 'CF' : '直连' }}
          </el-button>
        </div>
      </div>
    </section>

    <!-- KPI 宫格：移动端严格 2 列，桌面端 3 列 / 6 列自适应 -->
    <section class="kpi-grid">
      <div class="surface-card kpi-card">
        <div class="kpi-top">
          <span class="kpi-label">下载中</span>
          <span class="kpi-icon blue"><el-icon><Download /></el-icon></span>
        </div>
        <div class="kpi-value primary tabular-nums">{{ status.downloading }}</div>
      </div>

      <div class="surface-card kpi-card">
        <div class="kpi-top">
          <span class="kpi-label">等待队列</span>
          <span class="kpi-icon amber"><el-icon><Clock /></el-icon></span>
        </div>
        <div class="kpi-value tabular-nums">{{ status.pending }}</div>
      </div>

      <div class="surface-card kpi-card">
        <div class="kpi-top">
          <span class="kpi-label">已完成</span>
          <span class="kpi-icon green"><el-icon><CircleCheck /></el-icon></span>
        </div>
        <div class="kpi-value success tabular-nums">{{ status.completed }}</div>
      </div>

      <div class="surface-card kpi-card">
        <div class="kpi-top">
          <span class="kpi-label">失败</span>
          <span class="kpi-icon red"><el-icon><CircleClose /></el-icon></span>
        </div>
        <div class="kpi-value tabular-nums" :class="{ danger: status.failed > 0 }">{{ status.failed }}</div>
      </div>

      <div class="surface-card kpi-card">
        <div class="kpi-top">
          <span class="kpi-label">累计下载</span>
          <span class="kpi-icon slate"><el-icon><Coin /></el-icon></span>
        </div>
        <div class="kpi-value md tabular-nums">{{ formatBytes(status.totalDownloadedBytes) }}</div>
      </div>

      <div class="surface-card kpi-card">
        <div class="kpi-top">
          <span class="kpi-label">已存视频</span>
          <span class="kpi-icon violet"><el-icon><VideoCamera /></el-icon></span>
        </div>
        <div class="kpi-value md tabular-nums">{{ status.videoCount }} <span class="kpi-unit">个</span></div>
      </div>
    </section>

    <!-- 速度趋势图 -->
    <section class="surface-card chart-card" v-loading="chartLoading">
      <div class="chart-head">
        <div class="section-title-wrap">
          <span class="section-icon blue"><el-icon><TrendCharts /></el-icon></span>
          <div class="section-title">速度趋势</div>
        </div>

        <div class="range-segmented">
          <button
            v-for="opt in speedRangeOptions"
            :key="opt.value"
            type="button"
            class="range-btn"
            :class="{ active: speedRange === opt.value }"
            @click="selectSpeedRange(opt.value)"
          >
            <span class="label-full">{{ opt.label }}</span>
            <span class="label-short">{{ opt.shortLabel }}</span>
          </button>
        </div>
      </div>
      <div ref="speedChartEl" class="chart-canvas"></div>
    </section>
  </div>
</template>

<style scoped>
.hero-card {
  position: relative;
  border-radius: 22px;
  padding: 22px 24px;
  background: linear-gradient(135deg, #1d4ed8 0%, #2563eb 52%, #0ea5e9 100%);
  color: #fff;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  box-shadow: 0 14px 32px rgba(37, 99, 235, 0.24);
  overflow: hidden;
}

.hero-card::after {
  content: '';
  position: absolute;
  width: 240px;
  height: 240px;
  right: -60px;
  top: -80px;
  border-radius: 50%;
  background: rgba(255, 255, 255, 0.12);
  pointer-events: none;
}

.hero-main {
  position: relative;
  z-index: 1;
  display: flex;
  flex-direction: column;
  gap: 12px;
}

.hero-badge-row {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}

.conn-pill {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 4px 10px;
  border-radius: 999px;
  font-size: 12px;
  font-weight: 600;
  background: rgba(255, 255, 255, 0.18);
  backdrop-filter: blur(8px);
}

.pulse-dot {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: #34d399;
  box-shadow: 0 0 0 3px rgba(52, 211, 153, 0.28);
}

.conn-pill.offline .pulse-dot {
  background: #f87171;
  box-shadow: 0 0 0 3px rgba(248, 113, 113, 0.3);
}

.active-chip {
  font-size: 12px;
  font-weight: 500;
  padding: 4px 10px;
  border-radius: 999px;
  background: rgba(15, 23, 42, 0.18);
}

.hero-speed-label {
  font-size: 12.5px;
  color: rgba(255, 255, 255, 0.8);
}

.hero-speed-value {
  font-size: 36px;
  font-weight: 800;
  letter-spacing: -0.03em;
  line-height: 1.1;
  margin-top: 2px;
}

.hero-actions {
  position: relative;
  z-index: 1;
}

.hero-btn {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  height: 40px;
  padding: 0 16px;
  border-radius: 999px;
  border: 1px solid rgba(255, 255, 255, 0.34);
  background: rgba(255, 255, 255, 0.16);
  color: #fff;
  font-size: 13.5px;
  font-weight: 600;
  cursor: pointer;
  backdrop-filter: blur(8px);
  transition: background 0.16s ease;
}

.hero-btn:hover:not(:disabled) {
  background: rgba(255, 255, 255, 0.25);
}

.hero-alert {
  width: 100%;
  position: relative;
  z-index: 1;
}

/* 分区标题 */
.route-card,
.chart-card {
  padding: 18px 20px;
}

.section-head,
.chart-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  flex-wrap: wrap;
  margin-bottom: 14px;
}

.section-title-wrap {
  display: flex;
  align-items: center;
  gap: 10px;
}

.section-icon,
.kpi-icon {
  width: 32px;
  height: 32px;
  border-radius: 10px;
  display: grid;
  place-items: center;
  flex-shrink: 0;
}

.section-icon.blue,
.kpi-icon.blue {
  background: #eff6ff;
  color: #2563eb;
}

.kpi-icon.green {
  background: #ecfdf5;
  color: #10b981;
}

.kpi-icon.amber {
  background: #fffbeb;
  color: #f59e0b;
}

.kpi-icon.red {
  background: #fef2f2;
  color: #ef4444;
}

.kpi-icon.slate {
  background: #f1f5f9;
  color: #475569;
}

.kpi-icon.violet {
  background: #f5f3ff;
  color: #7c3aed;
}

.section-title {
  font-size: 15px;
  font-weight: 700;
  color: var(--text-primary);
}

.section-sub {
  font-size: 12px;
  color: var(--text-muted);
  margin-top: 1px;
}

/* 线路卡片 */
.route-list {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(300px, 1fr));
  gap: 10px;
}

.route-item {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 12px 14px;
  border-radius: 14px;
  background: var(--bg-surface-muted);
  border: 1px solid var(--border-soft);
}

.route-info {
  min-width: 0;
}

.route-host-row {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}

.route-host {
  font-size: 13.5px;
  font-weight: 600;
  color: var(--text-primary);
  font-family: var(--font-mono);
}

.route-badge {
  font-size: 11px;
  font-weight: 600;
  padding: 2px 8px;
  border-radius: 999px;
}

.route-badge.direct {
  background: #dcfce7;
  color: #15803d;
}

.route-badge.cdn {
  background: #fef3c7;
  color: #b45309;
}

.route-badge.parallel {
  background: #dbeafe;
  color: #1d4ed8;
}

.quiet-chip {
  font-size: 12px;
  font-weight: 600;
  padding: 4px 10px;
  border-radius: 999px;
  background: rgba(254, 243, 199, 0.24);
  color: #fef3c7;
  border: 1px solid rgba(254, 243, 199, 0.45);
}

.route-meta {
  font-size: 12px;
  color: var(--text-muted);
  margin-top: 4px;
}

.route-reason {
  font-size: 11.5px;
  color: var(--text-secondary);
  margin-top: 2px;
  word-break: break-word;
}

/* KPI 宫格 */
.kpi-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 14px;
}

.kpi-card {
  padding: 16px 18px;
  display: flex;
  flex-direction: column;
  gap: 10px;
}

.kpi-top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}

.kpi-label {
  font-size: 13px;
  font-weight: 500;
  color: var(--text-secondary);
}

.kpi-value {
  font-size: 30px;
  font-weight: 800;
  letter-spacing: -0.025em;
  color: var(--text-primary);
  line-height: 1.1;
}

.kpi-value.md {
  font-size: 24px;
}

.kpi-value.primary {
  color: var(--accent);
}

.kpi-value.success {
  color: var(--success);
}

.kpi-value.danger {
  color: var(--danger);
}

.kpi-unit {
  font-size: 14px;
  font-weight: 500;
  color: var(--text-muted);
}

/* 时间范围分段器 */
.range-segmented {
  display: inline-flex;
  padding: 3px;
  border-radius: 12px;
  background: #f1f5f9;
  gap: 2px;
}

.range-btn {
  border: none;
  background: transparent;
  padding: 6px 11px;
  border-radius: 9px;
  font-size: 12.5px;
  font-weight: 500;
  color: var(--text-secondary);
  cursor: pointer;
  transition: all 0.15s ease;
  white-space: nowrap;
}

.range-btn.active {
  background: #fff;
  color: var(--accent);
  font-weight: 600;
  box-shadow: 0 1px 4px rgba(15, 23, 42, 0.08);
}

.label-short {
  display: none;
}

.chart-canvas {
  width: 100%;
  height: 310px;
}

@media (max-width: 899px) {
  .desktop-only-header {
    display: none;
  }

  .hero-card {
    padding: 18px 18px;
    border-radius: 20px;
    gap: 14px;
  }

  .hero-speed-value {
    font-size: 32px;
  }

  .hero-actions {
    width: 100%;
  }

  .hero-btn {
    width: 100%;
    justify-content: center;
  }

  .route-card,
  .chart-card {
    padding: 14px 14px;
  }

  .route-list {
    grid-template-columns: 1fr;
  }

  .route-item {
    padding: 11px 12px;
  }

  .kpi-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 10px;
  }

  .kpi-card {
    padding: 13px 14px;
    gap: 8px;
  }

  .kpi-icon {
    width: 28px;
    height: 28px;
    border-radius: 8px;
  }

  .kpi-value {
    font-size: 25px;
  }

  .kpi-value.md {
    font-size: 20px;
  }

  .range-segmented {
    width: 100%;
    display: grid;
    grid-template-columns: repeat(5, 1fr);
  }

  .range-btn {
    padding: 7px 4px;
    font-size: 12px;
    text-align: center;
  }

  .label-full {
    display: none;
  }

  .label-short {
    display: inline;
  }

  .chart-canvas {
    height: 230px;
  }
}
</style>

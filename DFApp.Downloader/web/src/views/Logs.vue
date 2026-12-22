<script setup lang="ts">
import { ref, computed, onMounted, onUnmounted, watch } from 'vue'
import { downloadApi, type LogFileInfo, type LogContent, type LogOrder } from '../api/downloader'
import { ElMessage } from 'element-plus'

const files = ref<LogFileInfo[]>([])
const currentFile = ref<string>('')
const content = ref<LogContent | null>(null)
const lines = ref(800)
const order = ref<LogOrder>('tail')
const autoRefresh = ref(true)
const loading = ref(false)

let timer: ReturnType<typeof setInterval> | null = null

const fetchFiles = async () => {
  try {
    const { data } = await downloadApi.getLogList()
    files.value = data.items
    if (!currentFile.value && files.value.length > 0) {
      currentFile.value = files.value[0].fileName
      await fetchContent()
    }
  } catch {
    ElMessage.error('获取日志列表失败')
  }
}

const fetchContent = async (silent = false) => {
  if (!currentFile.value) return
  if (!silent) loading.value = true
  try {
    const { data } = await downloadApi.getLogContent(currentFile.value, lines.value, order.value)
    content.value = data
  } catch {
    if (!silent) ElMessage.error('读取日志内容失败')
  } finally {
    if (!silent) loading.value = false
  }
}

const handleSelect = (fileName: string) => {
  currentFile.value = fileName
  fetchContent()
}

const handleRefresh = async () => {
  await fetchFiles()
  await fetchContent()
}

const colorizedHtml = computed(() => {
  if (!content.value) return ''
  return content.value.content
    .split('\n')
    .reverse()
    .map((line) => {
      const escaped = line
        .replace(/&/g, '&amp;')
        .replace(/</g, '&lt;')
        .replace(/>/g, '&gt;')
      const m = escaped.match(/\[\d{2}:\d{2}:\d{2}\s+(INF|WRN|ERR|FTL|DBG|VRB)\]/)
      if (!m) return escaped
      const level = m[1]
      const cls =
        level === 'ERR' || level === 'FTL'
          ? 'log-err'
          : level === 'WRN'
            ? 'log-warn'
            : level === 'INF'
              ? 'log-info'
              : 'log-default'
      return `<span class="${cls}">${escaped}</span>`
    })
    .join('\n')
})

const formatSize = (bytes: number) => {
  if (bytes < 1024) return bytes + ' B'
  if (bytes < 1024 * 1024) return (bytes / 1024).toFixed(1) + ' KB'
  return (bytes / 1024 / 1024).toFixed(2) + ' MB'
}

const startTimer = () => {
  stopTimer()
  timer = setInterval(() => fetchContent(true), 5000)
}

const stopTimer = () => {
  if (timer) {
    clearInterval(timer)
    timer = null
  }
}

watch([lines, order], () => {
  fetchContent()
})

watch(order, (val) => {
  if (val !== 'tail') {
    autoRefresh.value = false
    stopTimer()
  }
})

watch(autoRefresh, (val) => {
  if (val && order.value === 'tail') {
    startTimer()
  } else {
    stopTimer()
  }
})

onMounted(() => {
  fetchFiles()
  if (autoRefresh.value && order.value === 'tail') {
    startTimer()
  }
})

onUnmounted(() => {
  stopTimer()
})
</script>

<template>
  <div class="page-shell">
    <div class="page-header desktop-only-header">
      <div>
        <h2 class="page-title">运行日志</h2>
        <p class="page-subtitle">实时查看下载器运行状态与线路切换记录</p>
      </div>
    </div>

    <div class="logs-layout">
      <!-- 桌面端左侧文件列表 -->
      <aside class="surface-card desktop-file-panel">
        <div class="panel-head">
          <span>日志文件</span>
          <el-button size="small" circle @click="handleRefresh">
            <el-icon><Refresh /></el-icon>
          </el-button>
        </div>
        <div class="file-list">
          <button
            v-for="f in files"
            :key="f.fileName"
            type="button"
            class="log-file-item"
            :class="{ active: f.fileName === currentFile }"
            @click="handleSelect(f.fileName)"
          >
            <div class="file-name">{{ f.fileName }}</div>
            <div class="file-meta tabular-nums">{{ formatSize(f.sizeBytes) }} · {{ f.lastWriteTime }}</div>
          </button>
          <el-empty v-if="files.length === 0" description="暂无日志" :image-size="56" />
        </div>
      </aside>

      <!-- 移动端顶部文件选择 -->
      <div class="surface-card mobile-file-picker">
        <el-select v-model="currentFile" placeholder="选择日志文件" style="flex: 1" @change="fetchContent()">
          <el-option
            v-for="f in files"
            :key="f.fileName"
            :label="`${f.fileName} (${formatSize(f.sizeBytes)})`"
            :value="f.fileName"
          />
        </el-select>
        <el-button circle @click="handleRefresh">
          <el-icon><Refresh /></el-icon>
        </el-button>
      </div>

      <!-- 日志正文 -->
      <section class="surface-card log-viewer-card" v-loading="loading">
        <div class="viewer-head">
          <div class="viewer-file">{{ currentFile || '请选择日志文件' }}</div>

          <div class="viewer-controls">
            <el-radio-group v-model="order" size="small">
              <el-radio-button value="tail">末尾</el-radio-button>
              <el-radio-button value="head">开头</el-radio-button>
            </el-radio-group>

            <el-select v-model="lines" size="small" style="width: 96px">
              <el-option :value="200" label="200 行" />
              <el-option :value="500" label="500 行" />
              <el-option :value="800" label="800 行" />
              <el-option :value="1000" label="1000 行" />
              <el-option :value="2000" label="2000 行" />
            </el-select>

            <label class="auto-refresh-toggle">
              <span>自动</span>
              <el-switch v-model="autoRefresh" size="small" />
            </label>
          </div>
        </div>

        <div v-if="content" class="log-meta tabular-nums">
          共 {{ content.totalLines }} 行，显示 {{ content.returnedLines }} 行（{{ content.order === 'tail' ? '末尾' : '开头' }}）· 最新在前
        </div>

        <pre v-if="content" class="log-content" v-html="colorizedHtml"></pre>
        <el-empty v-else description="请选择日志文件" :image-size="72" />
      </section>
    </div>
  </div>
</template>

<style scoped>
.logs-layout {
  display: grid;
  grid-template-columns: 270px minmax(0, 1fr);
  gap: 16px;
  align-items: start;
}

.desktop-file-panel {
  padding: 14px;
}

.mobile-file-picker {
  display: none;
}

.panel-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  font-size: 14px;
  font-weight: 600;
  margin-bottom: 10px;
}

.file-list {
  display: flex;
  flex-direction: column;
  gap: 6px;
  max-height: 68dvh;
  overflow-y: auto;
}

.log-file-item {
  width: 100%;
  text-align: left;
  padding: 9px 11px;
  border: 1px solid transparent;
  border-radius: 11px;
  background: transparent;
  cursor: pointer;
  transition: all 0.15s ease;
}

.log-file-item:hover {
  background: var(--bg-surface-muted);
}

.log-file-item.active {
  background: var(--accent-soft);
  border-color: rgba(37, 99, 235, 0.18);
  color: var(--accent);
}

.file-name {
  font-size: 12.5px;
  font-weight: 600;
  word-break: break-all;
}

.file-meta {
  font-size: 11px;
  color: var(--text-muted);
  margin-top: 2px;
}

.log-viewer-card {
  padding: 14px 16px;
  min-width: 0;
}

.viewer-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  flex-wrap: wrap;
  margin-bottom: 10px;
}

.viewer-file {
  font-size: 14px;
  font-weight: 600;
  font-family: var(--font-mono);
  color: var(--text-primary);
  word-break: break-all;
}

.viewer-controls {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}

.auto-refresh-toggle {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  font-size: 12px;
  color: var(--text-secondary);
}

.log-meta {
  font-size: 11.5px;
  color: var(--text-muted);
  margin-bottom: 8px;
}

.log-content {
  background: #0f172a;
  color: #cbd5e1;
  padding: 13px;
  border-radius: 14px;
  font-family: var(--font-mono);
  font-size: 11.5px;
  line-height: 1.65;
  max-height: 68dvh;
  overflow: auto;
  white-space: pre-wrap;
  word-break: break-all;
  margin: 0;
  -webkit-overflow-scrolling: touch;
}

:deep(.log-err) {
  color: #fca5a5;
}

:deep(.log-warn) {
  color: #fcd34d;
}

:deep(.log-info) {
  color: #6ee7b7;
}

:deep(.log-default) {
  color: #cbd5e1;
}

@media (max-width: 899px) {
  .desktop-only-header,
  .desktop-file-panel {
    display: none;
  }

  .logs-layout {
    grid-template-columns: 1fr;
    gap: 10px;
  }

  .mobile-file-picker {
    display: flex;
    align-items: center;
    gap: 8px;
    padding: 10px 12px;
  }

  .log-viewer-card {
    padding: 12px;
  }

  .viewer-file {
    display: none;
  }

  .viewer-controls {
    width: 100%;
    justify-content: space-between;
  }

  .log-content {
    font-size: 11px;
    max-height: calc(100dvh - 280px - env(safe-area-inset-top) - env(safe-area-inset-bottom));
    padding: 10px;
  }
}
</style>

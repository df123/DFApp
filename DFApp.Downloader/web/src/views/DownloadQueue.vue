<script setup lang="ts">
import { ref, onMounted, onUnmounted } from 'vue'
import { downloadApi, type DownloadItem } from '../api/downloader'
import { ElMessage, ElMessageBox } from 'element-plus'

const downloads = ref<DownloadItem[]>([])
const total = ref(0)
const page = ref(1)
const pageSize = ref(20)
const statusFilter = ref('')
const loading = ref(false)
let timer: ReturnType<typeof setInterval> | null = null

const filterOptions = [
  { label: '全部', value: '' },
  { label: '下载中', value: 'Downloading' },
  { label: '等待中', value: 'Pending' },
  { label: '失败', value: 'Failed' },
  { label: '已暂停', value: 'Paused' },
  { label: '已完成', value: 'Completed' },
]

const statusMap: Record<string, { label: string; cls: string; tagType: string }> = {
  Pending: { label: '等待中', cls: 'pending', tagType: 'info' },
  Downloading: { label: '下载中', cls: 'downloading', tagType: '' },
  Paused: { label: '已暂停', cls: 'paused', tagType: 'warning' },
  Completed: { label: '已完成', cls: 'completed', tagType: 'success' },
  Failed: { label: '失败', cls: 'failed', tagType: 'danger' },
}

const fetchDownloads = async (silent = false) => {
  if (!silent) loading.value = true
  try {
    const { data } = await downloadApi.getList(page.value, pageSize.value, statusFilter.value || undefined)
    downloads.value = data.items
    total.value = data.total
  } catch {
    if (!silent) ElMessage.error('获取下载列表失败')
  } finally {
    if (!silent) loading.value = false
  }
}

const selectStatus = (val: string) => {
  statusFilter.value = val
  page.value = 1
  fetchDownloads()
}

const handlePause = async (id: number) => {
  try {
    await downloadApi.pause(id)
    ElMessage.success('已暂停')
    fetchDownloads(true)
  } catch {
    ElMessage.error('暂停失败')
  }
}

const handleResume = async (id: number) => {
  try {
    await downloadApi.resume(id)
    ElMessage.success('已恢复')
    fetchDownloads(true)
  } catch {
    ElMessage.error('恢复失败')
  }
}

const handleRetry = async (id: number) => {
  try {
    await downloadApi.resume(id)
    ElMessage.success('已重新加入队列')
    fetchDownloads(true)
  } catch {
    ElMessage.error('重试失败')
  }
}

const handleCancel = async (id: number) => {
  try {
    await ElMessageBox.confirm('确定要取消并删除此下载任务吗？', '确认', { type: 'warning' })
    await downloadApi.cancel(id)
    ElMessage.success('已删除')
    fetchDownloads()
  } catch {
    // 用户取消
  }
}

const handleDeleteFailed = async () => {
  try {
    await ElMessageBox.confirm('确定要删除全部失败任务及其本地临时文件吗？', '确认批量删除', { type: 'warning' })
    const { data } = await downloadApi.deleteFailed()
    ElMessage.success(`已删除 ${data.deletedCount} 个失败任务`)
    if (downloads.value.length === data.deletedCount && page.value > 1) {
      page.value--
    }
    fetchDownloads()
  } catch {
    // 用户取消
  }
}

const formatBytes = (bytes: number) => {
  if (!bytes || bytes <= 0) return '0 B'
  const k = 1024
  const sizes = ['B', 'KB', 'MB', 'GB']
  const i = Math.min(Math.floor(Math.log(bytes) / Math.log(k)), sizes.length - 1)
  return parseFloat((bytes / Math.pow(k, i)).toFixed(2)) + ' ' + sizes[i]
}

const formatSpeed = (bytesPerSec?: number) => {
  if (!bytesPerSec || bytesPerSec <= 0) return '-'
  const k = 1024
  const sizes = ['B/s', 'KB/s', 'MB/s', 'GB/s']
  const i = Math.min(Math.floor(Math.log(bytesPerSec) / Math.log(k)), sizes.length - 1)
  return parseFloat((bytesPerSec / Math.pow(k, i)).toFixed(2)) + ' ' + sizes[i]
}

const formatTime = (dateStr?: string) => {
  if (!dateStr) return '-'
  const d = new Date(dateStr)
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${pad(d.getMonth() + 1)}-${pad(d.getDate())} ${pad(d.getHours())}:${pad(d.getMinutes())}`
}

const getProgress = (item: DownloadItem) => {
  if (!item.fileSize || item.fileSize <= 0) return 0
  return Math.min(100, Math.round((item.downloadedBytes / item.fileSize) * 100))
}

onMounted(() => {
  fetchDownloads()
  timer = setInterval(() => {
    fetchDownloads(true)
  }, 3000)
})

onUnmounted(() => {
  if (timer) clearInterval(timer)
})
</script>

<template>
  <div class="page-shell">
    <div class="page-header desktop-only-header">
      <div>
        <h2 class="page-title">下载队列</h2>
        <p class="page-subtitle tabular-nums">共 {{ total }} 条任务</p>
      </div>
      <el-button type="danger" plain round @click="handleDeleteFailed">
        <el-icon style="margin-right: 4px"><Delete /></el-icon>
        清空失败任务
      </el-button>
    </div>

    <!-- 筛选胶囊栏（移动端横向可滑） -->
    <div class="filter-bar">
      <div class="pill-tabs">
        <button
          v-for="opt in filterOptions"
          :key="opt.value"
          type="button"
          class="pill-btn"
          :class="{ active: statusFilter === opt.value }"
          @click="selectStatus(opt.value)"
        >
          {{ opt.label }}
        </button>
      </div>

      <el-button class="mobile-clear-btn" type="danger" plain size="small" round @click="handleDeleteFailed">
        清空失败
      </el-button>
    </div>

    <!-- 桌面端表格（>= 900px） -->
    <div class="surface-card desktop-table-wrap" v-loading="loading">
      <el-table
        :data="downloads"
        stripe
        style="width: 100%"
        max-height="calc(100dvh - 230px)"
      >
        <el-table-column prop="fileName" label="文件名" min-width="220" show-overflow-tooltip />
        <el-table-column label="大小" width="104">
          <template #default="{ row }">
            <span class="tabular-nums">{{ formatBytes(row.fileSize) }}</span>
          </template>
        </el-table-column>
        <el-table-column label="进度" width="190">
          <template #default="{ row }">
            <el-progress
              :percentage="getProgress(row)"
              :status="row.status === 'Completed' ? 'success' : row.status === 'Failed' ? 'exception' : undefined"
            />
          </template>
        </el-table-column>
        <el-table-column label="已下载" width="104">
          <template #default="{ row }">
            <span class="tabular-nums">{{ formatBytes(row.downloadedBytes) }}</span>
          </template>
        </el-table-column>
        <el-table-column label="速度" width="108">
          <template #default="{ row }">
            <span
              class="tabular-nums"
              :style="{ color: row.status === 'Downloading' && row.speedBytesPerSecond > 0 ? '#10b981' : '' }"
            >
              {{ formatSpeed(row.speedBytesPerSecond) }}
            </span>
          </template>
        </el-table-column>
        <el-table-column label="状态" width="92">
          <template #default="{ row }">
            <el-tag :type="(statusMap[row.status]?.tagType as any) || 'info'" size="small" round>
              {{ statusMap[row.status]?.label || row.status }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column label="重试" width="72">
          <template #default="{ row }">
            <span class="tabular-nums">{{ row.retryCount ? `${row.retryCount}/3` : '-' }}</span>
          </template>
        </el-table-column>
        <el-table-column prop="sourceType" label="来源" width="84" />
        <el-table-column label="创建时间" width="120">
          <template #default="{ row }">
            <span class="tabular-nums">{{ formatTime(row.createdAt) }}</span>
          </template>
        </el-table-column>
        <el-table-column label="操作" width="160" fixed="right">
          <template #default="{ row }">
            <el-button
              v-if="row.status === 'Downloading'"
              type="warning"
              size="small"
              plain
              @click="handlePause(row.id)"
            >暂停</el-button>
            <el-button
              v-if="row.status === 'Paused' || row.status === 'Pending'"
              type="primary"
              size="small"
              plain
              @click="handleResume(row.id)"
            >恢复</el-button>
            <el-button
              v-if="row.status === 'Failed'"
              type="primary"
              size="small"
              @click="handleRetry(row.id)"
            >重试</el-button>
            <el-button
              v-if="row.status !== 'Completed'"
              type="danger"
              size="small"
              plain
              @click="handleCancel(row.id)"
            >删除</el-button>
          </template>
        </el-table-column>
      </el-table>
    </div>

    <!-- 移动端任务卡片列表（< 900px） -->
    <div class="mobile-card-list" v-loading="loading">
      <el-empty v-if="!loading && downloads.length === 0" description="暂无匹配任务" :image-size="72" />

      <article v-for="item in downloads" :key="item.id" class="surface-card task-card">
        <div class="task-head">
          <div class="task-name">{{ item.fileName }}</div>
          <span class="status-badge" :class="statusMap[item.status]?.cls || 'pending'">
            {{ statusMap[item.status]?.label || item.status }}
          </span>
        </div>

        <div class="task-meta-row tabular-nums">
          <span>{{ item.sourceType || 'Telegram' }}</span>
          <span>·</span>
          <span>{{ formatBytes(item.downloadedBytes) }} / {{ formatBytes(item.fileSize) }}</span>
          <span v-if="item.status === 'Downloading' && item.speedBytesPerSecond" class="task-speed">
            · {{ formatSpeed(item.speedBytesPerSecond) }}
          </span>
        </div>

        <el-progress
          :percentage="getProgress(item)"
          :stroke-width="7"
          :status="item.status === 'Completed' ? 'success' : item.status === 'Failed' ? 'exception' : undefined"
          class="task-progress"
        />

        <div v-if="item.status === 'Failed' && item.errorMessage" class="task-error">
          {{ item.errorMessage }}
        </div>

        <div class="task-foot">
          <span class="task-time tabular-nums">
            {{ formatTime(item.createdAt) }}
            <template v-if="item.retryCount"> · 重试 {{ item.retryCount }}/3</template>
          </span>

          <div class="task-actions">
            <el-button
              v-if="item.status === 'Downloading'"
              type="warning"
              size="small"
              plain
              round
              @click="handlePause(item.id)"
            >暂停</el-button>
            <el-button
              v-if="item.status === 'Paused' || item.status === 'Pending'"
              type="primary"
              size="small"
              plain
              round
              @click="handleResume(item.id)"
            >恢复</el-button>
            <el-button
              v-if="item.status === 'Failed'"
              type="primary"
              size="small"
              round
              @click="handleRetry(item.id)"
            >重试</el-button>
            <el-button
              v-if="item.status !== 'Completed'"
              type="danger"
              size="small"
              plain
              round
              @click="handleCancel(item.id)"
            >删除</el-button>
          </div>
        </div>
      </article>
    </div>

    <div class="pager-wrap">
      <el-pagination
        v-model:current-page="page"
        v-model:page-size="pageSize"
        :total="total"
        :pager-count="5"
        layout="total, prev, pager, next"
        class="desktop-pager"
        @current-change="() => fetchDownloads()"
      />
      <el-pagination
        v-model:current-page="page"
        v-model:page-size="pageSize"
        :total="total"
        small
        layout="prev, total, next"
        class="mobile-pager"
        @current-change="() => fetchDownloads()"
      />
    </div>
  </div>
</template>

<style scoped>
.filter-bar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
}

.mobile-clear-btn {
  display: none;
  flex-shrink: 0;
}

.desktop-table-wrap {
  overflow: hidden;
  padding: 4px;
}

.mobile-card-list,
.mobile-pager {
  display: none;
}

.pager-wrap {
  display: flex;
  justify-content: flex-end;
}

/* 移动端任务卡片 */
.task-card {
  padding: 13px 14px;
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.task-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 10px;
}

.task-name {
  font-size: 13.5px;
  font-weight: 600;
  color: var(--text-primary);
  line-height: 1.4;
  word-break: break-all;
  display: -webkit-box;
  -webkit-line-clamp: 2;
  -webkit-box-orient: vertical;
  overflow: hidden;
}

.status-badge {
  flex-shrink: 0;
  font-size: 11px;
  font-weight: 600;
  padding: 3px 9px;
  border-radius: 999px;
}

.status-badge.downloading {
  background: #dbeafe;
  color: #1d4ed8;
}

.status-badge.pending {
  background: #f1f5f9;
  color: #475569;
}

.status-badge.paused {
  background: #fef3c7;
  color: #b45309;
}

.status-badge.completed {
  background: #dcfce7;
  color: #15803d;
}

.status-badge.failed {
  background: #fee2e2;
  color: #b91c1c;
}

.task-meta-row {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 5px;
  font-size: 12px;
  color: var(--text-secondary);
}

.task-speed {
  color: var(--success);
  font-weight: 600;
}

.task-progress {
  margin: 2px 0;
}

.task-error {
  font-size: 11.5px;
  color: #b91c1c;
  background: #fef2f2;
  padding: 6px 9px;
  border-radius: 8px;
  word-break: break-word;
}

.task-foot {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  padding-top: 2px;
}

.task-time {
  font-size: 11.5px;
  color: var(--text-muted);
}

.task-actions {
  display: flex;
  align-items: center;
  gap: 6px;
}

@media (max-width: 899px) {
  .desktop-only-header,
  .desktop-table-wrap,
  .desktop-pager {
    display: none;
  }

  .mobile-clear-btn {
    display: inline-flex;
  }

  .mobile-card-list {
    display: flex;
    flex-direction: column;
    gap: 10px;
  }

  .pager-wrap {
    justify-content: center;
    padding: 4px 0 8px;
  }

  .mobile-pager {
    display: inline-flex;
  }
}
</style>

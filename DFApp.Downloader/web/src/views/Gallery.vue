<script setup lang="ts">
import { ref, computed, onMounted, onUnmounted } from 'vue'
import { downloadApi } from '../api/downloader'
import { ElMessage, ElMessageBox, ElImageViewer } from 'element-plus'

interface GalleryItem {
  id: number
  fileName: string
  fileSize: number
  mimeType: string
  chatTitle: string
  message?: string | null
  completedAt: string
  mediaUrl: string
  windowsPath: string
  thumbUrl?: string | null
}

const items = ref<GalleryItem[]>([])
const loading = ref(false)
const filter = ref<'image' | 'video' | 'all'>('image')
const columnCount = ref(3)
const showBackToTop = ref(false)
let timer: ReturnType<typeof setInterval> | null = null

// 大图预览状态
const viewerVisible = ref(false)
const viewerIndex = ref(0)

// 移动端内置视频播放器状态
const videoModalVisible = ref(false)
const activeVideo = ref<GalleryItem | null>(null)

const isVideo = (item: GalleryItem) =>
  item.mimeType?.toLowerCase().startsWith('video') || /\.(mp4|mkv|avi|mov|webm)$/i.test(item.fileName)

const isImage = (item: GalleryItem) =>
  item.mimeType?.toLowerCase().startsWith('image') || /\.(jpg|jpeg|png|gif|webp|bmp)$/i.test(item.fileName)

const filteredList = computed(() => {
  if (filter.value === 'image') return items.value.filter(isImage)
  if (filter.value === 'video') return items.value.filter(isVideo)
  return items.value
})

const previewList = computed(() =>
  filteredList.value.filter(isImage).map(i => i.mediaUrl),
)

// 瀑布流分列：按顺序轮流放入各列，保持从左到右阅读顺序
const columns = computed(() => {
  const cols: GalleryItem[][] = Array.from({ length: columnCount.value }, () => [])
  filteredList.value.forEach((item, i) => cols[i % columnCount.value].push(item))
  return cols
})

// iPhone 17 (402px) / K70 (360-412px) 均显示精致 2 列瀑布流
const updateColumns = () => {
  const w = window.innerWidth
  columnCount.value = w >= 1800 ? 5 : w >= 1280 ? 4 : w >= 900 ? 3 : 2
}

const openPreview = (item: GalleryItem) => {
  const idx = previewList.value.indexOf(item.mediaUrl)
  if (idx >= 0) {
    viewerIndex.value = idx
    viewerVisible.value = true
  }
}

const openVideoPlayer = (item: GalleryItem) => {
  activeVideo.value = item
  videoModalVisible.value = true
}

const closeVideoPlayer = () => {
  videoModalVisible.value = false
  activeVideo.value = null
}

const playWithVlc = (item: GalleryItem) => {
  window.location.href = `vlc:${item.windowsPath}`
}

const fetchGallery = async (silent = false) => {
  if (!silent) loading.value = true
  try {
    const { data } = await downloadApi.getGallery(1, 10000)
    items.value = data.items
  } catch {
    if (!silent) ElMessage.error('获取媒体库失败')
  } finally {
    if (!silent) loading.value = false
  }
}

const handleDelete = async (item: GalleryItem) => {
  try {
    await ElMessageBox.confirm(
      `确定要删除「${item.fileName}」吗？本地文件将一并删除。`,
      '删除确认',
      { type: 'warning', confirmButtonText: '删除', cancelButtonText: '取消' },
    )
  } catch {
    return
  }

  try {
    await downloadApi.cancel(item.id)
    ElMessage.success('已删除')
    if (activeVideo.value?.id === item.id) {
      closeVideoPlayer()
    }
    fetchGallery()
  } catch {
    ElMessage.error('删除失败')
  }
}

const formatBytes = (bytes: number) => {
  if (!bytes || bytes <= 0) return '0 B'
  const k = 1024
  const sizes = ['B', 'KB', 'MB', 'GB']
  const i = Math.min(Math.floor(Math.log(bytes) / Math.log(k)), sizes.length - 1)
  return parseFloat((bytes / Math.pow(k, i)).toFixed(2)) + ' ' + sizes[i]
}

const onScroll = () => {
  const scroller = document.getElementById('main-content')
  showBackToTop.value = !!scroller && scroller.scrollTop > scroller.clientHeight * 0.8
}

const scrollToTop = () => {
  document.getElementById('main-content')?.scrollTo({ top: 0, behavior: 'smooth' })
}

onMounted(() => {
  updateColumns()
  window.addEventListener('resize', updateColumns)
  document.getElementById('main-content')?.addEventListener('scroll', onScroll)
  fetchGallery()
  timer = setInterval(() => fetchGallery(true), 30000)
})

onUnmounted(() => {
  window.removeEventListener('resize', updateColumns)
  document.getElementById('main-content')?.removeEventListener('scroll', onScroll)
  if (timer) clearInterval(timer)
})
</script>

<template>
  <div class="page-shell">
    <div class="gallery-bar">
      <div class="desktop-only-title">
        <h2 class="page-title">媒体库</h2>
        <p class="page-subtitle tabular-nums">当前显示 {{ filteredList.length }} 项</p>
      </div>

      <div class="filter-wrap">
        <div class="pill-tabs">
          <button type="button" class="pill-btn" :class="{ active: filter === 'image' }" @click="filter = 'image'">
            图片
          </button>
          <button type="button" class="pill-btn" :class="{ active: filter === 'video' }" @click="filter = 'video'">
            视频
          </button>
          <button type="button" class="pill-btn" :class="{ active: filter === 'all' }" @click="filter = 'all'">
            全部
          </button>
        </div>
        <span class="mobile-count tabular-nums">{{ filteredList.length }} 项</span>
      </div>
    </div>

    <el-empty v-if="!loading && filteredList.length === 0" description="暂无本地媒体" />

    <div v-loading="loading" class="masonry-grid">
      <div v-for="(col, ci) in columns" :key="ci" class="masonry-col">
        <article v-for="item in col" :key="item.id" class="surface-card media-card">
          <!-- 图片 -->
          <div v-if="isImage(item)" class="media-thumb" @click="openPreview(item)">
            <img :src="item.mediaUrl" :alt="item.fileName" loading="lazy" />
          </div>

          <!-- 视频：点击弹出内置播放器，兼容手机端直接播放 -->
          <div v-else-if="isVideo(item)" class="media-thumb video-thumb" @click="openVideoPlayer(item)">
            <img v-if="item.thumbUrl" :src="item.thumbUrl" :alt="item.fileName" loading="lazy" />
            <div v-else class="video-placeholder">
              <el-icon :size="36"><VideoPlay /></el-icon>
            </div>
            <div class="play-overlay">
              <span class="play-pill">
                <el-icon><VideoPlay /></el-icon>
                播放
              </span>
            </div>
          </div>

          <div v-else class="other-placeholder">
            {{ item.mimeType || '未知类型' }}
          </div>

          <div class="media-body">
            <div class="media-title" :title="item.chatTitle || item.fileName">
              {{ item.chatTitle || '（无标题）' }}
            </div>
            <div v-if="item.message" class="media-desc">{{ item.message }}</div>
            <div class="media-foot">
              <span class="media-size tabular-nums">{{ formatBytes(item.fileSize) }}</span>
              <button type="button" class="media-del-btn" @click="handleDelete(item)">
                删除
              </button>
            </div>
          </div>
        </article>
      </div>
    </div>

    <!-- 回到顶部 -->
    <button
      v-if="showBackToTop"
      type="button"
      class="back-top-btn"
      title="回到顶部"
      aria-label="回到顶部"
      @click="scrollToTop"
    >
      <el-icon :size="20"><Top /></el-icon>
    </button>

    <!-- 图片全屏预览 -->
    <el-image-viewer
      v-if="viewerVisible"
      :url-list="previewList"
      :initial-index="viewerIndex"
      @close="viewerVisible = false"
    />

    <!-- 内置视频播放弹窗 -->
    <el-dialog
      v-model="videoModalVisible"
      :title="activeVideo?.chatTitle || activeVideo?.fileName || '视频播放'"
      width="min(94vw, 820px)"
      destroy-on-close
      @closed="closeVideoPlayer"
    >
      <div v-if="activeVideo" class="video-dialog-body">
        <video
          :src="activeVideo.mediaUrl"
          controls
          playsinline
          autoplay
          preload="metadata"
          class="html5-player"
        ></video>
        <div class="video-dialog-meta">
          <div class="video-dialog-name">{{ activeVideo.fileName }}</div>
          <div v-if="activeVideo.message" class="video-dialog-msg">{{ activeVideo.message }}</div>
          <div class="video-dialog-actions">
            <span class="tabular-nums">{{ formatBytes(activeVideo.fileSize) }}</span>
            <div style="display: flex; gap: 8px">
              <el-button size="small" round plain @click="playWithVlc(activeVideo)">VLC 打开</el-button>
              <el-button size="small" type="danger" round plain @click="handleDelete(activeVideo)">删除</el-button>
            </div>
          </div>
        </div>
      </div>
    </el-dialog>
  </div>
</template>

<style scoped>
.gallery-bar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  flex-wrap: wrap;
}

.filter-wrap {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}

.mobile-count {
  display: none;
  font-size: 12.5px;
  color: var(--text-muted);
}

.masonry-grid {
  display: flex;
  gap: 14px;
  align-items: flex-start;
}

.masonry-col {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 14px;
}

.media-card {
  overflow: hidden;
  border-radius: 16px;
  transition: transform 0.16s ease, box-shadow 0.16s ease;
}

.media-card:hover {
  transform: translateY(-2px);
  box-shadow: var(--shadow-elevated);
}

.media-thumb {
  position: relative;
  width: 100%;
  background: #e2e8f0;
  cursor: pointer;
  overflow: hidden;
}

.media-thumb img {
  width: 100%;
  display: block;
}

.video-thumb {
  background: #0f172a;
}

.video-placeholder {
  aspect-ratio: 16 / 10;
  display: grid;
  place-items: center;
  color: rgba(255, 255, 255, 0.75);
}

.play-overlay {
  position: absolute;
  inset: 0;
  display: flex;
  align-items: flex-end;
  justify-content: center;
  padding-bottom: 10px;
  background: linear-gradient(to top, rgba(15, 23, 42, 0.45), transparent 55%);
}

.play-pill {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 4px 12px;
  border-radius: 999px;
  background: rgba(15, 23, 42, 0.68);
  color: #fff;
  font-size: 12px;
  font-weight: 500;
  backdrop-filter: blur(8px);
}

.other-placeholder {
  aspect-ratio: 16 / 9;
  display: grid;
  place-items: center;
  background: #f1f5f9;
  color: var(--text-muted);
  font-size: 12px;
}

.media-body {
  padding: 10px 11px 11px;
}

.media-title {
  font-size: 13px;
  font-weight: 600;
  color: var(--text-primary);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.media-desc {
  margin-top: 4px;
  font-size: 12px;
  color: var(--text-secondary);
  line-height: 1.45;
  white-space: pre-wrap;
  word-break: break-word;
  display: -webkit-box;
  -webkit-line-clamp: 3;
  -webkit-box-orient: vertical;
  overflow: hidden;
}

.media-foot {
  margin-top: 8px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 6px;
}

.media-size {
  font-size: 11.5px;
  color: var(--text-muted);
}

.media-del-btn {
  border: none;
  background: var(--danger-soft);
  color: var(--danger);
  font-size: 11.5px;
  font-weight: 600;
  padding: 4px 10px;
  border-radius: 999px;
  cursor: pointer;
}

.back-top-btn {
  position: fixed;
  right: 24px;
  bottom: 32px;
  z-index: 35;
  width: 44px;
  height: 44px;
  border-radius: 50%;
  border: none;
  background: var(--accent);
  color: #fff;
  display: grid;
  place-items: center;
  cursor: pointer;
  box-shadow: 0 10px 24px rgba(37, 99, 235, 0.34);
}

.video-dialog-body {
  display: flex;
  flex-direction: column;
  gap: 12px;
}

.html5-player {
  width: 100%;
  max-height: 62dvh;
  border-radius: 12px;
  background: #000;
}

.video-dialog-name {
  font-size: 13px;
  font-weight: 600;
  color: var(--text-primary);
  word-break: break-all;
}

.video-dialog-msg {
  margin-top: 4px;
  font-size: 12.5px;
  color: var(--text-secondary);
  white-space: pre-wrap;
  word-break: break-word;
}

.video-dialog-actions {
  margin-top: 10px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  font-size: 12.5px;
  color: var(--text-muted);
}

@media (max-width: 899px) {
  .desktop-only-title {
    display: none;
  }

  .filter-wrap {
    width: 100%;
  }

  .mobile-count {
    display: inline;
  }

  .masonry-grid {
    gap: 10px;
  }

  .masonry-col {
    gap: 10px;
  }

  .media-card {
    border-radius: 13px;
  }

  .media-body {
    padding: 8px 9px 9px;
  }

  .media-title {
    font-size: 12.5px;
  }

  .media-desc {
    font-size: 11.5px;
    -webkit-line-clamp: 2;
  }

  .back-top-btn {
    right: 16px;
    bottom: calc(78px + env(safe-area-inset-bottom));
  }
}
</style>

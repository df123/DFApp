<script setup lang="ts">
import { ref, computed, watch } from 'vue'
import { useRouter, useRoute } from 'vue-router'
import { authApi, setAuthenticated } from './api/downloader'
import { ElMessage } from 'element-plus'

const router = useRouter()
const route = useRoute()
const activeMenu = ref(route.path || '/dashboard')

// 登录页等公开页面不渲染管理布局
const isPublicRoute = computed(() => route.meta.public === true)

const navItems = [
  { path: '/dashboard', label: '仪表盘', shortLabel: '仪表盘', icon: 'Odometer' },
  { path: '/downloads', label: '下载队列', shortLabel: '队列', icon: 'Download' },
  { path: '/gallery', label: '媒体库', shortLabel: '媒体库', icon: 'Picture' },
  { path: '/logs', label: '运行日志', shortLabel: '日志', icon: 'Document' },
  { path: '/settings', label: '系统设置', shortLabel: '设置', icon: 'Setting' },
]

const currentTitle = computed(() => {
  const hit = navItems.find(item => item.path === route.path)
  return hit?.label ?? 'DFApp Downloader'
})

watch(
  () => route.path,
  (path) => {
    activeMenu.value = path
  },
  { immediate: true }
)

const go = (path: string) => {
  if (route.path !== path) {
    router.push(path)
  }
}

const handleLogout = async () => {
  try {
    await authApi.logout()
  } catch {
    /* 会话已失效时忽略 */
  }
  setAuthenticated(false)
  ElMessage.success('已退出登录')
  router.replace('/login')
}
</script>

<template>
  <router-view v-if="isPublicRoute" />

  <div v-else class="app-shell">
    <!-- 桌面端左侧导航栏（>= 900px） -->
    <aside class="desktop-sidebar">
      <div class="brand-box" @click="go('/dashboard')">
        <div class="brand-mark">
          <el-icon :size="18"><Download /></el-icon>
        </div>
        <div class="brand-text">
          <div class="brand-name">DFApp</div>
          <div class="brand-sub">Downloader</div>
        </div>
      </div>

      <nav class="side-nav">
        <button
          v-for="item in navItems"
          :key="item.path"
          type="button"
          class="side-nav-item"
          :class="{ active: activeMenu === item.path }"
          @click="go(item.path)"
        >
          <el-icon :size="18"><component :is="item.icon" /></el-icon>
          <span>{{ item.label }}</span>
        </button>
      </nav>

      <div class="sidebar-footer">
        <button type="button" class="logout-btn" @click="handleLogout">
          <el-icon :size="16"><SwitchButton /></el-icon>
          <span>退出登录</span>
        </button>
      </div>
    </aside>

    <!-- 右侧内容列（移动端全宽） -->
    <div class="app-body">
      <!-- 移动端吸顶毛玻璃导航栏（< 900px） -->
      <header class="mobile-topbar">
        <div class="mobile-brand">
          <span class="mobile-mark">
            <el-icon :size="14"><Download /></el-icon>
          </span>
          <span class="mobile-title">{{ currentTitle }}</span>
        </div>
        <button type="button" class="mobile-logout" aria-label="退出登录" @click="handleLogout">
          <el-icon :size="18"><SwitchButton /></el-icon>
        </button>
      </header>

      <main id="main-content" class="app-main">
        <router-view />
      </main>

      <!-- 移动端底部固定 TabBar（< 900px，适配 iPhone 17 Home Indicator 与 K70） -->
      <nav class="mobile-tabbar" aria-label="主导航">
        <button
          v-for="item in navItems"
          :key="item.path"
          type="button"
          class="tab-item"
          :class="{ active: activeMenu === item.path }"
          @click="go(item.path)"
        >
          <span class="tab-icon-wrap">
            <el-icon :size="20"><component :is="item.icon" /></el-icon>
          </span>
          <span class="tab-label">{{ item.shortLabel }}</span>
        </button>
      </nav>
    </div>
  </div>
</template>

<style scoped>
.app-shell {
  display: flex;
  height: 100dvh;
  width: 100%;
  overflow: hidden;
  background: var(--bg-canvas);
}

/* 桌面端侧边栏 */
.desktop-sidebar {
  width: 224px;
  flex-shrink: 0;
  display: flex;
  flex-direction: column;
  background: #ffffff;
  border-right: 1px solid var(--border-soft);
  padding: 20px 14px 16px;
}

.brand-box {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 4px 10px 22px;
  cursor: pointer;
}

.brand-mark {
  width: 36px;
  height: 36px;
  border-radius: 11px;
  display: grid;
  place-items: center;
  background: linear-gradient(135deg, #2563eb 0%, #3b82f6 100%);
  color: #fff;
  box-shadow: 0 6px 16px rgba(37, 99, 235, 0.28);
}

.brand-name {
  font-size: 16px;
  font-weight: 700;
  line-height: 1.15;
  color: var(--text-primary);
  letter-spacing: -0.02em;
}

.brand-sub {
  font-size: 11px;
  color: var(--text-muted);
  font-weight: 500;
  margin-top: 2px;
}

.side-nav {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.side-nav-item {
  width: 100%;
  display: flex;
  align-items: center;
  gap: 11px;
  padding: 11px 14px;
  border: none;
  border-radius: 12px;
  background: transparent;
  color: var(--text-secondary);
  font-size: 14px;
  font-weight: 500;
  cursor: pointer;
  transition: all 0.16s ease;
  text-align: left;
}

.side-nav-item:hover {
  background: var(--bg-surface-muted);
  color: var(--text-primary);
}

.side-nav-item.active {
  background: var(--accent-soft);
  color: var(--accent);
  font-weight: 600;
}

.sidebar-footer {
  margin-top: auto;
  padding-top: 12px;
  border-top: 1px solid var(--border-soft);
}

.logout-btn {
  width: 100%;
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 8px;
  height: 40px;
  border-radius: 11px;
  border: 1px solid var(--border-soft);
  background: var(--bg-surface-muted);
  color: var(--text-secondary);
  font-size: 13px;
  font-weight: 500;
  cursor: pointer;
  transition: all 0.16s ease;
}

.logout-btn:hover {
  color: var(--danger);
  border-color: rgba(239, 68, 68, 0.25);
  background: var(--danger-soft);
}

.app-body {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  height: 100dvh;
  overflow: hidden;
}

.app-main {
  flex: 1;
  min-width: 0;
  overflow-y: auto;
  overflow-x: hidden;
  -webkit-overflow-scrolling: touch;
  padding: 24px 28px 32px;
}

/* 移动端导航默认在桌面端隐藏 */
.mobile-topbar,
.mobile-tabbar {
  display: none;
}

@media (max-width: 899px) {
  .desktop-sidebar {
    display: none;
  }

  .mobile-topbar {
    display: flex;
    align-items: center;
    justify-content: space-between;
    position: sticky;
    top: 0;
    z-index: 30;
    padding: calc(env(safe-area-inset-top) + 10px) 16px 10px;
    background: var(--bg-glass);
    backdrop-filter: saturate(180%) blur(20px);
    -webkit-backdrop-filter: saturate(180%) blur(20px);
    border-bottom: 1px solid var(--border-soft);
  }

  .mobile-brand {
    display: flex;
    align-items: center;
    gap: 10px;
  }

  .mobile-mark {
    width: 28px;
    height: 28px;
    border-radius: 9px;
    display: grid;
    place-items: center;
    background: linear-gradient(135deg, #2563eb 0%, #3b82f6 100%);
    color: #fff;
  }

  .mobile-title {
    font-size: 17px;
    font-weight: 700;
    letter-spacing: -0.02em;
    color: var(--text-primary);
  }

  .mobile-logout {
    width: 38px;
    height: 38px;
    border-radius: 10px;
    border: 1px solid var(--border-soft);
    background: rgba(255, 255, 255, 0.8);
    color: var(--text-secondary);
    display: grid;
    place-items: center;
    cursor: pointer;
  }

  .app-main {
    padding: 14px 14px calc(82px + env(safe-area-inset-bottom));
  }

  .mobile-tabbar {
    position: fixed;
    left: 0;
    right: 0;
    bottom: 0;
    z-index: 40;
    display: grid;
    grid-template-columns: repeat(5, 1fr);
    align-items: center;
    padding: 6px 6px calc(env(safe-area-inset-bottom) + 6px);
    background: rgba(255, 255, 255, 0.9);
    backdrop-filter: saturate(180%) blur(20px);
    -webkit-backdrop-filter: saturate(180%) blur(20px);
    border-top: 1px solid var(--border-soft);
  }

  .tab-item {
    border: none;
    background: transparent;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 2px;
    min-height: 48px;
    color: var(--text-muted);
    cursor: pointer;
    padding: 2px 0;
    transition: color 0.16s ease;
  }

  .tab-icon-wrap {
    width: 44px;
    height: 28px;
    border-radius: 999px;
    display: grid;
    place-items: center;
    transition: background-color 0.16s ease;
  }

  .tab-item.active {
    color: var(--accent);
  }

  .tab-item.active .tab-icon-wrap {
    background: var(--accent-soft);
  }

  .tab-label {
    font-size: 11px;
    font-weight: 500;
    line-height: 1.2;
  }
}
</style>

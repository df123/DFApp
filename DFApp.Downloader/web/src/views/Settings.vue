<script setup lang="ts">
import { ref, reactive, onMounted, onUnmounted } from 'vue'
import { useRouter } from 'vue-router'
import { downloadApi, authApi, setAuthenticated, type DownloaderSettings } from '../api/downloader'
import { ElMessage } from 'element-plus'

const router = useRouter()
const isMobile = ref(window.innerWidth < 900)

const settings = ref<DownloaderSettings>({
  dfAppUrl: '',
  dfAppUsername: '',
  dfAppPassword: '',
  webServerBind: '127.0.0.1',
  managementToken: '',
  apacheUsername: '',
  apachePassword: '',
  downloadPath: '',
  maxConcurrentDownloads: 3,
  maxSegmentsPerFile: 4,
  segmentSize: 4194304,
  webServerPort: 9550,
  autoStart: false,
  syncMissedOnStartup: true,
  preferIPv4: true,
  enableRouteFailover: true,
  enableDualRouteParallel: true,
  enableQuietHours: false,
  quietHoursStart: '18:00',
  quietHoursEnd: '23:59',
  directHostOverrides: {},
})

interface OverrideRow {
  host: string
  ip: string
}

const overrideRows = ref<OverrideRow[]>([])
const loading = ref(false)
const saving = ref(false)
const syncing = ref(false)

const handleResize = () => {
  isMobile.value = window.innerWidth < 900
}

const syncRowsFromSettings = (map?: Record<string, string>) => {
  overrideRows.value = Object.entries(map ?? {}).map(([host, ip]) => ({ host, ip }))
}

const addOverrideRow = () => {
  overrideRows.value.push({ host: '', ip: '' })
}

const removeOverrideRow = (idx: number) => {
  overrideRows.value.splice(idx, 1)
}

const fetchSettings = async () => {
  loading.value = true
  try {
    const { data } = await downloadApi.getSettings()
    settings.value = {
      ...settings.value,
      ...data,
      directHostOverrides: data.directHostOverrides ?? {},
    }
    syncRowsFromSettings(settings.value.directHostOverrides)
  } catch {
    ElMessage.error('获取设置失败')
  } finally {
    loading.value = false
  }
}

const handleSave = async () => {
  const overrides: Record<string, string> = {}
  for (const row of overrideRows.value) {
    const host = row.host.trim()
    const ip = row.ip.trim()
    if (!host && !ip) continue
    if (!host || !ip) {
      ElMessage.warning('请完整填写直连域名和 IPv4 地址')
      return
    }
    overrides[host] = ip
  }

  saving.value = true
  try {
    const payload: DownloaderSettings = {
      ...settings.value,
      directHostOverrides: overrides,
    }
    const { data } = await downloadApi.updateSettings(payload)
    settings.value = {
      ...settings.value,
      ...data,
      directHostOverrides: data.directHostOverrides ?? {},
    }
    syncRowsFromSettings(settings.value.directHostOverrides)
    ElMessage.success('设置已保存')
  } catch (e: any) {
    ElMessage.error(e?.response?.data?.message ?? '保存失败')
  } finally {
    saving.value = false
  }
}

const handleSyncMissed = async () => {
  syncing.value = true
  try {
    const { data } = await downloadApi.syncMissed()
    if (data.added > 0 || data.reconciled > 0) {
      ElMessage.success(`扫描 ${data.scanned} 项，新增 ${data.added} 项，修复回写 ${data.reconciled} 项`)
    } else {
      ElMessage.info(`扫描 ${data.scanned} 项，无遗漏`)
    }
  } catch {
    ElMessage.error('同步失败，请先确认已连接 DFApp 后端')
  } finally {
    syncing.value = false
  }
}

const changingPassword = ref(false)
const passwordForm = reactive({
  oldPassword: '',
  newPassword: '',
  confirmPassword: '',
})

const handleChangePassword = async () => {
  if (!passwordForm.oldPassword || !passwordForm.newPassword) {
    ElMessage.warning('请填写旧密码和新密码')
    return
  }
  if (passwordForm.newPassword.length < 4) {
    ElMessage.warning('新密码长度至少 4 位')
    return
  }
  if (passwordForm.newPassword !== passwordForm.confirmPassword) {
    ElMessage.warning('两次输入的新密码不一致')
    return
  }

  changingPassword.value = true
  try {
    await authApi.changePassword(passwordForm.oldPassword, passwordForm.newPassword)
    ElMessage.success('密码已修改，请重新登录')
    setAuthenticated(false)
    router.replace('/login')
  } catch (e: any) {
    ElMessage.error(e?.response?.data?.message ?? '修改失败')
  } finally {
    changingPassword.value = false
  }
}

onMounted(() => {
  window.addEventListener('resize', handleResize)
  fetchSettings()
})

onUnmounted(() => {
  window.removeEventListener('resize', handleResize)
})
</script>

<template>
  <div class="page-shell settings-page" v-loading="loading">
    <div class="page-header desktop-only-header">
      <div>
        <h2 class="page-title">系统设置</h2>
        <p class="page-subtitle">后端连接、双路加速、下载参数与账户安全</p>
      </div>
      <el-button type="primary" round :loading="saving" @click="handleSave">
        保存设置
      </el-button>
    </div>

    <el-form
      :model="settings"
      :label-position="isMobile ? 'top' : 'left'"
      :label-width="isMobile ? undefined : '150px'"
      class="settings-grid"
    >
      <!-- DFApp 连接 -->
      <section class="surface-card group-card">
        <div class="group-head">
          <span class="group-icon blue"><el-icon><Link /></el-icon></span>
          <div>
            <div class="group-title">DFApp 连接</div>
            <div class="group-sub">控制面 API 与 SignalR 通知通道</div>
          </div>
        </div>

        <el-form-item label="DFApp 地址">
          <el-input v-model="settings.dfAppUrl" placeholder="https://example.com" />
        </el-form-item>
        <el-form-item label="用户名">
          <el-input v-model="settings.dfAppUsername" placeholder="登录用户名" />
        </el-form-item>
        <el-form-item label="密码">
          <el-input
            v-model="settings.dfAppPassword"
            type="password"
            show-password
            placeholder="显示 ******** 表示已保存，无需修改"
          />
        </el-form-item>
        <el-form-item label="开机补漏同步">
          <el-switch v-model="settings.syncMissedOnStartup" />
        </el-form-item>
        <el-form-item label="手动补漏">
          <div class="inline-row">
            <el-button type="warning" plain round :loading="syncing" @click="handleSyncMissed">
              同步遗漏下载
            </el-button>
            <span class="helper-text">拉取服务器已完成但本地缺失的媒体</span>
          </div>
        </el-form-item>
      </section>

      <!-- 下载线路与加速（方案 2） -->
      <section class="surface-card group-card">
        <div class="group-head">
          <span class="group-icon green"><el-icon><Connection /></el-icon></span>
          <div>
            <div class="group-title">下载线路与加速</div>
            <div class="group-sub">直连源站 IPv4 ↔ CDN 自动切换（保留 TLS SNI）</div>
          </div>
        </div>

        <el-form-item label="优先 IPv4">
          <div class="switch-row">
            <el-switch v-model="settings.preferIPv4" />
            <span class="helper-text">规避部分宽带下 CDN IPv6 超时</span>
          </div>
        </el-form-item>

        <el-form-item label="双线并行下载">
          <div class="switch-row">
            <el-switch v-model="settings.enableDualRouteParallel" />
            <span class="helper-text">不同文件同时走直连源站与 Cloudflare，单路连续异常冷却 15 分钟</span>
          </div>
        </el-form-item>

        <el-form-item label="卡死自动切线">
          <div class="switch-row">
            <el-switch v-model="settings.enableRouteFailover" />
            <span class="helper-text">失败或卡死 6 分钟自动切换或冷却异常路线</span>
          </div>
        </el-form-item>

        <el-form-item label="晚高峰静默时段">
          <div class="switch-row">
            <el-switch v-model="settings.enableQuietHours" />
            <span class="helper-text">静默期内仅接收新任务排队，不下载文件</span>
          </div>
        </el-form-item>

        <el-form-item v-if="settings.enableQuietHours" label="静默时间段">
          <div class="inline-row">
            <el-input v-model="settings.quietHoursStart" placeholder="18:00" style="width: 100px" />
            <span class="helper-text">至</span>
            <el-input v-model="settings.quietHoursEnd" placeholder="23:59" style="width: 100px" />
            <span class="helper-text">本机时间（HH:mm，支持跨午夜）</span>
          </div>
        </el-form-item>

        <div class="override-section">
          <div class="override-head">
            <span class="override-label">直连源站映射（域名 → IPv4）</span>
            <el-button size="small" type="primary" plain round @click="addOverrideRow">
              <el-icon style="margin-right: 3px"><Plus /></el-icon>添加
            </el-button>
          </div>

          <div v-if="overrideRows.length === 0" class="override-empty">
            暂无直连映射，全部域名默认走 DNS/CDN 解析
          </div>

          <div v-for="(row, idx) in overrideRows" :key="idx" class="override-row">
            <el-input v-model="row.host" placeholder="下载域名，如 down.example.com" />
            <el-input v-model="row.ip" placeholder="源站 IPv4" />
            <el-button type="danger" plain circle size="small" @click="removeOverrideRow(idx)">
              <el-icon><Delete /></el-icon>
            </el-button>
          </div>
        </div>
      </section>

      <!-- Apache 下载服务器 -->
      <section class="surface-card group-card">
        <div class="group-head">
          <span class="group-icon amber"><el-icon><FolderOpened /></el-icon></span>
          <div>
            <div class="group-title">Apache 下载服务器</div>
            <div class="group-sub">Basic Auth 认证凭据</div>
          </div>
        </div>

        <el-form-item label="用户名">
          <el-input v-model="settings.apacheUsername" placeholder="Apache 用户名" />
        </el-form-item>
        <el-form-item label="密码">
          <el-input
            v-model="settings.apachePassword"
            type="password"
            show-password
            placeholder="显示 ******** 表示已保存，无需修改"
          />
        </el-form-item>
      </section>

      <!-- 下载性能配置 -->
      <section class="surface-card group-card">
        <div class="group-head">
          <span class="group-icon violet"><el-icon><Operation /></el-icon></span>
          <div>
            <div class="group-title">下载性能配置</div>
            <div class="group-sub">并发数、分片数与本地存储路径</div>
          </div>
        </div>

        <el-form-item label="保存路径">
          <el-input v-model="settings.downloadPath" placeholder="/srv/dfapp/downloads" />
        </el-form-item>
        <el-form-item label="最大并发下载数">
          <el-input-number v-model="settings.maxConcurrentDownloads" :min="1" :max="10" />
        </el-form-item>
        <el-form-item label="每文件分片数">
          <el-input-number v-model="settings.maxSegmentsPerFile" :min="1" :max="16" />
        </el-form-item>
        <el-form-item label="分片大小 (MB)">
          <el-input-number
            :model-value="Math.round(settings.segmentSize / 1024 / 1024)"
            :min="1"
            :max="64"
            @update:model-value="(v: number | undefined) => { if (v) settings.segmentSize = v * 1024 * 1024 }"
          />
        </el-form-item>
      </section>

      <!-- 管理访问与安全 -->
      <section class="surface-card group-card full-span">
        <div class="group-head">
          <span class="group-icon slate"><el-icon><Lock /></el-icon></span>
          <div>
            <div class="group-title">管理访问与安全</div>
            <div class="group-sub">修改管理页密码、监听地址与 API 令牌</div>
          </div>
        </div>

        <div class="security-split">
          <div>
            <el-form-item label="监听地址">
              <el-input v-model="settings.webServerBind" placeholder="127.0.0.1 或 0.0.0.0" />
            </el-form-item>
            <el-form-item label="Web 端口">
              <el-input-number v-model="settings.webServerPort" :min="1024" :max="65535" />
            </el-form-item>
            <el-form-item label="API 令牌">
              <el-input
                v-model="settings.managementToken"
                type="password"
                show-password
                placeholder="脚本调用 X-Management-Token 使用"
              />
            </el-form-item>
            <el-form-item label="开机自启">
              <el-switch v-model="settings.autoStart" />
            </el-form-item>
          </div>

          <div class="pwd-box">
            <div class="pwd-title">修改管理员登录密码</div>
            <el-input v-model="passwordForm.oldPassword" type="password" show-password placeholder="旧密码" />
            <el-input v-model="passwordForm.newPassword" type="password" show-password placeholder="新密码（至少 4 位）" />
            <el-input v-model="passwordForm.confirmPassword" type="password" show-password placeholder="确认新密码" />
            <el-button round :loading="changingPassword" @click="handleChangePassword">
              更新登录密码
            </el-button>
          </div>
        </div>
      </section>
    </el-form>

    <!-- 移动端显眼保存按钮 -->
    <div class="mobile-save-bar">
      <el-button type="primary" size="large" class="mobile-save-btn" :loading="saving" @click="handleSave">
        保存全部设置
      </el-button>
    </div>
  </div>
</template>

<style scoped>
.settings-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 16px;
}

.group-card {
  padding: 18px 20px 8px;
}

.full-span {
  grid-column: 1 / -1;
  padding-bottom: 18px;
}

.group-head {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-bottom: 16px;
}

.group-icon {
  width: 34px;
  height: 34px;
  border-radius: 10px;
  display: grid;
  place-items: center;
  flex-shrink: 0;
}

.group-icon.blue { background: #eff6ff; color: #2563eb; }
.group-icon.green { background: #ecfdf5; color: #10b981; }
.group-icon.amber { background: #fffbeb; color: #f59e0b; }
.group-icon.violet { background: #f5f3ff; color: #7c3aed; }
.group-icon.slate { background: #f1f5f9; color: #475569; }

.group-title {
  font-size: 15px;
  font-weight: 700;
  color: var(--text-primary);
}

.group-sub {
  font-size: 12px;
  color: var(--text-muted);
}

.inline-row,
.switch-row {
  display: flex;
  align-items: center;
  gap: 10px;
  flex-wrap: wrap;
}

.helper-text {
  font-size: 12px;
  color: var(--text-muted);
}

.override-section {
  margin-top: 6px;
  padding: 12px;
  border-radius: 12px;
  background: var(--bg-surface-muted);
  border: 1px solid var(--border-soft);
  margin-bottom: 14px;
}

.override-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  margin-bottom: 10px;
}

.override-label {
  font-size: 12.5px;
  font-weight: 600;
  color: var(--text-secondary);
}

.override-empty {
  font-size: 12px;
  color: var(--text-muted);
  text-align: center;
  padding: 8px 0;
}

.override-row {
  display: grid;
  grid-template-columns: minmax(0, 1.3fr) minmax(0, 1fr) auto;
  gap: 8px;
  align-items: center;
  margin-bottom: 8px;
}

.override-row:last-child {
  margin-bottom: 0;
}

.security-split {
  display: grid;
  grid-template-columns: minmax(0, 1.2fr) minmax(0, 1fr);
  gap: 20px;
  align-items: start;
}

.pwd-box {
  display: flex;
  flex-direction: column;
  gap: 10px;
  padding: 14px;
  border-radius: 14px;
  background: var(--bg-surface-muted);
  border: 1px solid var(--border-soft);
}

.pwd-title {
  font-size: 13px;
  font-weight: 600;
  color: var(--text-secondary);
}

.mobile-save-bar {
  display: none;
}

@media (max-width: 899px) {
  .desktop-only-header {
    display: none;
  }

  .settings-grid {
    grid-template-columns: 1fr;
    gap: 12px;
  }

  .group-card {
    padding: 15px 15px 6px;
  }

  .full-span {
    padding-bottom: 15px;
  }

  .security-split {
    grid-template-columns: 1fr;
    gap: 12px;
  }

  .override-row {
    grid-template-columns: 1fr auto;
  }

  .override-row > :first-child {
    grid-column: 1 / -1;
  }

  .mobile-save-bar {
    display: block;
    padding: 4px 0 8px;
  }

  .mobile-save-btn {
    width: 100%;
    height: 46px;
    border-radius: 14px;
    font-size: 15px;
    font-weight: 600;
    box-shadow: 0 8px 20px rgba(37, 99, 235, 0.24);
  }
}
</style>

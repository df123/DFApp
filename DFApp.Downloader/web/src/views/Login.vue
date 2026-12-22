<script setup lang="ts">
import { ref, onMounted } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { authApi, setAuthenticated, checkAuth } from '../api/downloader'
import { ElMessage } from 'element-plus'

const route = useRoute()
const router = useRouter()

const username = ref('admin')
const password = ref('')
const loading = ref(false)

const handleLogin = async () => {
  if (!username.value || !password.value) {
    ElMessage.warning('请输入用户名和密码')
    return
  }

  loading.value = true
  try {
    await authApi.login(username.value, password.value)
    setAuthenticated(true)
    const redirect = typeof route.query.redirect === 'string' && route.query.redirect.startsWith('/')
      ? route.query.redirect
      : '/dashboard'
    router.replace(redirect)
  } catch (e: any) {
    ElMessage.error(e?.response?.data?.message ?? '登录失败')
  } finally {
    loading.value = false
  }
}

onMounted(() => {
  checkAuth().then(ok => {
    if (ok) router.replace('/dashboard')
  })
})
</script>

<template>
  <div class="login-page">
    <div class="bg-orb orb-1"></div>
    <div class="bg-orb orb-2"></div>
    <div class="bg-grid"></div>

    <div class="login-card">
      <div class="login-head">
        <div class="login-logo">
          <el-icon :size="26"><Download /></el-icon>
        </div>
        <h1 class="login-title">DFApp Downloader</h1>
        <p class="login-sub">媒体自动下载与双路加速管理面板</p>
      </div>

      <el-form class="login-form" @submit.prevent="handleLogin">
        <div class="field-group">
          <label class="field-label" for="login-username">账号</label>
          <el-input
            id="login-username"
            v-model="username"
            placeholder="请输入用户名"
            size="large"
            autocomplete="username"
          >
            <template #prefix><el-icon><User /></el-icon></template>
          </el-input>
        </div>

        <div class="field-group">
          <label class="field-label" for="login-password">密码</label>
          <el-input
            id="login-password"
            v-model="password"
            type="password"
            placeholder="请输入密码"
            size="large"
            show-password
            autocomplete="current-password"
            @keyup.enter="handleLogin"
          >
            <template #prefix><el-icon><Lock /></el-icon></template>
          </el-input>
        </div>

        <el-button
          type="primary"
          size="large"
          class="login-submit"
          :loading="loading"
          @click="handleLogin"
        >
          登 录
        </el-button>
      </el-form>

      <p class="login-hint">默认管理员账号 admin，登录后可在系统设置中修改密码</p>
    </div>
  </div>
</template>

<style scoped>
.login-page {
  position: relative;
  min-height: 100dvh;
  padding: calc(env(safe-area-inset-top) + 24px) 16px calc(env(safe-area-inset-bottom) + 24px);
  display: flex;
  align-items: center;
  justify-content: center;
  overflow: hidden;
  background: linear-gradient(155deg, #eef4ff 0%, #f8fafc 45%, #edf6f3 100%);
}

.bg-orb {
  position: absolute;
  border-radius: 50%;
  filter: blur(60px);
  pointer-events: none;
  opacity: 0.6;
}

.orb-1 {
  width: 340px;
  height: 340px;
  background: #bfdbfe;
  top: -100px;
  left: -80px;
}

.orb-2 {
  width: 320px;
  height: 320px;
  background: #a7f3d0;
  bottom: -110px;
  right: -70px;
}

.bg-grid {
  position: absolute;
  inset: 0;
  background-image:
    linear-gradient(rgba(15, 23, 42, 0.03) 1px, transparent 1px),
    linear-gradient(90deg, rgba(15, 23, 42, 0.03) 1px, transparent 1px);
  background-size: 28px 28px;
  mask-image: radial-gradient(circle at center, #000 30%, transparent 78%);
  pointer-events: none;
}

.login-card {
  position: relative;
  z-index: 2;
  width: min(92vw, 396px);
  padding: 34px 28px 28px;
  border-radius: 24px;
  background: rgba(255, 255, 255, 0.86);
  backdrop-filter: saturate(180%) blur(24px);
  -webkit-backdrop-filter: saturate(180%) blur(24px);
  border: 1px solid rgba(255, 255, 255, 0.9);
  box-shadow: 0 20px 50px rgba(15, 23, 42, 0.09), 0 2px 6px rgba(15, 23, 42, 0.04);
}

.login-head {
  text-align: center;
  margin-bottom: 26px;
}

.login-logo {
  width: 56px;
  height: 56px;
  margin: 0 auto 14px;
  border-radius: 18px;
  display: grid;
  place-items: center;
  background: linear-gradient(135deg, #2563eb 0%, #3b82f6 100%);
  color: #fff;
  box-shadow: 0 12px 24px rgba(37, 99, 235, 0.3);
}

.login-title {
  font-size: 22px;
  font-weight: 700;
  color: var(--text-primary);
  letter-spacing: -0.02em;
}

.login-sub {
  margin-top: 6px;
  font-size: 13px;
  color: var(--text-secondary);
}

.login-form {
  display: flex;
  flex-direction: column;
  gap: 16px;
}

.field-group {
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.field-label {
  font-size: 13px;
  font-weight: 500;
  color: var(--text-secondary);
}

.login-submit {
  width: 100%;
  height: 46px;
  margin-top: 4px;
  border-radius: 12px;
  font-size: 15px;
  font-weight: 600;
  box-shadow: 0 8px 18px rgba(37, 99, 235, 0.25);
}

.login-hint {
  margin-top: 18px;
  text-align: center;
  font-size: 12px;
  color: var(--text-muted);
  line-height: 1.5;
}
</style>

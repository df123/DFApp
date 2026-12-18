<script setup lang="ts">
import { ref, reactive, onMounted, computed } from "vue";
import { Plus } from "lucide-vue-next";
import { http } from "@/utils/http";
import { authStore } from "@/stores/auth";
import AppModal from "@/components/ui/AppModal.vue";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { formatDateTime } from "@/utils/format";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";

const loading = ref(false);
const submitting = ref(false);
const passwordSubmitting = ref(false);
const dialogVisible = ref(false);
const passwordDialogVisible = ref(false);

const pagination = reactive({ pageSize: 10, currentPage: 1, total: 0 });
const tableData = ref<any[]>([]);

const formData = reactive({
  userName: "",
  email: "",
  password: "",
  isActive: true
});

const passwordFormData = reactive({
  userId: "",
  userName: "",
  currentPassword: "",
  newPassword: "",
  confirmPassword: ""
});

// 修改的是否为当前登录用户本人的密码（本人改密需要校验原密码）
const isSelfPasswordChange = computed(
  () =>
    passwordFormData.userName !== "" &&
    passwordFormData.userName === authStore.username
);

const currentEditId = ref<string | null>(null);
const dialogTitle = computed(() =>
  currentEditId.value ? "编辑用户" : "新增用户"
);

async function loadTableData() {
  loading.value = true;
  try {
    const result = await http.get<any>("/api/app/user-management", {
      params: {
        pageIndex: pagination.currentPage,
        pageSize: pagination.pageSize,
        sorting: "creationTime desc"
      }
    });
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载用户数据失败"));
  } finally {
    loading.value = false;
  }
}

function handleCreate() {
  currentEditId.value = null;
  Object.assign(formData, {
    userName: "",
    email: "",
    password: "",
    isActive: true
  });
  dialogVisible.value = true;
}

function handleEdit(row: any) {
  currentEditId.value = row.id;
  Object.assign(formData, {
    userName: row.userName,
    email: row.email,
    password: "",
    isActive: row.isActive
  });
  dialogVisible.value = true;
}

function handleChangePassword(row: any) {
  Object.assign(passwordFormData, {
    userId: row.id,
    userName: row.userName,
    currentPassword: "",
    newPassword: "",
    confirmPassword: ""
  });
  passwordDialogVisible.value = true;
}

async function handleDelete(row: any) {
  const ok = await confirmDialog({
    title: "删除确认",
    message: `确定要删除用户 “${row.userName}” 吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await http.delete(`/api/app/user-management/${row.id}`);
    toast.success("删除成功");
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除用户失败"));
  }
}

async function handleSubmit() {
  if (!formData.userName.trim() || formData.userName.length > 50) {
    toast.warning("请输入 1-50 字符的用户名");
    return;
  }
  if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(formData.email.trim())) {
    toast.warning("请输入正确的邮箱");
    return;
  }
  if (!currentEditId.value) {
    if (formData.password.length < 6 || formData.password.length > 100) {
      toast.warning("密码长度必须在 6-100 个字符之间");
      return;
    }
  }

  submitting.value = true;
  try {
    if (currentEditId.value) {
      await http.put(`/api/app/user-management/${currentEditId.value}`, {
        data: {
          userName: formData.userName,
          email: formData.email,
          isActive: formData.isActive
        }
      });
      toast.success("更新成功");
    } else {
      await http.post("/api/app/user-management", {
        data: {
          userName: formData.userName,
          email: formData.email,
          password: formData.password,
          isActive: formData.isActive
        }
      });
      toast.success("创建成功");
    }
    dialogVisible.value = false;
    loadTableData();
  } catch (error) {
    toast.error(extractErrorMessage(error, "保存用户失败"));
  } finally {
    submitting.value = false;
  }
}

async function handlePasswordSubmit() {
  if (isSelfPasswordChange.value && !passwordFormData.currentPassword) {
    toast.warning("修改本人密码必须输入原密码");
    return;
  }
  if (
    passwordFormData.newPassword.length < 6 ||
    passwordFormData.newPassword.length > 100
  ) {
    toast.warning("密码长度必须在 6-100 个字符之间");
    return;
  }
  if (passwordFormData.confirmPassword !== passwordFormData.newPassword) {
    toast.warning("两次输入的密码不一致");
    return;
  }

  passwordSubmitting.value = true;
  try {
    await http.post("/api/app/user-management/change-password", {
      data: {
        userId: passwordFormData.userId,
        currentPassword: passwordFormData.currentPassword || undefined,
        newPassword: passwordFormData.newPassword
      }
    });
    toast.success("密码修改成功");
    passwordDialogVisible.value = false;
  } catch (error) {
    toast.error(`修改密码失败: ${extractErrorMessage(error, "未知错误")}`);
  } finally {
    passwordSubmitting.value = false;
  }
}

onMounted(() => {
  loadTableData();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">用户管理</h1>
      <button
        v-permission="['DFApp.UserManagement.Create']"
        type="button"
        class="btn btn-primary btn-sm"
        @click="handleCreate"
      >
        <Plus class="h-4 w-4" />
        新增用户
      </button>
    </div>

    <div class="card-body">
      <AppLoading v-if="loading" />
      <AppEmpty v-else-if="tableData.length === 0" />

      <template v-else>
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>ID</th>
                <th>用户名</th>
                <th>邮箱</th>
                <th>是否激活</th>
                <th>创建时间</th>
                <th>修改时间</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="row.id">
                <td class="max-w-[160px] truncate font-mono text-xs">
                  {{ row.id }}
                </td>
                <td class="font-medium">{{ row.userName }}</td>
                <td>{{ row.email }}</td>
                <td>
                  <AppBadge :variant="row.isActive ? 'success' : 'neutral'">
                    {{ row.isActive ? "是" : "否" }}
                  </AppBadge>
                </td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.creationTime) }}
                </td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.lastModificationTime) }}
                </td>
                <td class="whitespace-nowrap text-right">
                  <button
                    v-permission="['DFApp.UserManagement.Update']"
                    type="button"
                    class="btn-link"
                    @click="handleEdit(row)"
                  >
                    编辑
                  </button>
                  <button
                    v-permission="['DFApp.UserManagement.ChangePassword']"
                    type="button"
                    class="btn-link ml-2 text-amber-600"
                    @click="handleChangePassword(row)"
                  >
                    修改密码
                  </button>
                  <button
                    v-permission="['DFApp.UserManagement.Delete']"
                    type="button"
                    class="btn-link-danger ml-2"
                    @click="handleDelete(row)"
                  >
                    删除
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>

        <AppPagination
          v-model:page="pagination.currentPage"
          v-model:page-size="pagination.pageSize"
          :total="pagination.total"
          @change="loadTableData"
        />
      </template>
    </div>

    <AppModal v-model="dialogVisible" :title="dialogTitle">
      <div class="space-y-4">
        <div>
          <label class="label">用户名 *</label>
          <input
            v-model="formData.userName"
            type="text"
            maxlength="50"
            placeholder="请输入用户名"
            class="input"
          />
        </div>
        <div>
          <label class="label">邮箱 *</label>
          <input
            v-model="formData.email"
            type="email"
            maxlength="256"
            placeholder="请输入邮箱"
            class="input"
          />
        </div>
        <div v-if="!currentEditId">
          <label class="label">密码 *</label>
          <input
            v-model="formData.password"
            type="password"
            maxlength="100"
            placeholder="请输入密码"
            class="input"
          />
        </div>
        <label class="inline-flex items-center gap-2 text-sm">
          <input
            v-model="formData.isActive"
            type="checkbox"
            class="h-4 w-4 accent-emerald-600"
          />
          是否激活
        </label>
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="dialogVisible = false"
        >
          取消
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="submitting"
          @click="handleSubmit"
        >
          确定
        </button>
      </template>
    </AppModal>

    <AppModal v-model="passwordDialogVisible" title="修改密码" width="sm">
      <div class="space-y-4">
        <div>
          <label class="label">用户名</label>
          <input
            :value="passwordFormData.userName"
            type="text"
            disabled
            class="input"
          />
        </div>
        <div v-if="isSelfPasswordChange">
          <label class="label">原密码</label>
          <input
            v-model="passwordFormData.currentPassword"
            type="password"
            maxlength="100"
            placeholder="请输入当前登录用户的原密码"
            class="input"
          />
        </div>
        <div>
          <label class="label">新密码</label>
          <input
            v-model="passwordFormData.newPassword"
            type="password"
            maxlength="100"
            placeholder="请输入新密码"
            class="input"
          />
        </div>
        <div>
          <label class="label">确认密码</label>
          <input
            v-model="passwordFormData.confirmPassword"
            type="password"
            maxlength="100"
            placeholder="请再次输入新密码"
            class="input"
          />
        </div>
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="passwordDialogVisible = false"
        >
          取消
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="passwordSubmitting"
          @click="handlePasswordSubmit"
        >
          确定
        </button>
      </template>
    </AppModal>
  </div>
</template>

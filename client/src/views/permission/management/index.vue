<script setup lang="ts">
import { ref, computed, onMounted } from "vue";
import { permissionApi, type PermissionGroupDto } from "@/api/permission";
import { roleApi, type RoleDto, type CreateRoleDto } from "@/api/role";
import {
  identityUserApi,
  type IdentityUserDto,
  type CreateIdentityUserDto
} from "@/api/identity-user";
import AppModal from "@/components/ui/AppModal.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";

const activeTab = ref<"role" | "user">("role");
const loading = ref(false);
const saving = ref(false);

const roles = ref<RoleDto[]>([]);
const users = ref<IdentityUserDto[]>([]);

// 权限对话框
const permissionDialogVisible = ref(false);
const currentProvider = ref<{
  name: string;
  displayName: string;
  type: "Role" | "User";
} | null>(null);
const permissionData = ref<{
  entityDisplayName: string;
  groups: PermissionGroupDto[];
} | null>(null);
const activeGroupTab = ref("");
const searchText = ref("");

// 角色编辑对话框
const roleDialogVisible = ref(false);
const isEditingRole = ref(false);
const roleForm = ref<CreateRoleDto & { id?: string }>({
  name: "",
  isDefault: false,
  isPublic: false
});

// 用户编辑对话框
const userDialogVisible = ref(false);
const isEditingUser = ref(false);
const userForm = ref<
  CreateIdentityUserDto & { id?: string; confirmPassword?: string }
>({
  userName: "",
  name: "",
  surname: "",
  email: "",
  phoneNumber: "",
  password: "",
  confirmPassword: "",
  roleNames: [],
  isActive: true
});

async function fetchRoles() {
  loading.value = true;
  try {
    roles.value = (await roleApi.getAllRoles()) || [];
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取角色列表失败"));
  } finally {
    loading.value = false;
  }
}

async function fetchUsers() {
  loading.value = true;
  try {
    users.value = (await identityUserApi.getAllUsers()) || [];
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取用户列表失败"));
  } finally {
    loading.value = false;
  }
}

function openCreateRoleDialog() {
  isEditingRole.value = false;
  roleForm.value = { name: "", isDefault: false, isPublic: false };
  roleDialogVisible.value = true;
}

function openEditRoleDialog(role: RoleDto) {
  isEditingRole.value = true;
  roleForm.value = {
    id: role.id,
    name: role.name,
    isDefault: role.isDefault || false,
    isPublic: role.isPublic || false
  };
  roleDialogVisible.value = true;
}

async function saveRole() {
  if (!roleForm.value.name.trim()) {
    toast.warning("请输入角色名称");
    return;
  }
  try {
    if (isEditingRole.value && roleForm.value.id) {
      await roleApi.updateRole(roleForm.value.id, {
        name: roleForm.value.name,
        isDefault: roleForm.value.isDefault,
        isPublic: roleForm.value.isPublic
      });
      toast.success("角色更新成功");
    } else {
      await roleApi.createRole({
        name: roleForm.value.name,
        isDefault: roleForm.value.isDefault,
        isPublic: roleForm.value.isPublic
      });
      toast.success("角色创建成功");
    }
    roleDialogVisible.value = false;
    fetchRoles();
  } catch (error) {
    toast.error(
      extractErrorMessage(
        error,
        isEditingRole.value ? "更新角色失败" : "创建角色失败"
      )
    );
  }
}

async function deleteRole(role: RoleDto) {
  const ok = await confirmDialog({
    title: "确认删除",
    message: `确定要删除角色 “${role.name}” 吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await roleApi.deleteRole(role.id);
    toast.success("角色删除成功");
    fetchRoles();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除角色失败"));
  }
}

function openCreateUserDialog() {
  isEditingUser.value = false;
  userForm.value = {
    userName: "",
    name: "",
    surname: "",
    email: "",
    phoneNumber: "",
    password: "",
    confirmPassword: "",
    roleNames: [],
    isActive: true
  };
  userDialogVisible.value = true;
}

function openEditUserDialog(user: IdentityUserDto) {
  isEditingUser.value = true;
  userForm.value = {
    id: user.id,
    userName: user.userName,
    name: user.name,
    surname: user.surname,
    email: user.email,
    phoneNumber: user.phoneNumber,
    roleNames: [...(user.roleNames || [])],
    isActive: user.isActive
  };
  userDialogVisible.value = true;
}

async function saveUser() {
  if (!userForm.value.userName?.trim() || !userForm.value.email?.trim()) {
    toast.warning("请填写用户名和邮箱");
    return;
  }
  if (!isEditingUser.value) {
    if (!userForm.value.password || userForm.value.password.length < 6) {
      toast.warning("密码长度至少 6 位");
      return;
    }
    if (userForm.value.password !== userForm.value.confirmPassword) {
      toast.warning("两次输入的密码不一致");
      return;
    }
  }

  try {
    if (isEditingUser.value && userForm.value.id) {
      await identityUserApi.updateUser(userForm.value.id, {
        userName: userForm.value.userName,
        name: userForm.value.name,
        surname: userForm.value.surname,
        email: userForm.value.email,
        phoneNumber: userForm.value.phoneNumber,
        roleNames: userForm.value.roleNames,
        isActive: userForm.value.isActive
      });
      toast.success("用户更新成功");
    } else {
      await identityUserApi.createUser({
        userName: userForm.value.userName,
        name: userForm.value.name,
        surname: userForm.value.surname,
        email: userForm.value.email,
        phoneNumber: userForm.value.phoneNumber,
        password: userForm.value.password,
        roleNames: userForm.value.roleNames,
        isActive: userForm.value.isActive
      });
      toast.success("用户创建成功");
    }
    userDialogVisible.value = false;
    fetchUsers();
  } catch (error) {
    toast.error(
      extractErrorMessage(
        error,
        isEditingUser.value ? "更新用户失败" : "创建用户失败"
      )
    );
  }
}

async function deleteUser(user: IdentityUserDto) {
  const ok = await confirmDialog({
    title: "确认删除",
    message: `确定要删除用户 “${user.userName}” 吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await identityUserApi.deleteUser(user.id);
    toast.success("用户删除成功");
    fetchUsers();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除用户失败"));
  }
}

async function openPermissionDialog(provider: {
  name: string;
  displayName: string;
  type: "Role" | "User";
}) {
  loading.value = true;
  try {
    currentProvider.value = provider;
    searchText.value = "";
    const data = await permissionApi.getPermissions(provider.type, provider.name);
    permissionData.value = data;
    activeGroupTab.value = data.groups?.[0]?.name || "";
    permissionDialogVisible.value = true;
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取权限列表失败"));
  } finally {
    loading.value = false;
  }
}

function closePermissionDialog() {
  permissionDialogVisible.value = false;
  currentProvider.value = null;
  permissionData.value = null;
  searchText.value = "";
}

async function savePermissions() {
  if (!permissionData.value || !currentProvider.value) return;
  const ok = await confirmDialog({
    title: "确认",
    message: "确定要保存权限更改吗？"
  });
  if (!ok) return;

  saving.value = true;
  try {
    const permissions: { name: string; isGranted: boolean }[] = [];
    permissionData.value.groups.forEach(group => {
      group.permissions.forEach(permission => {
        permissions.push({
          name: permission.name,
          isGranted: permission.isGranted
        });
      });
    });

    if (currentProvider.value.type === "Role") {
      await permissionApi.updateRolePermissions(
        currentProvider.value.name,
        permissions
      );
    } else {
      await permissionApi.updateUserPermissions(
        currentProvider.value.name,
        permissions
      );
    }
    toast.success("权限保存成功");
    closePermissionDialog();
  } catch (error) {
    toast.error(extractErrorMessage(error, "保存权限失败"));
  } finally {
    saving.value = false;
  }
}

function isPermissionDisabled(permission: any): boolean {
  if (!permission.isGranted) return false;
  if (!permission.grantedProviders || permission.grantedProviders.length === 0) {
    return false;
  }
  return permission.grantedProviders.every(
    (p: any) => p.providerName !== currentProvider.value?.type
  );
}

function enableParentPermission(group: PermissionGroupDto, parentName: string) {
  const parent = group.permissions.find(p => p.name === parentName);
  if (parent) {
    parent.isGranted = true;
    if (parent.parentName) {
      enableParentPermission(group, parent.parentName);
    }
  }
}

function disableChildPermissions(
  group: PermissionGroupDto,
  parentName: string
) {
  group.permissions.forEach(permission => {
    if (permission.parentName === parentName) {
      permission.isGranted = false;
      disableChildPermissions(group, permission.name);
    }
  });
}

function togglePermission(
  group: PermissionGroupDto,
  permissionName: string,
  granted: boolean
) {
  const permission = group.permissions.find(p => p.name === permissionName);
  if (permission && !isPermissionDisabled(permission)) {
    permission.isGranted = granted;
    if (granted && permission.parentName) {
      enableParentPermission(group, permission.parentName);
    }
    if (!granted) {
      disableChildPermissions(group, permissionName);
    }
  }
}

function toggleGroup(group: PermissionGroupDto, granted: boolean) {
  group.permissions.forEach(permission => {
    if (!isPermissionDisabled(permission)) {
      permission.isGranted = granted;
    }
  });
}

function toggleAllPermissions(granted: boolean) {
  if (!permissionData.value) return;
  permissionData.value.groups.forEach(group => toggleGroup(group, granted));
}

function getGroupGrantedCount(group: PermissionGroupDto): number {
  return group.permissions.filter(p => p.isGranted).length;
}

function getTotalGrantedCount(): number {
  if (!permissionData.value) return 0;
  return permissionData.value.groups.reduce(
    (sum, g) => sum + getGroupGrantedCount(g),
    0
  );
}

function getAllPermissionsCount(): number {
  if (!permissionData.value) return 0;
  return permissionData.value.groups.reduce(
    (sum, g) => sum + g.permissions.length,
    0
  );
}

function isGroupAllGranted(group: PermissionGroupDto): boolean {
  return group.permissions.every(p => p.isGranted);
}

const filteredGroups = computed(() => {
  if (!permissionData.value) return [];
  const search = searchText.value.toLowerCase().trim();
  if (!search) return permissionData.value.groups;
  return permissionData.value.groups.map(group => ({
    ...group,
    permissions: group.permissions.filter(
      p =>
        p.displayName.toLowerCase().includes(search) ||
        p.name.toLowerCase().includes(search)
    )
  }));
});

const currentGroup = computed(
  () =>
    filteredGroups.value.find(g => g.name === activeGroupTab.value) ||
    filteredGroups.value[0]
);

function getPermissionDisplayName(permission: any): string {
  if (!isPermissionDisabled(permission)) return permission.displayName;
  const otherProviders = (permission.grantedProviders || [])
    .filter((p: any) => p.providerName !== currentProvider.value?.type)
    .map((p: any) => {
      if (p.providerName === "Role") return `角色: ${p.providerKey}`;
      if (p.providerName === "User") return "用户";
      return p.providerName;
    });
  return otherProviders.length > 0
    ? `${permission.displayName} (通过 ${otherProviders.join(", ")} 授予)`
    : permission.displayName;
}

function getPermissionDepth(
  group: PermissionGroupDto,
  permissionName: string
): number {
  const permission = group.permissions.find(p => p.name === permissionName);
  if (!permission) return 0;
  let depth = 0;
  let current = permission;
  while (current.parentName) {
    depth++;
    const parent = group.permissions.find(p => p.name === current.parentName);
    if (!parent) break;
    current = parent;
  }
  return depth;
}

onMounted(() => {
  fetchRoles();
  fetchUsers();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">权限管理</h1>
      <div class="inline-flex rounded-lg border border-slate-200 p-0.5">
        <button
          type="button"
          :class="[
            'rounded-md px-3 py-1 text-xs font-medium',
            activeTab === 'role'
              ? 'bg-emerald-600 text-white'
              : 'text-slate-600'
          ]"
          @click="activeTab = 'role'"
        >
          角色管理
        </button>
        <button
          type="button"
          :class="[
            'rounded-md px-3 py-1 text-xs font-medium',
            activeTab === 'user'
              ? 'bg-emerald-600 text-white'
              : 'text-slate-600'
          ]"
          @click="activeTab = 'user'"
        >
          用户管理
        </button>
      </div>
    </div>

    <div class="card-body space-y-4">
      <AppLoading v-if="loading && roles.length === 0 && users.length === 0" />

      <template v-else-if="activeTab === 'role'">
        <div class="flex justify-end">
          <button
            type="button"
            class="btn btn-primary btn-sm"
            @click="openCreateRoleDialog"
          >
            新增角色
          </button>
        </div>

        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>角色名称</th>
                <th>是否默认</th>
                <th>是否公开</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in roles" :key="row.id">
                <td class="font-medium">{{ row.name }}</td>
                <td>
                  <AppBadge :variant="row.isDefault ? 'success' : 'neutral'">
                    {{ row.isDefault ? "是" : "否" }}
                  </AppBadge>
                </td>
                <td>
                  <AppBadge :variant="row.isPublic ? 'success' : 'neutral'">
                    {{ row.isPublic ? "是" : "否" }}
                  </AppBadge>
                </td>
                <td class="whitespace-nowrap text-right">
                  <button
                    type="button"
                    class="btn-link"
                    @click="
                      openPermissionDialog({
                        name: row.name,
                        displayName: row.name,
                        type: 'Role'
                      })
                    "
                  >
                    管理权限
                  </button>
                  <button
                    type="button"
                    class="btn-link ml-2"
                    @click="openEditRoleDialog(row)"
                  >
                    编辑
                  </button>
                  <button
                    type="button"
                    class="btn-link-danger ml-2"
                    @click="deleteRole(row)"
                  >
                    删除
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </template>

      <template v-else>
        <div class="flex justify-end">
          <button
            type="button"
            class="btn btn-primary btn-sm"
            @click="openCreateUserDialog"
          >
            新增用户
          </button>
        </div>

        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>用户名</th>
                <th>姓名</th>
                <th>邮箱</th>
                <th>角色</th>
                <th>状态</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in users" :key="row.id">
                <td class="font-medium">{{ row.userName }}</td>
                <td>
                  {{
                    row.name || row.surname
                      ? `${row.name || ""} ${row.surname || ""}`.trim()
                      : "-"
                  }}
                </td>
                <td>{{ row.email }}</td>
                <td>
                  <div class="flex flex-wrap gap-1">
                    <AppBadge
                      v-for="roleName in row.roleNames || []"
                      :key="roleName"
                      variant="primary"
                    >
                      {{ roleName }}
                    </AppBadge>
                    <span
                      v-if="!row.roleNames || row.roleNames.length === 0"
                      class="text-slate-400"
                      >-</span
                    >
                  </div>
                </td>
                <td>
                  <AppBadge :variant="row.isActive ? 'success' : 'danger'">
                    {{ row.isActive ? "激活" : "禁用" }}
                  </AppBadge>
                </td>
                <td class="whitespace-nowrap text-right">
                  <button
                    type="button"
                    class="btn-link"
                    @click="
                      openPermissionDialog({
                        name: row.id,
                        displayName: row.userName,
                        type: 'User'
                      })
                    "
                  >
                    管理权限
                  </button>
                  <button
                    type="button"
                    class="btn-link ml-2"
                    @click="openEditUserDialog(row)"
                  >
                    编辑
                  </button>
                  <button
                    type="button"
                    class="btn-link-danger ml-2"
                    @click="deleteUser(row)"
                  >
                    删除
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </template>
    </div>

    <AppModal
      v-model="roleDialogVisible"
      :title="isEditingRole ? '编辑角色' : '新增角色'"
      width="sm"
    >
      <div class="space-y-4">
        <div>
          <label class="label">角色名称 *</label>
          <input
            v-model="roleForm.name"
            type="text"
            placeholder="请输入角色名称"
            class="input"
          />
        </div>
        <div class="flex gap-6 text-sm">
          <label class="inline-flex items-center gap-2">
            <input
              v-model="roleForm.isDefault"
              type="checkbox"
              class="h-4 w-4 accent-emerald-600"
            />
            是否默认
          </label>
          <label class="inline-flex items-center gap-2">
            <input
              v-model="roleForm.isPublic"
              type="checkbox"
              class="h-4 w-4 accent-emerald-600"
            />
            是否公开
          </label>
        </div>
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="roleDialogVisible = false"
        >
          取消
        </button>
        <button type="button" class="btn btn-primary" @click="saveRole">
          保存
        </button>
      </template>
    </AppModal>

    <AppModal
      v-model="userDialogVisible"
      :title="isEditingUser ? '编辑用户' : '新增用户'"
    >
      <div class="space-y-4">
        <div>
          <label class="label">用户名 *</label>
          <input
            v-model="userForm.userName"
            type="text"
            placeholder="请输入用户名"
            class="input"
          />
        </div>
        <div class="grid grid-cols-2 gap-3">
          <div>
            <label class="label">姓名</label>
            <input
              v-model="userForm.name"
              type="text"
              placeholder="请输入姓名"
              class="input"
            />
          </div>
          <div>
            <label class="label">姓氏</label>
            <input
              v-model="userForm.surname"
              type="text"
              placeholder="请输入姓氏"
              class="input"
            />
          </div>
        </div>
        <div>
          <label class="label">邮箱地址 *</label>
          <input
            v-model="userForm.email"
            type="email"
            placeholder="请输入邮箱地址"
            class="input"
          />
        </div>
        <div>
          <label class="label">手机号</label>
          <input
            v-model="userForm.phoneNumber"
            type="text"
            placeholder="请输入手机号"
            class="input"
          />
        </div>
        <template v-if="!isEditingUser">
          <div>
            <label class="label">密码 *</label>
            <input
              v-model="userForm.password"
              type="password"
              placeholder="请输入密码"
              class="input"
            />
          </div>
          <div>
            <label class="label">确认密码 *</label>
            <input
              v-model="userForm.confirmPassword"
              type="password"
              placeholder="请再次输入密码"
              class="input"
            />
          </div>
        </template>
        <div>
          <label class="label">角色</label>
          <div class="flex flex-wrap gap-3 pt-1 text-sm">
            <label
              v-for="role in roles"
              :key="role.name"
              class="inline-flex items-center gap-1.5"
            >
              <input
                v-model="userForm.roleNames"
                type="checkbox"
                :value="role.name"
                class="h-4 w-4 accent-emerald-600"
              />
              {{ role.name }}
            </label>
          </div>
        </div>
        <label class="inline-flex items-center gap-2 text-sm">
          <input
            v-model="userForm.isActive"
            type="checkbox"
            class="h-4 w-4 accent-emerald-600"
          />
          账号激活
        </label>
      </div>
      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="userDialogVisible = false"
        >
          取消
        </button>
        <button type="button" class="btn btn-primary" @click="saveUser">
          保存
        </button>
      </template>
    </AppModal>

    <AppModal
      v-model="permissionDialogVisible"
      :title="`权限管理 - ${currentProvider?.displayName || ''}`"
      width="2xl"
    >
      <div v-if="permissionData" class="space-y-4">
        <div
          class="flex flex-wrap items-center justify-between gap-3 rounded-xl bg-slate-50 p-3"
        >
          <input
            v-model="searchText"
            type="text"
            placeholder="搜索权限..."
            class="input max-w-xs"
          />
          <label class="inline-flex items-center gap-2 text-sm font-medium">
            <input
              type="checkbox"
              class="h-4 w-4 accent-emerald-600"
              :checked="
                getTotalGrantedCount() > 0 &&
                getTotalGrantedCount() === getAllPermissionsCount()
              "
              @change="
                toggleAllPermissions(
                  ($event.target as HTMLInputElement).checked
                )
              "
            />
            全选所有权限（已选 {{ getTotalGrantedCount() }}）
          </label>
        </div>

        <div class="no-scrollbar flex gap-1.5 overflow-x-auto pb-1">
          <button
            v-for="group in filteredGroups"
            :key="group.name"
            type="button"
            :class="[
              'shrink-0 rounded-lg px-3 py-1.5 text-xs font-medium',
              (currentGroup?.name || '') === group.name
                ? 'bg-emerald-600 text-white'
                : 'bg-slate-100 text-slate-600 hover:bg-slate-200'
            ]"
            @click="activeGroupTab = group.name"
          >
            {{ group.displayName }} ({{ getGroupGrantedCount(group) }})
          </button>
        </div>

        <div
          v-if="currentGroup"
          class="rounded-xl border border-slate-200 p-4"
        >
          <div class="border-b border-slate-100 pb-3">
            <label class="inline-flex items-center gap-2 text-sm font-semibold">
              <input
                type="checkbox"
                class="h-4 w-4 accent-emerald-600"
                :checked="isGroupAllGranted(currentGroup)"
                @change="
                  toggleGroup(
                    currentGroup,
                    ($event.target as HTMLInputElement).checked
                  )
                "
              />
              全选本分组
            </label>
          </div>
          <div class="mt-2 max-h-96 divide-y divide-slate-100 overflow-y-auto">
            <div
              v-for="permission in currentGroup.permissions"
              :key="permission.name"
              class="py-2 text-sm"
              :style="{
                paddingLeft: `${getPermissionDepth(currentGroup, permission.name) * 20}px`
              }"
            >
              <label
                :class="[
                  'inline-flex items-center gap-2',
                  isPermissionDisabled(permission)
                    ? 'text-slate-400 italic'
                    : 'text-slate-800'
                ]"
              >
                <input
                  type="checkbox"
                  class="h-4 w-4 accent-emerald-600"
                  :checked="permission.isGranted"
                  :disabled="isPermissionDisabled(permission)"
                  @change="
                    togglePermission(
                      currentGroup,
                      permission.name,
                      ($event.target as HTMLInputElement).checked
                    )
                  "
                />
                {{ getPermissionDisplayName(permission) }}
              </label>
            </div>
          </div>
        </div>
      </div>

      <template #footer>
        <button
          type="button"
          class="btn btn-secondary"
          @click="closePermissionDialog"
        >
          取消
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="saving"
          @click="savePermissions"
        >
          {{ saving ? "保存中..." : "保存" }}
        </button>
      </template>
    </AppModal>
  </div>
</template>

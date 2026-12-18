<script setup lang="ts">
import { ref, reactive, onMounted } from "vue";
import { lotteryResultApi } from "@/api/lottery";
import type { LotteryResultDto } from "@/types/business";
import type { PagedRequestDto, PagedResultDto } from "@/types/api";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { confirmDialog } from "@/utils/confirm";
import { formatDateTime } from "@/utils/format";

const tableData = ref<LotteryResultDto[]>([]);
const loading = ref(false);
const totalCount = ref(0);
const currentPage = ref(1);
const pageSize = ref(10);

const sortParams = reactive({
  sortBy: "creationTime",
  sortOrder: "desc"
});

async function fetchLotteryResults() {
  loading.value = true;
  try {
    const params: PagedRequestDto = {
      pageIndex: currentPage.value,
      pageSize: pageSize.value,
      sorting: `${sortParams.sortBy} ${sortParams.sortOrder}`
    };
    const result: PagedResultDto<LotteryResultDto> =
      await lotteryResultApi.getLotteryResults(params);
    tableData.value = result.items || [];
    totalCount.value = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取彩票结果失败"));
  } finally {
    loading.value = false;
  }
}

function toggleSort(field: string) {
  if (sortParams.sortBy === field) {
    sortParams.sortOrder = sortParams.sortOrder === "asc" ? "desc" : "asc";
  } else {
    sortParams.sortBy = field;
    sortParams.sortOrder = "desc";
  }
  fetchLotteryResults();
}

async function handleDelete(row: LotteryResultDto) {
  const ok = await confirmDialog({
    title: "确认删除",
    message: `确定要删除期号为 ${row.code} 的彩票结果吗？`,
    danger: true
  });
  if (!ok) return;

  try {
    await lotteryResultApi.deleteLotteryResult(row.id);
    toast.success("删除成功");
    fetchLotteryResults();
  } catch (error) {
    toast.error(extractErrorMessage(error, "删除失败"));
  }
}

onMounted(() => {
  fetchLotteryResults();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">开奖结果</h1>
    </div>

    <div class="card-body">
      <AppLoading v-if="loading" />
      <AppEmpty v-else-if="tableData.length === 0" />

      <template v-else>
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th class="cursor-pointer" @click="toggleSort('id')">ID</th>
                <th class="cursor-pointer" @click="toggleSort('code')">期号</th>
                <th class="cursor-pointer" @click="toggleSort('name')">
                  彩票名称
                </th>
                <th>蓝球号码</th>
                <th>红球号码</th>
                <th class="cursor-pointer" @click="toggleSort('date')">
                  开奖日期
                </th>
                <th class="cursor-pointer" @click="toggleSort('creationTime')">
                  创建时间
                </th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in tableData" :key="row.id">
                <td>{{ row.id }}</td>
                <td class="font-medium">{{ row.code }}</td>
                <td>{{ row.name }}</td>
                <td class="font-semibold text-sky-600">{{ row.blue || "-" }}</td>
                <td class="font-semibold text-rose-600">{{ row.red }}</td>
                <td class="whitespace-nowrap">{{ row.date }}</td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.creationTime) }}
                </td>
                <td class="text-right">
                  <button
                    v-permission="['DFApp.Lottery.Delete']"
                    type="button"
                    class="btn-link-danger"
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
          v-model:page="currentPage"
          v-model:page-size="pageSize"
          :total="totalCount"
          @change="fetchLotteryResults"
        />
      </template>
    </div>
  </div>
</template>

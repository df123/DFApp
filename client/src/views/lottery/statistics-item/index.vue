<script setup lang="ts">
import { ref, reactive, onMounted } from "vue";
import { Search, RefreshCw } from "lucide-vue-next";
import { lotteryApi } from "@/api/lottery";
import type {
  StatisticsWinItemDto,
  StatisticsWinItemRequestDto
} from "@/types/business";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";

const loading = ref(false);
const filter = reactive({
  purchasedPeriod: "",
  winningPeriod: "",
  lotteryType: "双色球"
});
const pagination = reactive({ pageSize: 10, currentPage: 1, total: 0 });
const dataSource = ref<StatisticsWinItemDto[]>([]);

async function loadTableData() {
  loading.value = true;
  try {
    const params: StatisticsWinItemRequestDto = {
      pageIndex: pagination.currentPage,
      pageSize: pagination.pageSize,
      ...filter
    };
    const response = await lotteryApi.getStatisticsWinItem(params);
    dataSource.value = response.items || [];
    pagination.total = response.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取彩票统计项数据失败"));
  } finally {
    loading.value = false;
  }
}

function handleFilterChange() {
  pagination.currentPage = 1;
  loadTableData();
}

function handleReset() {
  filter.purchasedPeriod = "";
  filter.winningPeriod = "";
  filter.lotteryType = "双色球";
  pagination.currentPage = 1;
  loadTableData();
}

onMounted(() => {
  loadTableData();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">彩票统计项</h1>
    </div>

    <div class="card-body space-y-4">
      <div class="grid grid-cols-1 gap-2.5 sm:grid-cols-2 lg:grid-cols-4">
        <select v-model="filter.lotteryType" class="select">
          <option value="双色球">双色球</option>
          <option value="快乐8">快乐8</option>
        </select>
        <input
          v-model="filter.purchasedPeriod"
          type="text"
          placeholder="请输入购买期号"
          class="input"
          @keyup.enter="handleFilterChange"
        />
        <input
          v-model="filter.winningPeriod"
          type="text"
          placeholder="请输入开奖期号"
          class="input"
          @keyup.enter="handleFilterChange"
        />
        <div class="flex gap-2">
          <button
            type="button"
            class="btn btn-primary flex-1"
            @click="handleFilterChange"
          >
            <Search class="h-4 w-4" />
            搜索
          </button>
          <button type="button" class="btn btn-secondary" @click="handleReset">
            <RefreshCw class="h-4 w-4" />
            重置
          </button>
        </div>
      </div>

      <AppLoading v-if="loading" />
      <AppEmpty v-else-if="dataSource.length === 0" />

      <template v-else>
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>期号</th>
                <th>中奖期号</th>
                <th>购买号码</th>
                <th>中奖号码</th>
                <th class="text-right">中奖金额</th>
              </tr>
            </thead>
            <tbody>
              <tr
                v-for="(row, idx) in dataSource"
                :key="`${row.code}-${row.winCode}-${idx}`"
              >
                <td class="font-medium">{{ row.code }}</td>
                <td>{{ row.winCode }}</td>
                <td>{{ row.buyLotteryString }}</td>
                <td>{{ row.winLotteryString }}</td>
                <td
                  class="text-right font-semibold"
                  :class="row.winAmount > 0 ? 'text-rose-600' : 'text-slate-400'"
                >
                  {{ row.winAmount > 0 ? `¥${row.winAmount.toLocaleString()}` : "-" }}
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
  </div>
</template>

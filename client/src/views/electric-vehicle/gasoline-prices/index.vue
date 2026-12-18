<script setup lang="ts">
import { ref, onMounted } from "vue";
import { RefreshCw } from "lucide-vue-next";
import { gasolinePriceApi } from "@/api/electric-vehicle";
import type { GasolinePriceDto } from "@/types/api";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";
import { formatDate, formatDateTime } from "@/utils/format";

const provinces = [
  "北京",
  "上海",
  "广东",
  "山东",
  "浙江",
  "江苏",
  "河北",
  "河南",
  "湖北",
  "湖南",
  "四川",
  "重庆"
];

const province = ref("");
const startDate = ref("");
const endDate = ref("");

const priceList = ref<GasolinePriceDto[]>([]);
const loading = ref(false);
const refreshing = ref(false);
const currentPage = ref(1);
const pageSize = ref(20);
const total = ref(0);

async function loadPrices() {
  loading.value = true;
  try {
    const params: any = {
      pageIndex: currentPage.value,
      pageSize: pageSize.value
    };
    if (province.value) params.province = province.value;
    if (startDate.value) params.startDate = new Date(startDate.value).toISOString();
    if (endDate.value) params.endDate = new Date(endDate.value).toISOString();

    const result = await gasolinePriceApi.getPrices(params);
    priceList.value = result.items || [];
    total.value = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载油价失败"));
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  currentPage.value = 1;
  loadPrices();
}

async function handleRefresh() {
  refreshing.value = true;
  try {
    await gasolinePriceApi.refreshPrices();
    toast.success("油价刷新成功");
    loadPrices();
  } catch (error) {
    toast.error(extractErrorMessage(error, "刷新油价失败"));
  } finally {
    refreshing.value = false;
  }
}

function formatPrice(price?: number | null) {
  if (price === undefined || price === null) return "-";
  return `¥${price.toFixed(2)}/升`;
}

onMounted(() => {
  loadPrices();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">油价列表</h1>
      <button
        type="button"
        class="btn btn-primary btn-sm"
        :disabled="refreshing"
        @click="handleRefresh"
      >
        <RefreshCw class="h-4 w-4" :class="{ 'animate-spin': refreshing }" />
        刷新油价
      </button>
    </div>

    <div class="card-body space-y-4">
      <div class="flex flex-wrap items-center gap-2.5">
        <select v-model="province" class="select w-36" @change="handleSearch">
          <option value="">全部省份</option>
          <option v-for="p in provinces" :key="p" :value="p">{{ p }}</option>
        </select>
        <input
          v-model="startDate"
          type="date"
          class="input w-40"
          @change="handleSearch"
        />
        <span class="text-xs text-slate-400">至</span>
        <input
          v-model="endDate"
          type="date"
          class="input w-40"
          @change="handleSearch"
        />
      </div>

      <AppLoading v-if="loading" />
      <AppEmpty v-else-if="priceList.length === 0" />

      <template v-else>
        <div class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>省份</th>
                <th>日期</th>
                <th class="text-right">0号柴油</th>
                <th class="text-right">89号</th>
                <th class="text-right">90号</th>
                <th class="text-right">92号</th>
                <th class="text-right">93号</th>
                <th class="text-right">95号</th>
                <th class="text-right">97号</th>
                <th class="text-right">98号</th>
                <th>创建时间</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="row in priceList" :key="row.id">
                <td class="font-medium text-slate-900">{{ row.province }}</td>
                <td class="whitespace-nowrap">{{ formatDate(row.date) }}</td>
                <td class="text-right">{{ formatPrice(row.price0H) }}</td>
                <td class="text-right">{{ formatPrice(row.price89H) }}</td>
                <td class="text-right">{{ formatPrice(row.price90H) }}</td>
                <td class="text-right">{{ formatPrice(row.price92H) }}</td>
                <td class="text-right">{{ formatPrice(row.price93H) }}</td>
                <td class="text-right font-semibold text-emerald-700">
                  {{ formatPrice(row.price95H) }}
                </td>
                <td class="text-right">{{ formatPrice(row.price97H) }}</td>
                <td class="text-right">{{ formatPrice(row.price98H) }}</td>
                <td class="whitespace-nowrap text-xs text-slate-500">
                  {{ formatDateTime(row.creationTime) }}
                </td>
              </tr>
            </tbody>
          </table>
        </div>

        <AppPagination
          v-model:page="currentPage"
          v-model:page-size="pageSize"
          :total="total"
          @change="loadPrices"
        />
      </template>
    </div>
  </div>
</template>

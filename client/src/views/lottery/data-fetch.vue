<script setup lang="ts">
import { ref, reactive, onMounted } from "vue";
import { lotteryDataFetchApi } from "@/api/lotteryDataFetch";
import type {
  LotteryDataFetchRequestDto,
  LotteryDataFetchResponseDto
} from "@/api/lotteryDataFetch";
import AppModal from "@/components/ui/AppModal.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import { toast, extractErrorMessage } from "@/utils/toast";

const formData = reactive<LotteryDataFetchRequestDto>({
  dayStart: "",
  dayEnd: "",
  pageNo: 1,
  lotteryType: "ssq",
  saveToDatabase: false
});

const ssqLoading = ref(false);
const kl8Loading = ref(false);
const ssqTestLoading = ref(false);
const kl8TestLoading = ref(false);
const customLoading = ref(false);
const triggerLoading = ref(false);

const resultList = ref<any[]>([]);
const detailDialogVisible = ref(false);
const currentDetail = ref<any>({});

function addResult(
  type: string,
  lotteryType: string,
  result: LotteryDataFetchResponseDto
) {
  resultList.value.unshift({
    time: new Date().toLocaleString(),
    type,
    lotteryType,
    success: result.success,
    message: result.message,
    dataCount: result.data?.total || 0,
    savedCount: result.savedCount,
    responseTime: result.responseTime,
    statusCode: result.statusCode,
    requestUrl: result.requestUrl,
    data: result.data,
    dataPreview: result.data
      ? `${JSON.stringify(result.data, null, 2).substring(0, 1000)}...`
      : ""
  });
  if (resultList.value.length > 50) {
    resultList.value = resultList.value.slice(0, 50);
  }
}

async function triggerResultJob() {
  triggerLoading.value = true;
  try {
    const result = await lotteryDataFetchApi.triggerResultJob();
    addResult("手动触发补数任务", "ssq+kl8", result);
    toast.success(result.message || "已触发补数任务");
  } catch (error) {
    toast.error(extractErrorMessage(error, "触发补数任务失败"));
  } finally {
    triggerLoading.value = false;
  }
}

async function fetchSSQLatest() {
  ssqLoading.value = true;
  try {
    const result = await lotteryDataFetchApi.fetchSSQLatestData();
    addResult("获取双色球最新数据", "ssq", result);
    toast.success("双色球最新数据获取完成");
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取双色球最新数据失败"));
  } finally {
    ssqLoading.value = false;
  }
}

async function fetchKL8Latest() {
  kl8Loading.value = true;
  try {
    const result = await lotteryDataFetchApi.fetchKL8LatestData();
    addResult("获取快乐8最新数据", "kl8", result);
    toast.success("快乐8最新数据获取完成");
  } catch (error) {
    toast.error(extractErrorMessage(error, "获取快乐8最新数据失败"));
  } finally {
    kl8Loading.value = false;
  }
}

async function testSSQConnection() {
  ssqTestLoading.value = true;
  try {
    const result = await lotteryDataFetchApi.testLotteryApiConnection("ssq");
    addResult("测试双色球API连接", "ssq", result);
    toast.success("双色球API连接测试完成");
  } catch (error) {
    toast.error(extractErrorMessage(error, "测试双色球API连接失败"));
  } finally {
    ssqTestLoading.value = false;
  }
}

async function testKL8Connection() {
  kl8TestLoading.value = true;
  try {
    const result = await lotteryDataFetchApi.testLotteryApiConnection("kl8");
    addResult("测试快乐8API连接", "kl8", result);
    toast.success("快乐8API连接测试完成");
  } catch (error) {
    toast.error(extractErrorMessage(error, "测试快乐8API连接失败"));
  } finally {
    kl8TestLoading.value = false;
  }
}

async function fetchCustomData() {
  if (!formData.dayStart || !formData.dayEnd) {
    toast.warning("请选择开始日期和结束日期");
    return;
  }
  customLoading.value = true;
  try {
    const result = await lotteryDataFetchApi.fetchLotteryData(formData);
    addResult("自定义数据获取", formData.lotteryType, result);
    toast.success("自定义数据获取完成");
  } catch (error) {
    toast.error(extractErrorMessage(error, "自定义数据获取失败"));
  } finally {
    customLoading.value = false;
  }
}

function showDetail(row: any) {
  currentDetail.value = { ...row };
  detailDialogVisible.value = true;
}

onMounted(() => {
  const today = new Date();
  const yesterday = new Date(today);
  yesterday.setDate(yesterday.getDate() - 1);
  formData.dayStart = yesterday.toISOString().split("T")[0];
  formData.dayEnd = today.toISOString().split("T")[0];
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">彩票数据获取测试</h1>
    </div>

    <div class="card-body space-y-6">
      <div class="space-y-2">
        <button
          type="button"
          class="btn btn-danger w-full"
          :disabled="triggerLoading"
          @click="triggerResultJob"
        >
          {{
            triggerLoading
              ? "触发中..."
              : "立即补数（等同每晚 23:00 定时任务：双色球 + 快乐8 自动续抓到今天）"
          }}
        </button>
        <p class="text-center text-xs text-slate-400">
          后台执行，断档较多时约需 1~3 分钟；执行中重复点击会被自动跳过
        </p>
      </div>

      <div class="grid grid-cols-2 gap-2.5 lg:grid-cols-4">
        <button
          type="button"
          class="btn btn-primary"
          :disabled="ssqLoading"
          @click="fetchSSQLatest"
        >
          获取双色球最新数据
        </button>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="kl8Loading"
          @click="fetchKL8Latest"
        >
          获取快乐8最新数据
        </button>
        <button
          type="button"
          class="btn btn-warning"
          :disabled="ssqTestLoading"
          @click="testSSQConnection"
        >
          测试双色球API连接
        </button>
        <button
          type="button"
          class="btn btn-secondary"
          :disabled="kl8TestLoading"
          @click="testKL8Connection"
        >
          测试快乐8API连接
        </button>
      </div>

      <div class="rounded-xl border border-slate-200 p-4">
        <h2 class="mb-3 text-sm font-semibold text-slate-800">自定义查询</h2>
        <div class="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <div>
            <label class="label">彩票类型</label>
            <select v-model="formData.lotteryType" class="select">
              <option value="ssq">双色球</option>
              <option value="kl8">快乐8</option>
            </select>
          </div>
          <div>
            <label class="label">页码</label>
            <input
              v-model.number="formData.pageNo"
              type="number"
              min="1"
              max="100"
              class="input"
            />
          </div>
          <div>
            <label class="label">开始日期</label>
            <input v-model="formData.dayStart" type="date" class="input" />
          </div>
          <div>
            <label class="label">结束日期</label>
            <input v-model="formData.dayEnd" type="date" class="input" />
          </div>
        </div>
        <div class="mt-3 flex flex-wrap items-center justify-between gap-3">
          <label class="inline-flex items-center gap-2 text-sm text-slate-600">
            <input
              v-model="formData.saveToDatabase"
              type="checkbox"
              class="h-4 w-4 accent-emerald-600"
            />
            保存到数据库（开启后将自动保存获取到的数据）
          </label>
          <button
            type="button"
            class="btn btn-primary"
            :disabled="customLoading"
            @click="fetchCustomData"
          >
            {{ customLoading ? "获取中..." : "开始获取数据" }}
          </button>
        </div>
      </div>

      <div>
        <h2 class="mb-3 text-sm font-semibold text-slate-800">获取结果</h2>
        <AppEmpty v-if="resultList.length === 0" text="暂无执行记录" />
        <div v-else class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>时间</th>
                <th>操作类型</th>
                <th>彩票类型</th>
                <th>状态</th>
                <th>消息</th>
                <th>数据/保存</th>
                <th>耗时</th>
                <th>HTTP</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="(row, i) in resultList" :key="i">
                <td class="whitespace-nowrap text-xs">{{ row.time }}</td>
                <td>{{ row.type }}</td>
                <td>{{ row.lotteryType }}</td>
                <td>
                  <AppBadge :variant="row.success ? 'success' : 'danger'">
                    {{ row.success ? "成功" : "失败" }}
                  </AppBadge>
                </td>
                <td class="max-w-xs truncate">{{ row.message }}</td>
                <td>{{ row.dataCount }} / {{ row.savedCount }}</td>
                <td>{{ row.responseTime }}ms</td>
                <td>{{ row.statusCode }}</td>
                <td class="text-right">
                  <button
                    type="button"
                    class="btn-link"
                    @click="showDetail(row)"
                  >
                    查看详情
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </div>

    <AppModal v-model="detailDialogVisible" title="请求详情" width="xl">
      <div class="space-y-4 text-sm">
        <div class="grid grid-cols-2 gap-3 rounded-xl bg-slate-50 p-3.5">
          <div>请求时间：{{ currentDetail.time }}</div>
          <div>操作类型：{{ currentDetail.type }}</div>
          <div>彩票类型：{{ currentDetail.lotteryType }}</div>
          <div>
            是否成功：
            <AppBadge :variant="currentDetail.success ? 'success' : 'danger'">
              {{ currentDetail.success ? "成功" : "失败" }}
            </AppBadge>
          </div>
          <div>数据条数：{{ currentDetail.dataCount }}</div>
          <div>保存条数：{{ currentDetail.savedCount }}</div>
          <div>响应时间：{{ currentDetail.responseTime }}ms</div>
          <div>HTTP状态码：{{ currentDetail.statusCode }}</div>
          <div class="col-span-2">消息：{{ currentDetail.message }}</div>
        </div>
        <div>
          <label class="label">请求 URL</label>
          <textarea
            :value="currentDetail.requestUrl"
            readonly
            rows="2"
            class="textarea"
          />
        </div>
        <div v-if="currentDetail.data">
          <label class="label">数据预览</label>
          <textarea
            :value="currentDetail.dataPreview"
            readonly
            rows="10"
            class="textarea font-mono text-xs"
          />
        </div>
      </div>
    </AppModal>
  </div>
</template>

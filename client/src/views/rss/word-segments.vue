<script setup lang="ts">
import WordTools from "./WordTools.vue";
import { ref, reactive, computed, onMounted } from "vue";
import { rssWordSegmentApi } from "@/api/rssWordSegment";
import { aria2Api } from "@/api/aria2";
import type {
  RssWordSegmentWithItemDto,
  GetRssWordSegmentsRequestDto,
  WordSegmentStatisticsDto
} from "@/types/business";
import AppPagination from "@/components/ui/AppPagination.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import AppLoading from "@/components/ui/AppLoading.vue";
import { toast, extractErrorMessage } from "@/utils/toast";

const queryParams = reactive<GetRssWordSegmentsRequestDto>({
  tagsOnly: false,
  filter: "",
  languageType: undefined,
  pageIndex: 1,
  pageSize: 20,
  sorting: ""
});

const videoOnly = ref(true);
const enableKeywordFilter = ref(true);

const pagination = reactive({ page: 1, pageSize: 20, total: 0 });
const tableData = ref<RssWordSegmentWithItemDto[]>([]);
const tableLoading = ref(false);

const statisticsData = ref<WordSegmentStatisticsDto[]>([]);
const statisticsLoading = ref(false);
const statisticsPagination = reactive({ page: 1, pageSize: 50, total: 0 });

const scope = computed(() => queryParams.tagsOnly == null ? "全部分词" : queryParams.tagsOnly ? "资源标签" : "关键词");
const tools = ref<InstanceType<typeof WordTools>>();
const filterDescription = computed(() => {
  if (queryParams.word) {
    return `正在查看分词：“${queryParams.word}”（精确匹配，共 ${pagination.total} 条记录）`;
  }
  if (queryParams.filter) {
    return `正在搜索包含“${queryParams.filter}”的分词（统计 ${statisticsPagination.total} 个，详情 ${pagination.total} 条）`;
  }
  if (queryParams.languageType != null) {
    const lang =
      queryParams.languageType === 0
        ? "中文"
        : queryParams.languageType === 1
          ? "英文"
          : "日文";
    return `筛选语言：${lang}（统计 ${statisticsPagination.total} 个，详情 ${pagination.total} 条）`;
  }
  return `显示${scope.value}（统计 ${statisticsPagination.total} 个，详情 ${pagination.total} 条）`;
});

async function loadStatistics() {
  statisticsLoading.value = true;
  try {
    const result = await rssWordSegmentApi.getStatistics({
      tagsOnly: queryParams.tagsOnly,
      pageIndex: statisticsPagination.page,
      pageSize: statisticsPagination.pageSize,
      filter: queryParams.filter,
      languageType: queryParams.languageType,
      sorting: "totalCount desc"
    });
    statisticsData.value = result.items || [];
    statisticsPagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载统计数据失败"));
  } finally {
    statisticsLoading.value = false;
  }
}

async function loadTableData() {
  tableLoading.value = true;
  try {
    queryParams.pageIndex = pagination.page;
    queryParams.pageSize = pagination.pageSize;
    const result = await rssWordSegmentApi.getList(queryParams);
    tableData.value = result.items || [];
    pagination.total = result.totalCount || 0;
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载数据失败"));
  } finally {
    tableLoading.value = false;
  }
}

function handleQuery() {
  pagination.page = 1;
  statisticsPagination.page = 1;
  queryParams.word = "";
  loadTableData();
  loadStatistics();
}

function handleReset() {
  queryParams.filter = "";
  queryParams.languageType = undefined;
  queryParams.word = "";
  queryParams.tagsOnly = false;
  queryParams.sorting = "";
  pagination.page = 1;
  statisticsPagination.page = 1;
  loadTableData();
  loadStatistics();
}

function selectTrend(word: string, tagsOnly: boolean) {
  queryParams.tagsOnly = tagsOnly;
  queryParams.languageType = undefined;
  queryParams.filter = "";
  statisticsPagination.page = 1;
  loadStatistics();
  viewWord(word);
}

function viewWord(word: string) {
  queryParams.word = word;
  queryParams.filter = "";
  pagination.page = 1;
  loadTableData();
}

function openLink(url?: string) {
  if (url) window.open(url, "_blank");
}

async function downloadToAria2(link: string) {
  if (!link) {
    toast.warning("链接地址为空");
    return;
  }
  try {
    await aria2Api.addDownload({
      urls: [link],
      videoOnly: videoOnly.value,
      enableKeywordFilter: enableKeywordFilter.value
    });
    toast.success("已添加到下载队列");
  } catch (error) {
    toast.error(extractErrorMessage(error, "添加到下载队列失败"));
  }
}

function langLabel(type: number) {
  return type === 0 ? "中" : type === 1 ? "英" : "日";
}

function langVariant(type: number) {
  return type === 0 ? "danger" : type === 1 ? "success" : "warning";
}

onMounted(() => {
  loadStatistics();
  loadTableData();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">RSS 分词统计</h1>
    </div>

    <div class="card-body space-y-4">
      <WordTools ref="tools" @refresh="handleQuery" @select="selectTrend" />
      <div class="flex flex-wrap gap-2.5">
        <select v-model="queryParams.tagsOnly" class="select w-32" aria-label="分词范围" @change="handleQuery">
          <option :value="false">关键词</option>
          <option :value="true">资源标签</option>
          <option :value="undefined">全部分词</option>
        </select>
        <input
          v-model="queryParams.filter"
          type="text"
          placeholder="搜索分词"
          class="input max-w-xs"
          @keyup.enter="handleQuery"
        />
        <select
          v-model="queryParams.languageType"
          class="select w-32"
          @change="handleQuery"
        >
          <option :value="undefined">全部语言</option>
          <option :value="0">中文</option>
          <option :value="1">英文</option>
          <option :value="2">日文</option>
        </select>
        <button type="button" class="btn btn-primary" @click="handleQuery">
          搜索
        </button>
        <button type="button" class="btn btn-secondary" @click="handleReset">
          重置
        </button>
      </div>

      <div
        class="rounded-xl bg-sky-50 px-3.5 py-2.5 text-xs text-sky-800 ring-1 ring-sky-200"
      >
        {{ filterDescription }}
      </div>

      <div class="grid grid-cols-1 gap-4 lg:grid-cols-12">
        <div class="space-y-3 lg:col-span-5">
          <h2 class="text-sm font-semibold text-slate-800">{{ scope }}统计</h2>
          <AppLoading v-if="statisticsLoading" />
          <AppEmpty v-else-if="statisticsData.length === 0" />
          <template v-else>
            <div class="table-wrap max-h-[540px]">
              <table class="data-table">
                <thead>
                  <tr>
                    <th>#</th>
                    <th>分词</th>
                    <th>语言</th>
                    <th>次数</th>
                    <th>条目</th>
                    <th class="text-right">操作</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="(row, i) in statisticsData" :key="row.word + i">
                    <td>{{ i + 1 }}</td>
                    <td class="font-medium">{{ row.word }}</td>
                    <td>
                      <AppBadge :variant="langVariant(row.languageType)">
                        {{ langLabel(row.languageType) }}
                      </AppBadge>
                    </td>
                    <td>{{ row.totalCount }}</td>
                    <td>{{ row.itemCount }}</td>
                    <td class="text-right">
                      <button
                        type="button"
                        class="btn-link"
                        @click="viewWord(row.word)"
                      >
                        查看
                      </button>
                      <button v-if="tools?.editable" class="btn-link ml-2" @click="tools?.stopWord(row.word)">停用</button>
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
            <AppPagination
              v-model:page="statisticsPagination.page"
              v-model:page-size="statisticsPagination.pageSize"
              :total="statisticsPagination.total"
              :page-sizes="[20, 50, 100, 200]"
              @change="loadStatistics"
            />
          </template>
        </div>

        <div class="space-y-3 lg:col-span-7">
          <h2 class="text-sm font-semibold text-slate-800">分词详情列表</h2>
          <AppLoading v-if="tableLoading" />
          <AppEmpty v-else-if="tableData.length === 0" />
          <template v-else>
            <div class="table-wrap max-h-[540px]">
              <table class="data-table">
                <thead>
                  <tr>
                    <th>分词</th>
                    <th>语言</th>
                    <th>RSS源</th>
                    <th>条目标题</th>
                    <th>次数</th>
                    <th class="text-right">操作</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="row in tableData" :key="row.id">
                    <td class="font-medium">
                      {{ row.word }}
                      <div v-if="row.partOfSpeech" class="text-xs text-slate-500">{{ row.partOfSpeech }}</div>
                    </td>
                    <td>
                      <AppBadge :variant="langVariant(row.languageType)">
                        {{ langLabel(row.languageType) }}
                      </AppBadge>
                    </td>
                    <td class="max-w-[100px] truncate">
                      {{ row.rssSourceName }}
                    </td>
                    <td class="max-w-xs truncate">
                      {{ row.rssMirrorItemTitle }}
                    </td>
                    <td>{{ row.count }}</td>
                    <td class="whitespace-nowrap text-right">
                      <button
                        type="button"
                        class="btn-link"
                        @click="openLink(row.rssMirrorItemLink)"
                      >
                        打开
                      </button>
                      <button
                        type="button"
                        class="btn-link ml-1.5"
                        @click="downloadToAria2(row.rssMirrorItemLink)"
                      >
                        下载
                      </button>
                      <button
                        type="button"
                        class="btn-link ml-1.5"
                        @click="viewWord(row.word)"
                      >
                        查看
                      </button>
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
            <AppPagination
              v-model:page="pagination.page"
              v-model:page-size="pagination.pageSize"
              :total="pagination.total"
              @change="loadTableData"
            />
          </template>
        </div>
      </div>
    </div>
  </div>
</template>

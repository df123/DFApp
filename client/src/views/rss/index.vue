<script setup lang="ts">
import { ref, reactive } from "vue";
import { rssFetchApi } from "@/api/rssFetch";
import { aria2Api } from "@/api/aria2";
import type { RssFetchRequestDto, RssFetchResponseDto } from "@/api/rssFetch";
import type { AddDownloadRequestDto } from "@/types/business";
import AppModal from "@/components/ui/AppModal.vue";
import AppBadge from "@/components/ui/AppBadge.vue";
import AppEmpty from "@/components/ui/AppEmpty.vue";
import { toast, extractErrorMessage } from "@/utils/toast";

const formData = reactive<RssFetchRequestDto>({
  url: "https://sukebei.nyaa.si/?page=rss",
  maxItems: 50,
  query: ""
});

const customLoading = ref(false);
const resultList = ref<any[]>([]);
const detailDialogVisible = ref(false);
const currentDetail = ref<any>({});
const videoOnly = ref(true);
const enableKeywordFilter = ref(true);

function addResult(type: string, url: string, result: RssFetchResponseDto) {
  resultList.value.unshift({
    time: new Date().toLocaleString(),
    type,
    url,
    success: result.success,
    message: result.message,
    itemCount: result.items.length,
    responseTime: result.responseTime,
    statusCode: result.statusCode,
    requestUrl: result.requestUrl,
    items: result.items
  });
  if (resultList.value.length > 50) {
    resultList.value = resultList.value.slice(0, 50);
  }
}

async function fetchCustomRss() {
  if (!formData.url?.trim()) {
    toast.warning("请输入 RSS Feed URL");
    return;
  }
  customLoading.value = true;
  try {
    const result = await rssFetchApi.fetchRssFeed(formData);
    addResult("自定义获取", formData.url, result);
    toast.success("自定义获取完成");
  } catch (error) {
    toast.error(extractErrorMessage(error, "自定义获取失败"));
  } finally {
    customLoading.value = false;
  }
}

function showDetail(row: any) {
  currentDetail.value = { ...row };
  detailDialogVisible.value = true;
}

function openLink(url: string) {
  window.open(url, "_blank");
}

async function downloadToAria2(url: string) {
  try {
    const request: AddDownloadRequestDto = {
      urls: [url],
      savePath: undefined,
      videoOnly: videoOnly.value,
      enableKeywordFilter: enableKeywordFilter.value
    };
    await aria2Api.addDownload(request);
    toast.success("已添加到下载队列");
  } catch (error) {
    toast.error(extractErrorMessage(error, "添加到下载队列失败"));
  }
}
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">RSS Feed 获取</h1>
    </div>

    <div class="card-body space-y-5">
      <div class="flex flex-wrap gap-4 text-sm text-slate-700">
        <label class="inline-flex items-center gap-2">
          <input
            v-model="videoOnly"
            type="checkbox"
            class="h-4 w-4 accent-emerald-600"
          />
          只下载视频文件（仅支持 .torrent 文件）
        </label>
        <label class="inline-flex items-center gap-2">
          <input
            v-model="enableKeywordFilter"
            type="checkbox"
            class="h-4 w-4 accent-emerald-600"
          />
          启用关键词过滤
        </label>
      </div>

      <div class="grid grid-cols-1 gap-3 sm:grid-cols-4">
        <div class="sm:col-span-2">
          <label class="label">RSS Feed URL *</label>
          <input
            v-model="formData.url"
            type="url"
            placeholder="请输入RSS Feed URL"
            class="input"
          />
        </div>
        <div>
          <label class="label">搜索关键词</label>
          <input
            v-model="formData.query"
            type="text"
            placeholder="输入搜索关键词"
            class="input"
          />
        </div>
        <div>
          <label class="label">最大条目数</label>
          <input
            v-model.number="formData.maxItems"
            type="number"
            min="1"
            max="1000"
            class="input"
          />
        </div>
      </div>

      <button
        type="button"
        class="btn btn-primary"
        :disabled="customLoading"
        @click="fetchCustomRss"
      >
        {{ customLoading ? "获取中..." : "开始获取" }}
      </button>

      <div>
        <h2 class="mb-3 text-sm font-semibold text-slate-800">获取结果</h2>
        <AppEmpty v-if="resultList.length === 0" text="暂无获取记录" />
        <div v-else class="table-wrap">
          <table class="data-table">
            <thead>
              <tr>
                <th>时间</th>
                <th>URL</th>
                <th>状态</th>
                <th>消息</th>
                <th>条目数</th>
                <th>耗时</th>
                <th>HTTP</th>
                <th class="text-right">操作</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="(row, idx) in resultList" :key="idx">
                <td class="whitespace-nowrap text-xs">{{ row.time }}</td>
                <td class="max-w-xs truncate">{{ row.url }}</td>
                <td>
                  <AppBadge :variant="row.success ? 'success' : 'danger'">
                    {{ row.success ? "成功" : "失败" }}
                  </AppBadge>
                </td>
                <td class="max-w-xs truncate">{{ row.message }}</td>
                <td>{{ row.itemCount }}</td>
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

    <AppModal
      v-model="detailDialogVisible"
      :title="`${currentDetail.type || ''} - 详情`"
      width="2xl"
    >
      <div class="space-y-4 text-sm">
        <div class="grid grid-cols-2 gap-2.5 rounded-xl bg-slate-50 p-3.5">
          <div>请求时间：{{ currentDetail.time }}</div>
          <div>条目数：{{ currentDetail.itemCount }}</div>
          <div>响应时间：{{ currentDetail.responseTime }}ms</div>
          <div>HTTP状态码：{{ currentDetail.statusCode }}</div>
          <div class="col-span-2 truncate">URL：{{ currentDetail.url }}</div>
          <div class="col-span-2">消息：{{ currentDetail.message }}</div>
        </div>

        <div v-if="currentDetail.items && currentDetail.items.length > 0">
          <h4 class="mb-2 font-semibold text-slate-800">
            RSS 条目列表 (共 {{ currentDetail.itemCount }} 条)
          </h4>
          <div class="table-wrap max-h-96">
            <table class="data-table">
              <thead>
                <tr>
                  <th>标题</th>
                  <th>操作</th>
                  <th>发布日期</th>
                  <th>做种</th>
                  <th>下载</th>
                  <th>完成</th>
                </tr>
              </thead>
              <tbody>
                <tr
                  v-for="(item, i) in currentDetail.items"
                  :key="item.link || i"
                >
                  <td class="max-w-xs truncate">{{ item.title }}</td>
                  <td class="whitespace-nowrap">
                    <button
                      type="button"
                      class="btn-link"
                      @click="openLink(item.link)"
                    >
                      打开
                    </button>
                    <button
                      type="button"
                      class="btn-link ml-2"
                      @click="downloadToAria2(item.link)"
                    >
                      下载
                    </button>
                  </td>
                  <td class="whitespace-nowrap text-xs">
                    {{ item.publishDate }}
                  </td>
                  <td>{{ item.seeders ?? "-" }}</td>
                  <td>{{ item.leechers ?? "-" }}</td>
                  <td>{{ item.downloads ?? "-" }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>
      </div>
    </AppModal>
  </div>
</template>

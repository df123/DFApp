<script setup lang="ts">
import { computed, watch, onUnmounted, ref } from "vue";
import dayjs from "dayjs";
import { wordTools, type Comparison, type Token, type Dictionary, type Rank, type Rebuild } from "@/api/rssWordTools";
import rssSourceApi from "@/api/rssSource";
import { authStore, hasPerms } from "@/stores/auth";
import { toast, extractErrorMessage } from "@/utils/toast";

const emit = defineEmits<{ refresh: []; select: [word: string, tagsOnly: boolean] }>();
const tabs = ["分词测试", "词典管理", "热门与趋势", "历史重建", "分词质量"];
const languages = ["中文", "英文", "日文"];
const editable = computed(() => hasPerms("DFApp.Rss.Update") && authStore.roles.some(r => r.toLowerCase() === "admin"));
const tab = ref("");
const busy = ref(false);
const title = ref("流浪地球 The Wandering Earth 日本語を勉強する S02E08 1080p WEB-DL H.265");
const tokens = ref<Token[]>();
const dictionary = ref<Dictionary>();
const search = ref("");
const tagsOnly = ref(false);
const quality = ref<Awaited<ReturnType<typeof wordTools.quality>>>();
const comparison = ref<Comparison>();
const lengths = ["chinese", "english", "japanese"] as const;
const variants = ["before", "after"] as const;
watch(dictionary, () => { comparison.value = undefined; }, { deep: true });
function percent(n: number, total: number) {
  return ((100 * n) / (total || 1)).toFixed(1) + "%";
}
async function stopWord(word: string) {
  await run(async () => {
    if (!dictionary.value) dictionary.value = await wordTools.dictionary();
    const rules = dictionary.value.rules;
    const existing = rules.find(r => r.word.toLowerCase() === word.toLowerCase());
    if (existing) existing.stop = true;
    else rules.unshift({ word, stop: true, languageType: null });
    clearTimeout(timer);
    tab.value = tabs[1];
    search.value = word;
    toast.success("已加入停用词草稿，请确认并保存。历史记录需重建后更新。");
  });
}
defineExpose({ editable, stopWord });
const visible = computed(() => dictionary.value?.rules.filter(r =>
  !r.word || r.word.toLowerCase().includes(search.value.toLowerCase())).slice(0, 50));
const sources = ref<{ id: number; name: string }[]>([]);
const sourceId = ref<number>();
const days = ref(7);
const mode = ref("hot");
const ranks = ref<Rank[]>();
const keyword = ref("");
const bars = ref<{ day: string; count: number }[]>([]);
const peak = computed(() => Math.max(1, ...bars.value.map(b => b.count)));
const from = ref("");
const to = ref("");
const job = ref<Rebuild>();
const labels = { idle: "未开始", running: "重建中", paused: "已暂停", failed: "失败，可重试", completed: "已完成" };
let timer: ReturnType<typeof setTimeout>;
let disposed = false;
onUnmounted(() => { disposed = true; clearTimeout(timer); });

async function run(task: () => Promise<void>) {
  if (busy.value) return;
  busy.value = true;
  try { await task(); }
  catch (error) { toast.error(extractErrorMessage(error, "操作失败")); }
  finally { busy.value = false; }
}

async function open(name: string) {
  if (busy.value) return;
  tab.value = tab.value === name ? "" : name;
  clearTimeout(timer);
  await run(async () => {
    if (tab.value === tabs[1] && !dictionary.value) dictionary.value = await wordTools.dictionary();
    if (tab.value === tabs[4]) quality.value = await wordTools.quality();
    if (tab.value === tabs[3]) update(await wordTools.status());
    if ([tabs[2], tabs[3]].includes(tab.value) && !sources.value.length)
      sources.value = (await rssSourceApi.getList({ pageSize: 1000 })).items;
    if (tab.value === tabs[2]) await rank();
  });
}

async function save() {
  if (!dictionary.value) return;
  dictionary.value = await wordTools.save(dictionary.value);
  toast.success("词典已保存。新抓取的标题将使用新规则，历史记录可单独重建。");
}

function download() {
  const link = document.createElement("a");
  link.href = URL.createObjectURL(new Blob([JSON.stringify(dictionary.value?.rules, null, 2)], { type: "application/json" }));
  link.download = "rss-dictionary.json";
  link.click();
  URL.revokeObjectURL(link.href);
}

async function upload(event: Event) {
  const input = event.target as HTMLInputElement;
  const file = input.files?.[0];
  input.value = "";
  if (!file || !dictionary.value) return;
  const rules = file.size <= 2000000 && JSON.parse(await file.text());
  if (!Array.isArray(rules) || rules.length > 2000 || rules.some(r =>
    !r || typeof r.word !== "string" || (r.languageType != null && ![0, 1, 2].includes(r.languageType)) ||
    (r.stop != null && typeof r.stop !== "boolean") ||
    [r.replacement, r.category].some(v => v != null && typeof v !== "string")))
    throw new Error("请选择有效的词典 JSON 数组，最多 2000 条");
  if (confirm("用导入的词条替换当前草稿？保存后生效。")) dictionary.value.rules = rules.map(r => ({ ...r, languageType: r.languageType ?? null }));
}

async function rank() {
  bars.value = [];
  ranks.value = undefined;
  ranks.value = await wordTools.ranking(days.value, mode.value, tagsOnly.value, sourceId.value);
}

async function history(word: string) {
  keyword.value = word;
  bars.value = [];
  const rows = await wordTools.history(word, sourceId.value);
  bars.value = Array.from({ length: 30 }, (_, i) => {
    const day = dayjs().subtract(29 - i, "day").format("YYYY-MM-DD");
    return { day, count: rows.find(r => r.day.startsWith(day))?.count ?? 0 };
  });
}

function update(next: Rebuild) {
  clearTimeout(timer);
  if (job.value?.status === "running" && next.status === "completed") emit("refresh");
  job.value = next;
  if (!disposed && next.status === "running" && tab.value === tabs[3])
    timer = setTimeout(poll, 3000);
}

async function poll() {
  if (disposed || tab.value !== tabs[3]) return;
  if (busy.value) { timer = setTimeout(poll, 3000); return; }
  await run(async () => update(await wordTools.status()));
}

async function start() {
  const source = sources.value.find(s => s.id === sourceId.value)?.name ?? "全部来源";
  if (!confirm(`重建「${source}」从 ${from.value || "最早"} 到 ${to.value || "今天"} 的分词？将替换范围内的旧分词和当前任务进度，保留原始标题。`)) return;
  update(await wordTools.start({ sourceId: sourceId.value, from: from.value || undefined, to: to.value || undefined }));
}

async function control(action: "pause" | "resume") {
  update(await wordTools.control(action));
}
</script>

<template>
  <section class="space-y-3 text-sm">
    <div class="flex flex-wrap gap-2">
      <button v-for="name in tabs" :key="name" class="btn" :class="tab === name ? 'btn-primary' : 'btn-secondary'"
        :aria-expanded="tab === name" :disabled="busy" @click="open(name)">{{ name }}</button>
    </div>
    <fieldset v-if="tab" :disabled="busy" class="min-w-0 space-y-3 rounded-xl border border-slate-200 bg-slate-50 p-4">
      <p v-if="busy" role="status">正在处理…</p>
      <div v-if="tab === tabs[4] && quality" class="space-y-2">
        <p>全库 {{ quality.titles }} 个标题 · 不含资源标签</p>
        <div class="grid grid-cols-2 gap-2 md:grid-cols-4">
          <div v-for="(value, label) in {
            不同关键词: quality.unique, 关键词记录: quality.rows,
            单字占比: percent(quality.singles, quality.rows),
            每标题平均词数: (quality.rows / (quality.titles || 1)).toFixed(1)
          }" :key="label" class="rounded-lg border border-slate-200 bg-white p-3">
            <div class="text-xs text-slate-500">{{ label }}</div>
            <strong class="text-lg">{{ value.toLocaleString() }}</strong>
          </div>
        </div>
        <div class="flex flex-wrap gap-3">
          <span v-for="(n, i) in quality.languages" :key="i">{{ languages[i] }} {{ percent(n, quality.rows) }}</span>
        </div>
        <p class="text-xs text-slate-500">在词典管理中抽样，可查看停用词过滤次数及新旧热门词对比。</p>
      </div>
      <template v-if="tab === tabs[0]">
        <textarea v-model="title" class="input w-full" rows="2" maxlength="2048" aria-label="测试标题" />
        <button class="btn btn-primary" @click="run(async () => { tokens = await wordTools.preview(title); })">测试已保存的规则</button>
        <p v-if="tokens?.length === 0">没有有效分词</p>
        <div class="flex flex-wrap gap-2">
          <div v-for="t in tokens" :key="t.word" class="rounded-lg border border-slate-200 bg-white px-3 py-2">
            <strong>{{ t.word }}</strong> × {{ t.count }}
            <div class="text-xs text-slate-500">{{ languages[t.languageType] }} · {{ t.category }}</div>
          </div>
        </div>
      </template>
      <template v-if="tab === tabs[1] && dictionary">
        <fieldset v-if="dictionary.filters" class="space-y-2" :disabled="!editable">
          <legend class="font-semibold">最短词长 · 自定义词与资源标签不受限制</legend>
          <div class="flex flex-wrap items-center gap-3">
            <label v-for="(key, i) in lengths" :key="key">{{ languages[i] }}
              <select v-model="dictionary.filters[key]" class="select w-20">
                <option v-for="n in 8" :key="n" :value="n">{{ n }}</option>
              </select>
            </label>
            <label><input v-model="dictionary.filters.dropNumbers" type="checkbox" /> 过滤纯数字（保留年份）</label>
            <label><input v-model="dictionary.filters.japanesePos" type="checkbox" /> 过滤日语助词等语法词</label>
            <label><input v-model="dictionary.filters.baseForms" type="checkbox" /> 日语动词和形容词还原</label>
          </div>
        </fieldset>
        <button v-if="editable" class="btn btn-secondary" @click="run(async () => { if (dictionary) comparison = await wordTools.compare(dictionary); })">
          随机抽样对比草稿（最多 1000 条）
        </button>
        <div v-if="comparison" class="space-y-2 rounded-lg border border-slate-200 bg-white p-3">
          <p>同一批 {{ comparison.titles }} 个标题，草稿过滤停用词 {{ comparison.stopped }} 次，新增空结果 {{ comparison.lost }} 个。关键词统计不含资源标签。</p>
          <div class="grid gap-3 md:grid-cols-2">
            <div v-for="key in variants" :key="key" class="min-w-0 space-y-1">
              <strong>{{ key === "before" ? "当前库" : "词典草稿" }}</strong>
              <p>{{ comparison[key].unique }} 个不同关键词 · {{ comparison[key].rows }} 条记录 · 单字 {{ percent(comparison[key].singles, comparison[key].rows) }}</p>
              <p>每标题 {{ (comparison[key].rows / (comparison.titles || 1)).toFixed(1) }} 个词 · 标签 {{ comparison[key].tags }} 条 · 空结果 {{ comparison[key].empty }}</p>
              <div class="flex gap-2"><span v-for="(n,i) in comparison[key].languages" :key="i">{{ languages[i] }} {{ percent(n, comparison[key].rows) }}</span></div>
              <p class="break-all text-xs leading-5 text-slate-600">热门词 · {{ comparison[key].top.join(" / ") }}</p>
            </div>
          </div>
        </div>
        <p>词典 v{{ dictionary.revision }} · 共 {{ dictionary.rules.length }} 条。显示前 50 个匹配项。标准词留空可保留原词，勾选停用可过滤该词。</p>
        <div class="flex flex-wrap items-center gap-2">
          <input v-model="search" class="input max-w-xs" placeholder="查找词条" />
          <button v-if="editable" class="btn btn-secondary" @click="search = ''; dictionary.rules.unshift({word:'', languageType:null})">新增</button>
          <button class="btn btn-secondary" @click="download">导出 JSON</button>
          <label v-if="editable" class="btn btn-secondary cursor-pointer">导入 JSON<input class="hidden" type="file" accept=".json" @change="run(() => upload($event))" /></label>
          <button v-if="editable" class="btn btn-primary" @click="run(save)">保存词典</button>
          <button class="btn btn-secondary" @click="run(async () => { dictionary = await wordTools.dictionary(); })">重新加载</button>
        </div>
        <fieldset :disabled="!editable" class="max-h-80 space-y-2 overflow-auto">
          <div v-for="(r,i) in visible" :key="i" class="flex flex-wrap items-center gap-2">
            <input v-model="r.word" class="input w-36" placeholder="词条" maxlength="80" />
            <input v-model="r.replacement" class="input w-36" placeholder="标准词" maxlength="80" />
            <input v-model="r.category" class="input w-28" placeholder="类别" maxlength="32" />
            <select v-model="r.languageType" class="select w-28" aria-label="词条语言">
              <option :value="null">自动</option><option v-for="(l,n) in languages" :key="n" :value="n">{{ l }}</option>
            </select>
            <label><input v-model="r.stop" type="checkbox" /> 停用</label>
            <button class="btn btn-secondary" @click="dictionary.rules.splice(dictionary.rules.indexOf(r),1)">删除</button>
          </div>
        </fieldset>
      </template>
      <select v-if="tab === tabs[2] || tab === tabs[3]" v-model="sourceId" class="select max-w-xs" aria-label="RSS 来源"
        @change="tab === tabs[2] && run(rank)">
        <option :value="undefined">全部来源</option>
        <option v-for="s in sources" :key="s.id" :value="s.id">{{ s.name }}</option>
      </select>
      <template v-if="tab === tabs[2]">
        <div class="flex flex-wrap items-center gap-2">
          <select v-model="tagsOnly" class="select w-32" aria-label="趋势范围" @change="run(rank)">
            <option :value="false">关键词</option><option :value="true">资源标签</option>
          </select>
          <select v-model="days" class="select w-28" aria-label="周期" @change="run(rank)">
            <option :value="1">今天</option><option :value="7">近 7 天</option><option :value="30">近 30 天</option>
          </select>
          <select v-model="mode" class="select w-32" aria-label="榜单" @change="run(rank)">
            <option value="hot">热门词</option><option value="growth">增长最快</option><option value="new">新出现</option>
          </select>
          <span>显示前 30 个词，点击查看近 30 天词频</span>
        </div>
        <div class="flex flex-wrap gap-2">
          <button v-for="r in ranks" :key="r.word" class="btn btn-secondary" @click="run(() => history(r.word))">
            {{ r.word }} · {{ r.current }} <span v-if="mode === 'growth'" class="text-emerald-700">+{{ r.current-r.previous }}</span>
          </button>
          <span v-if="ranks?.length === 0">该时段暂无数据</span>
        </div>
        <div class="flex flex-wrap gap-2">
          <input v-model="keyword" class="input max-w-xs" placeholder="输入完整分词" @input="bars=[]" @keyup.enter="run(() => history(keyword))" />
          <button class="btn btn-primary" @click="run(() => history(keyword))">查询趋势</button>
          <button v-if="keyword" class="btn btn-secondary" @click="emit('select', keyword, tagsOnly)">查看详情</button>
        </div>
        <div v-if="bars.length" class="rounded-lg bg-white p-3">
          <p>{{ keyword }} · 近 30 天共 {{ bars.reduce((n,b) => n+b.count,0) }} 次</p>
          <div class="flex h-28 items-end gap-1">
            <div v-for="b in bars" :key="b.day" class="flex-1 rounded-t bg-sky-500" :title="b.day+' · '+b.count+' 次'"
              :style="{height: Math.max(1,b.count/peak*100)+'%'}" />
          </div>
          <div class="flex justify-between text-xs"><span>{{ bars[0]?.day }}</span><span>今天</span></div>
        </div>
      </template>
      <template v-if="tab === tabs[3] && job">
        <p v-if="!editable">仅具有 RSS 更新权限的管理员可重建历史分词。</p>
        <p>按镜像入库日期重建，留空表示不限。每批独立提交，暂停后已完成的批次会保留。</p>
        <div class="flex flex-wrap items-center gap-2">
          <input v-model="from" type="date" aria-label="起始日期" class="input w-44" /> 至
          <input v-model="to" type="date" aria-label="结束日期" class="input w-44" />
          <button v-if="editable && job.status !== 'running'" class="btn btn-primary" @click="run(start)">开始新任务</button>
          <button v-if="editable && job.status === 'running'" class="btn btn-secondary" @click="run(() => control('pause'))">暂停</button>
          <button v-if="editable && ['paused','failed'].includes(job.status)" class="btn btn-secondary" @click="run(() => control('resume'))">继续 / 重试</button>
          <button class="btn btn-secondary" @click="poll">刷新状态</button>
        </div>
        <p role="status">{{ labels[job.status] }} · {{ job.done }} / {{ job.total }} 条 · 算法 v{{ job.version }} · 词典 v{{ job.revision }}</p>
        <p v-if="job.range" class="text-xs text-slate-500">
          当前任务范围为 {{ job.range.sourceId ? '来源 #' + job.range.sourceId : '全部来源' }}，
          {{ job.range.from?.slice(0,10) || '最早' }} 至 {{ job.range.to?.slice(0,10) || '任务启动时' }}
        </p>
        <progress class="w-full" :value="job.done" :max="job.total || 1" />
      </template>
    </fieldset>
  </section>
</template>

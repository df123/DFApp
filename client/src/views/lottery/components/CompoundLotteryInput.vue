<script setup lang="ts">
import { ref, reactive, computed, watch } from "vue";
import { Calculator } from "lucide-vue-next";
import { lotteryApi } from "@/api/lottery";
import { toast, extractErrorMessage } from "@/utils/toast";

const playTypes = [
  { value: 1, label: "选一" },
  { value: 2, label: "选二" },
  { value: 3, label: "选三" },
  { value: 4, label: "选四" },
  { value: 5, label: "选五" },
  { value: 6, label: "选六" },
  { value: 7, label: "选七" },
  { value: 8, label: "选八" },
  { value: 9, label: "选九" },
  { value: 10, label: "选十" }
];

const formData = reactive({
  Period: 0,
  LotteryType: "",
  RedNumbers: [] as string[],
  BlueNumbers: [] as string[],
  KL8Numbers: [] as string[],
  PlayType: undefined as number | undefined
});

const redNumbersText = ref("");
const blueNumbersText = ref("");
const kl8NumbersText = ref("");
const calculating = ref(false);
const validationErrors = ref<string[]>([]);

const emit = defineEmits<{
  created: [result: any];
}>();

const requiredKL8Count = computed(() => formData.PlayType || 1);

const canCalculate = computed(() => {
  if (!formData.Period || !formData.LotteryType) return false;
  if (formData.LotteryType === "ssq") {
    return formData.RedNumbers.length >= 6 && formData.BlueNumbers.length >= 1;
  }
  if (formData.LotteryType === "kl8") {
    return formData.KL8Numbers.length >= requiredKL8Count.value;
  }
  return false;
});

function parseNumberList(text: string): string[] {
  const nums = text
    .split(/[\s,]+/)
    .map(n => n.trim())
    .filter(n => n && !Number.isNaN(Number(n)))
    .map(n => Number(n).toString().padStart(2, "0"));
  return [...new Set(nums)];
}

function parseRedNumbers() {
  formData.RedNumbers = parseNumberList(redNumbersText.value);
}

function parseBlueNumbers() {
  formData.BlueNumbers = parseNumberList(blueNumbersText.value);
}

function parseKL8Numbers() {
  formData.KL8Numbers = parseNumberList(kl8NumbersText.value);
}

async function loadLatestIndexNo() {
  if (!formData.LotteryType) return;
  try {
    const lotteryTypeMap: Record<string, string> = {
      ssq: "双色球",
      kl8: "快乐8"
    };
    const name = lotteryTypeMap[formData.LotteryType];
    if (name) {
      const latestIndexNo = await lotteryApi.getLatestIndexNoByType(name);
      formData.Period = latestIndexNo > 0 ? latestIndexNo + 1 : 1;
    }
  } catch {
    formData.Period = 1;
  }
}

function onLotteryTypeChange() {
  redNumbersText.value = "";
  blueNumbersText.value = "";
  kl8NumbersText.value = "";
  formData.RedNumbers = [];
  formData.BlueNumbers = [];
  formData.KL8Numbers = [];
  formData.PlayType = undefined;
  validationErrors.value = [];
  loadLatestIndexNo();
}

function validateInput(): string[] {
  const errors: string[] = [];
  if (!formData.Period || formData.Period <= 0) {
    errors.push("期号必须大于0");
  }
  if (!formData.LotteryType) {
    errors.push("请选择彩票类型");
  }

  if (formData.LotteryType === "ssq") {
    if (formData.RedNumbers.length < 6) {
      errors.push("双色球复式投注红球数量不能少于6个");
    }
    if (formData.BlueNumbers.length < 1) {
      errors.push("双色球复式投注蓝球数量不能少于1个");
    }
    for (const red of formData.RedNumbers) {
      const num = Number(red);
      if (num < 1 || num > 33) {
        errors.push(`红球号码 ${red} 超出范围 (1-33)`);
      }
    }
    for (const blue of formData.BlueNumbers) {
      const num = Number(blue);
      if (num < 1 || num > 16) {
        errors.push(`蓝球号码 ${blue} 超出范围 (1-16)`);
      }
    }
    const duplicate = formData.RedNumbers.find(red =>
      formData.BlueNumbers.includes(red)
    );
    if (duplicate) {
      errors.push(`红球和蓝球不能重复 (${duplicate})`);
    }
  } else if (formData.LotteryType === "kl8") {
    if (!formData.PlayType) {
      errors.push("请选择快乐8玩法类型");
    }
    if (formData.KL8Numbers.length < requiredKL8Count.value) {
      errors.push(`快乐8复式投注号码数量不能少于${requiredKL8Count.value}个`);
    }
    for (const number of formData.KL8Numbers) {
      const num = Number(number);
      if (num < 1 || num > 80) {
        errors.push(`快乐8号码 ${number} 超出范围 (1-80)`);
      }
    }
  }
  return errors;
}

function resetForm() {
  formData.Period = 0;
  formData.LotteryType = "";
  formData.RedNumbers = [];
  formData.BlueNumbers = [];
  formData.KL8Numbers = [];
  formData.PlayType = undefined;
  redNumbersText.value = "";
  blueNumbersText.value = "";
  kl8NumbersText.value = "";
  validationErrors.value = [];
}

async function handleCalculate() {
  validationErrors.value = validateInput();
  if (validationErrors.value.length > 0) return;

  calculating.value = true;
  try {
    const result = await lotteryApi.calculateCompoundCombination(formData);
    toast.success("计算并保存完成");
    resetForm();
    emit("created", result);
  } catch (error) {
    toast.error(extractErrorMessage(error, "计算并保存失败"));
  } finally {
    calculating.value = false;
  }
}

watch(
  [
    () => formData.PlayType,
    () => formData.RedNumbers,
    () => formData.BlueNumbers,
    () => formData.KL8Numbers
  ],
  () => {
    validationErrors.value = [];
  }
);

defineExpose({ resetForm });
</script>

<template>
  <div class="space-y-4">
    <div class="flex justify-end">
      <button
        type="button"
        class="btn btn-primary"
        :disabled="!canCalculate || calculating"
        @click="handleCalculate"
      >
        <Calculator class="h-4 w-4" />
        {{ calculating ? "计算中..." : "计算并保存" }}
      </button>
    </div>

    <div class="grid grid-cols-1 gap-4 sm:grid-cols-2">
      <div>
        <label class="label">彩票类型 *</label>
        <select
          v-model="formData.LotteryType"
          class="select"
          @change="onLotteryTypeChange"
        >
          <option value="">请选择彩票类型</option>
          <option value="ssq">双色球</option>
          <option value="kl8">快乐8</option>
        </select>
      </div>
      <div>
        <label class="label">期号 *</label>
        <input
          v-model.number="formData.Period"
          type="number"
          placeholder="请输入期号"
          class="input"
        />
      </div>
    </div>

    <div
      v-if="formData.LotteryType === 'ssq'"
      class="space-y-4 rounded-xl border border-slate-200 bg-slate-50/70 p-4"
    >
      <h4 class="text-sm font-semibold text-slate-800">双色球复式投注</h4>
      <div class="grid grid-cols-1 gap-4 sm:grid-cols-2">
        <div>
          <label class="label">红球号码 *</label>
          <textarea
            v-model="redNumbersText"
            rows="4"
            placeholder="请输入红球号码，用空格或逗号分隔（最少6个）"
            class="textarea"
            @input="parseRedNumbers"
          />
          <div class="mt-1.5 text-xs text-slate-500">
            已选择：{{ formData.RedNumbers.length }} 个红球
            <span
              v-if="formData.RedNumbers.length < 6"
              class="font-medium text-rose-600"
            >
              （最少需要6个）
            </span>
          </div>
        </div>
        <div>
          <label class="label">蓝球号码 *</label>
          <textarea
            v-model="blueNumbersText"
            rows="4"
            placeholder="请输入蓝球号码，用空格或逗号分隔（最少1个）"
            class="textarea"
            @input="parseBlueNumbers"
          />
          <div class="mt-1.5 text-xs text-slate-500">
            已选择：{{ formData.BlueNumbers.length }} 个蓝球
            <span
              v-if="formData.BlueNumbers.length < 1"
              class="font-medium text-rose-600"
            >
              （最少需要1个）
            </span>
          </div>
        </div>
      </div>
    </div>

    <div
      v-if="formData.LotteryType === 'kl8'"
      class="space-y-4 rounded-xl border border-slate-200 bg-slate-50/70 p-4"
    >
      <h4 class="text-sm font-semibold text-slate-800">快乐8复式投注</h4>
      <div class="grid grid-cols-1 gap-4 sm:grid-cols-2">
        <div>
          <label class="label">玩法类型 *</label>
          <select v-model.number="formData.PlayType" class="select">
            <option :value="undefined">请选择玩法类型</option>
            <option
              v-for="pt in playTypes"
              :key="pt.value"
              :value="pt.value"
            >
              {{ pt.label }}
            </option>
          </select>
        </div>
        <div>
          <label class="label">投注金额</label>
          <div
            class="rounded-xl border border-slate-200 bg-white px-3 py-2 text-sm font-medium text-slate-700"
          >
            每注 2 元
          </div>
        </div>
      </div>
      <div>
        <label class="label">号码 *</label>
        <textarea
          v-model="kl8NumbersText"
          rows="5"
          placeholder="请输入快乐8号码，用空格或逗号分隔"
          class="textarea"
          @input="parseKL8Numbers"
        />
        <div class="mt-1.5 text-xs text-slate-500">
          已选择：{{ formData.KL8Numbers.length }} 个号码
          <span
            v-if="formData.KL8Numbers.length < requiredKL8Count"
            class="font-medium text-rose-600"
          >
            （最少需要{{ requiredKL8Count }}个）
          </span>
        </div>
      </div>
    </div>

    <div
      v-if="validationErrors.length > 0"
      class="rounded-xl border border-rose-200 bg-rose-50 p-3.5 text-xs text-rose-700"
    >
      <div class="mb-1 font-semibold">验证错误：</div>
      <ul class="list-disc space-y-0.5 pl-4">
        <li v-for="(err, idx) in validationErrors" :key="idx">{{ err }}</li>
      </ul>
    </div>
  </div>
</template>

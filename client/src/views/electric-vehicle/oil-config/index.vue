<script setup lang="ts">
import { ref, onMounted } from "vue";
import { configurationApi } from "@/api/configuration";
import { gasolinePriceApi } from "@/api/electric-vehicle";
import type { GasolineGrade } from "@/types/api";
import { toast, extractErrorMessage } from "@/utils/toast";

const configForm = ref({
  province: "山东",
  gasolineGrade: 95,
  fuelConsumption: 8,
  apiKey: ""
});

const saving = ref(false);
const refreshing = ref(false);

async function loadConfig() {
  try {
    const result = await configurationApi.getModuleConfigurations(
      "DFApp.ElectricVehicle"
    );
    result.forEach(config => {
      if (config.configurationName === "OilProvince") {
        configForm.value.province = config.configurationValue;
      } else if (config.configurationName === "OilGasolineGrade") {
        configForm.value.gasolineGrade = parseInt(
          config.configurationValue,
          10
        ) as GasolineGrade;
      } else if (config.configurationName === "OilFuelConsumption") {
        configForm.value.fuelConsumption = parseFloat(
          config.configurationValue
        );
      } else if (config.configurationName === "GasPriceApiKey") {
        configForm.value.apiKey = config.configurationValue;
      }
    });
  } catch (error) {
    toast.error(extractErrorMessage(error, "加载配置失败"));
  }
}

async function handleSave() {
  saving.value = true;
  try {
    const configs = [
      {
        configurationName: "OilProvince",
        value: configForm.value.province,
        remark: "油车所在省份"
      },
      {
        configurationName: "OilGasolineGrade",
        value: configForm.value.gasolineGrade.toString(),
        remark: "汽油标号"
      },
      {
        configurationName: "OilFuelConsumption",
        value: configForm.value.fuelConsumption.toString(),
        remark: "百公里油耗（升）"
      },
      {
        configurationName: "GasPriceApiKey",
        value: configForm.value.apiKey,
        remark: "油价API Key"
      }
    ];

    const existingConfigs = await configurationApi.getModuleConfigurations(
      "DFApp.ElectricVehicle"
    );
    const existingMap = new Map(
      existingConfigs.map(c => [c.configurationName, c])
    );

    for (const config of configs) {
      const existing = existingMap.get(config.configurationName);
      if (existing) {
        await configurationApi.updateConfiguration(existing.id, {
          configurationName: config.configurationName,
          moduleName: "DFApp.ElectricVehicle",
          configurationValue: config.value,
          remark: config.remark
        });
      } else {
        await configurationApi.createConfiguration({
          configurationName: config.configurationName,
          moduleName: "DFApp.ElectricVehicle",
          configurationValue: config.value,
          remark: config.remark
        });
      }
    }

    toast.success("配置保存成功");
  } catch (error) {
    toast.error(extractErrorMessage(error, "保存配置失败"));
  } finally {
    saving.value = false;
  }
}

async function handleRefreshPrice() {
  refreshing.value = true;
  try {
    await gasolinePriceApi.refreshPrices();
    toast.success("油价刷新成功");
  } catch (error) {
    toast.error(extractErrorMessage(error, "刷新油价失败"));
  } finally {
    refreshing.value = false;
  }
}

onMounted(() => {
  loadConfig();
});
</script>

<template>
  <div class="card">
    <div class="card-header">
      <h1 class="card-title">油车参数配置</h1>
    </div>

    <div class="card-body max-w-xl space-y-4">
      <div>
        <label class="label">所在省份</label>
        <select v-model="configForm.province" class="select">
          <option value="北京">北京</option>
          <option value="上海">上海</option>
          <option value="广东">广东</option>
          <option value="山东">山东</option>
          <option value="浙江">浙江</option>
          <option value="江苏">江苏</option>
        </select>
      </div>

      <div>
        <label class="label">汽油标号</label>
        <select v-model.number="configForm.gasolineGrade" class="select">
          <option :value="92">92号</option>
          <option :value="95">95号</option>
          <option :value="98">98号</option>
        </select>
      </div>

      <div>
        <label class="label">百公里油耗 (升)</label>
        <input
          v-model.number="configForm.fuelConsumption"
          type="number"
          min="0"
          max="50"
          step="0.1"
          class="input"
        />
      </div>

      <div>
        <label class="label">API Key</label>
        <input
          v-model="configForm.apiKey"
          type="password"
          placeholder="请输入探书API Key"
          class="input"
        />
        <p class="mt-1 text-xs text-slate-400">
          获取地址：https://www.tanshuapi.com/
        </p>
      </div>

      <div class="flex gap-2 pt-2">
        <button
          type="button"
          class="btn btn-primary"
          :disabled="saving"
          @click="handleSave"
        >
          {{ saving ? "保存中..." : "保存配置" }}
        </button>
        <button
          type="button"
          class="btn btn-secondary"
          :disabled="refreshing"
          @click="handleRefreshPrice"
        >
          {{ refreshing ? "刷新中..." : "刷新油价" }}
        </button>
      </div>
    </div>
  </div>
</template>

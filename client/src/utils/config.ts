export interface RuntimeConfig {
  title: string;
}

let appConfig: RuntimeConfig = {
  title: "DFApp"
};

/** 运行时加载非敏感站点配置，不存在时静默回退默认值 */
export async function loadRuntimeConfig(): Promise<RuntimeConfig> {
  try {
    const res = await fetch("/config.json", { cache: "no-store" });
    if (res.ok) {
      const data = await res.json();
      if (data && typeof data === "object") {
        appConfig = {
          title: typeof data.title === "string" && data.title ? data.title : "DFApp"
        };
      }
    }
  } catch {
    // 忽略运行时配置读取失败，使用默认配置
  }
  return appConfig;
}

export function getAppConfig(): RuntimeConfig {
  return appConfig;
}

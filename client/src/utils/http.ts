import Axios, {
  type AxiosInstance,
  type AxiosRequestConfig,
  type AxiosResponse
} from "axios";
import { clearAuthSession, getAccessToken } from "@/stores/auth";

export type RequestMethods = "get" | "post" | "put" | "delete" | "patch";

export interface ApiEnvelope<T = any> {
  success: boolean;
  message?: string;
  code?: string | number;
  data: T;
}

function serializeParams(params: Record<string, any>): string {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params || {})) {
    if (value === undefined || value === null) continue;
    if (Array.isArray(value)) {
      for (const item of value) {
        if (item !== undefined && item !== null) {
          search.append(key, String(item));
        }
      }
    } else {
      search.append(key, String(value));
    }
  }
  return search.toString();
}

const axiosInstance: AxiosInstance = Axios.create({
  timeout: 15000,
  headers: {
    Accept: "application/json, text/plain, */*",
    "Content-Type": "application/json",
    "X-Requested-With": "XMLHttpRequest"
  },
  paramsSerializer: {
    serialize: serializeParams
  }
});

axiosInstance.interceptors.request.use(config => {
  const url = config.url || "";
  if (!url.endsWith("/api/app/account/login")) {
    const token = getAccessToken();
    if (token) {
      config.headers.set("Authorization", `Bearer ${token}`);
    }
  }
  return config;
});

axiosInstance.interceptors.response.use(
  (response: AxiosResponse) => {
    const res = response.data;
    if (res && typeof res === "object" && "success" in res) {
      if (res.success === false) {
        const err = new Error(res.message || "请求失败") as any;
        err.response = response;
        return Promise.reject(err);
      }
      if ("data" in res) {
        return res.data;
      }
    }
    return res;
  },
  error => {
    if (error?.response?.status === 401) {
      clearAuthSession();
      if (window.location.pathname !== "/login") {
        window.location.assign("/login");
      }
    }
    return Promise.reject(error);
  }
);

class HttpClient {
  public request<T>(
    method: RequestMethods,
    url: string,
    param?: AxiosRequestConfig,
    axiosConfig?: AxiosRequestConfig
  ): Promise<T> {
    return axiosInstance.request({
      method,
      url,
      ...param,
      ...axiosConfig
    }) as Promise<T>;
  }

  public get<T, P = any>(
    url: string,
    params?: AxiosRequestConfig<P>,
    config?: AxiosRequestConfig
  ): Promise<T> {
    return this.request<T>("get", url, params, config);
  }

  public post<T, P = any>(
    url: string,
    params?: AxiosRequestConfig<P>,
    config?: AxiosRequestConfig
  ): Promise<T> {
    return this.request<T>("post", url, params, config);
  }

  public put<T, P = any>(
    url: string,
    params?: AxiosRequestConfig<P>,
    config?: AxiosRequestConfig
  ): Promise<T> {
    return this.request<T>("put", url, params, config);
  }

  public delete<T, P = any>(
    url: string,
    params?: AxiosRequestConfig<P>,
    config?: AxiosRequestConfig
  ): Promise<T> {
    return this.request<T>("delete", url, params, config);
  }

  public patch<T, P = any>(
    url: string,
    params?: AxiosRequestConfig<P>,
    config?: AxiosRequestConfig
  ): Promise<T> {
    return this.request<T>("patch", url, params, config);
  }
}

export const http = new HttpClient();

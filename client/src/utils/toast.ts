import { reactive } from "vue";

export type ToastType = "success" | "error" | "warning" | "info";

export interface ToastItem {
  id: number;
  type: ToastType;
  message: string;
}

let seed = 1;
export const toastList = reactive<ToastItem[]>([]);

function push(message: string, type: ToastType = "info", duration = 3200) {
  const id = seed++;
  toastList.push({ id, type, message });
  if (duration > 0) {
    window.setTimeout(() => removeToast(id), duration);
  }
}

export function removeToast(id: number) {
  const idx = toastList.findIndex(item => item.id === id);
  if (idx !== -1) {
    toastList.splice(idx, 1);
  }
}

export const toast = {
  success: (msg: string, duration = 3000) => push(msg, "success", duration),
  error: (msg: string, duration = 4000) => push(msg, "error", duration),
  warning: (msg: string, duration = 3500) => push(msg, "warning", duration),
  info: (msg: string, duration = 3000) => push(msg, "info", duration)
};

export function extractErrorMessage(
  error: any,
  fallback = "操作失败"
): string {
  return (
    error?.response?.data?.message ||
    error?.response?.data?.error?.message ||
    error?.message ||
    fallback
  );
}

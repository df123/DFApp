import { reactive } from "vue";

export interface ConfirmOptions {
  title?: string;
  message: string;
  confirmText?: string;
  cancelText?: string;
  danger?: boolean;
}

interface ConfirmState {
  visible: boolean;
  title: string;
  message: string;
  confirmText: string;
  cancelText: string;
  danger: boolean;
  resolve: ((value: boolean) => void) | null;
}

export const confirmState = reactive<ConfirmState>({
  visible: false,
  title: "确认操作",
  message: "",
  confirmText: "确定",
  cancelText: "取消",
  danger: false,
  resolve: null
});

export function confirmDialog(options: ConfirmOptions | string): Promise<boolean> {
  const opts = typeof options === "string" ? { message: options } : options;
  confirmState.title = opts.title || "确认操作";
  confirmState.message = opts.message;
  confirmState.confirmText = opts.confirmText || "确定";
  confirmState.cancelText = opts.cancelText || "取消";
  confirmState.danger = Boolean(opts.danger);
  confirmState.visible = true;

  return new Promise<boolean>(resolve => {
    confirmState.resolve = resolve;
  });
}

export function resolveConfirm(result: boolean) {
  confirmState.visible = false;
  const resolver = confirmState.resolve;
  confirmState.resolve = null;
  if (resolver) resolver(result);
}

import type { Directive, DirectiveBinding } from "vue";
import { hasPerms } from "@/stores/auth";

export const permission: Directive = {
  mounted(el: HTMLElement, binding: DirectiveBinding<string | string[]>) {
    const { value } = binding;
    if (value && !hasPerms(value)) {
      el.parentNode?.removeChild(el);
    }
  }
};

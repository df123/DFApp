import type { Component } from "vue";
import {
  Home,
  Wallet,
  Car,
  Ticket,
  Download,
  Send,
  Settings
} from "lucide-vue-next";

export interface NavChild {
  path: string;
  title: string;
}

export interface NavGroup {
  key: string;
  title: string;
  icon: Component;
  defaultPath: string;
  children: NavChild[];
}

export const navGroups: NavGroup[] = [
  {
    key: "home",
    title: "首页",
    icon: Home,
    defaultPath: "/welcome",
    children: [{ path: "/welcome", title: "概览" }]
  },
  {
    key: "bookkeeping",
    title: "记账",
    icon: Wallet,
    defaultPath: "/bookkeeping/expenditure",
    children: [
      { path: "/bookkeeping/expenditure", title: "支出管理" },
      { path: "/bookkeeping/expenditure/analysis", title: "支出分析" },
      { path: "/bookkeeping/expenditure/chart", title: "支出图表" },
      { path: "/bookkeeping/category", title: "分类管理" }
    ]
  },
  {
    key: "electric-vehicle",
    title: "电车",
    icon: Car,
    defaultPath: "/electric-vehicle/vehicles",
    children: [
      { path: "/electric-vehicle/vehicles", title: "车辆管理" },
      { path: "/electric-vehicle/costs", title: "成本记录" },
      { path: "/electric-vehicle/charging", title: "充电记录" },
      { path: "/electric-vehicle/statistics", title: "统计分析" },
      { path: "/electric-vehicle/oil-config", title: "油车配置" },
      { path: "/electric-vehicle/gasoline-prices", title: "油价列表" }
    ]
  },
  {
    key: "lottery",
    title: "彩票",
    icon: Ticket,
    defaultPath: "/lottery/buy",
    children: [
      { path: "/lottery/buy", title: "彩票购买" },
      { path: "/lottery/result", title: "开奖结果" },
      { path: "/lottery/statistics", title: "统计分析" },
      { path: "/lottery/statistics-item", title: "统计项" },
      { path: "/lottery/simulation/ssq", title: "双色球模拟" },
      { path: "/lottery/simulation/kl8", title: "快乐8模拟" },
      { path: "/lottery/data-fetch", title: "数据抓取" }
    ]
  },
  {
    key: "download-subscription",
    title: "下载订阅",
    icon: Download,
    defaultPath: "/download-subscription/aria2",
    children: [
      { path: "/download-subscription/aria2", title: "Aria2管理" },
      { path: "/download-subscription/download-manage", title: "下载管理" },
      { path: "/download-subscription/rss", title: "RSS阅读器" },
      { path: "/download-subscription/rss-sources", title: "RSS源" },
      { path: "/download-subscription/rss-mirror-items", title: "RSS镜像" },
      { path: "/download-subscription/rss-word-segments", title: "分词统计" },
      { path: "/download-subscription/filterKeyword", title: "关键词过滤" }
    ]
  },
  {
    key: "telegram",
    title: "Telegram",
    icon: Send,
    defaultPath: "/telegram/tg/login",
    children: [
      { path: "/telegram/tg/login", title: "TG登录" },
      { path: "/telegram/media", title: "媒体管理" },
      { path: "/telegram/media/chart", title: "媒体图表" },
      { path: "/telegram/media/externalLink", title: "外部链接" }
    ]
  },
  {
    key: "system",
    title: "系统",
    icon: Settings,
    defaultPath: "/system/configuration",
    children: [
      { path: "/system/configuration", title: "配置管理" },
      { path: "/system/dynamicIp", title: "动态IP" },
      { path: "/system/fileUpload", title: "文件上传" },
      { path: "/system/logViewer", title: "日志查看" },
      { path: "/system/permission-management", title: "权限管理" },
      { path: "/system/user-management", title: "用户管理" }
    ]
  }
];

export function findNavGroupByPath(path: string): NavGroup {
  for (const group of navGroups) {
    if (group.children.some(child => child.path === path)) {
      return group;
    }
  }
  return navGroups[0];
}

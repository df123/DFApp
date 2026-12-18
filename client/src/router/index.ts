import {
  createRouter,
  createWebHistory,
  type RouteRecordRaw
} from "vue-router";
import { restoreAuthSession } from "@/stores/auth";
import { getAppConfig } from "@/utils/config";

const AppShell = () => import("@/layout/AppShell.vue");

const routes: RouteRecordRaw[] = [
  {
    path: "/login",
    name: "Login",
    component: () => import("@/views/login/index.vue"),
    meta: { title: "登录", public: true }
  },
  {
    path: "/login/reset-password",
    name: "ResetPassword",
    component: () => import("@/views/login/reset-password.vue"),
    meta: { title: "重置密码", public: true }
  },
  {
    path: "/",
    component: AppShell,
    redirect: "/welcome",
    children: [
      {
        path: "welcome",
        name: "Welcome",
        component: () => import("@/views/welcome/index.vue"),
        meta: { title: "首页" }
      },
      // 记账管理
      {
        path: "bookkeeping",
        redirect: "/bookkeeping/expenditure"
      },
      {
        path: "bookkeeping/expenditure",
        name: "Expenditure",
        component: () => import("@/views/bookkeeping/expenditure/index.vue"),
        meta: { title: "支出管理" }
      },
      {
        path: "bookkeeping/expenditure/analysis",
        name: "ExpenditureAnalysis",
        component: () => import("@/views/bookkeeping/expenditure/analysis.vue"),
        meta: { title: "支出分析" }
      },
      {
        path: "bookkeeping/expenditure/chart",
        name: "ExpenditureChart",
        component: () => import("@/views/bookkeeping/expenditure/chart.vue"),
        meta: { title: "支出图表" }
      },
      {
        path: "bookkeeping/category",
        name: "Category",
        component: () => import("@/views/bookkeeping/category/index.vue"),
        meta: { title: "分类管理" }
      },
      // 电车管理
      {
        path: "electric-vehicle",
        redirect: "/electric-vehicle/vehicles"
      },
      {
        path: "electric-vehicle/vehicles",
        name: "ElectricVehicles",
        component: () =>
          import("@/views/electric-vehicle/vehicles/index.vue"),
        meta: { title: "车辆管理" }
      },
      {
        path: "electric-vehicle/costs",
        name: "ElectricVehicleCosts",
        component: () => import("@/views/electric-vehicle/costs/index.vue"),
        meta: { title: "成本记录" }
      },
      {
        path: "electric-vehicle/charging",
        name: "ElectricVehicleCharging",
        component: () =>
          import("@/views/electric-vehicle/charging/index.vue"),
        meta: { title: "充电记录" }
      },
      {
        path: "electric-vehicle/statistics",
        name: "ElectricVehicleStatistics",
        component: () =>
          import("@/views/electric-vehicle/statistics/index.vue"),
        meta: { title: "统计分析" }
      },
      {
        path: "electric-vehicle/oil-config",
        name: "ElectricVehicleOilConfig",
        component: () =>
          import("@/views/electric-vehicle/oil-config/index.vue"),
        meta: { title: "油车参数配置" }
      },
      {
        path: "electric-vehicle/gasoline-prices",
        name: "GasolinePrices",
        component: () =>
          import("@/views/electric-vehicle/gasoline-prices/index.vue"),
        meta: { title: "油价列表" }
      },
      // 彩票管理
      {
        path: "lottery",
        redirect: "/lottery/buy"
      },
      {
        path: "lottery/buy",
        name: "LotteryBuy",
        component: () => import("@/views/lottery/index.vue"),
        meta: { title: "彩票购买" }
      },
      {
        path: "lottery/result",
        name: "LotteryResult",
        component: () => import("@/views/lottery/result/index.vue"),
        meta: { title: "开奖结果" }
      },
      {
        path: "lottery/statistics",
        name: "LotteryStatistics",
        component: () => import("@/views/lottery/statistics/index.vue"),
        meta: { title: "彩票统计" }
      },
      {
        path: "lottery/statistics-item",
        name: "LotteryStatisticsItem",
        component: () => import("@/views/lottery/statistics-item/index.vue"),
        meta: { title: "统计项管理" }
      },
      {
        path: "lottery/simulation/ssq",
        name: "LotterySimulation",
        component: () => import("@/views/lottery/simulation/ssq/index.vue"),
        meta: { title: "双色球模拟" }
      },
      {
        path: "lottery/simulation/kl8",
        name: "LotteryK8",
        component: () => import("@/views/lottery/simulation/kl8/index.vue"),
        meta: { title: "快乐8模拟" }
      },
      {
        path: "lottery/data-fetch",
        name: "LotteryDataFetch",
        component: () => import("@/views/lottery/data-fetch.vue"),
        meta: { title: "数据获取测试" }
      },
      // 下载与订阅
      {
        path: "download-subscription",
        redirect: "/download-subscription/aria2"
      },
      {
        path: "download-subscription/aria2",
        name: "Aria2Subscription",
        component: () => import("@/views/aria2/index.vue"),
        meta: { title: "Aria2管理" }
      },
      {
        path: "download-subscription/download-manage",
        name: "DownloadManage",
        component: () => import("@/views/aria2/manage.vue"),
        meta: { title: "下载管理" }
      },
      {
        path: "download-subscription/rss",
        name: "Rss",
        component: () => import("@/views/rss/index.vue"),
        meta: { title: "RSS阅读器" }
      },
      {
        path: "download-subscription/rss-sources",
        name: "RssSources",
        component: () => import("@/views/rss-mirror/sources/index.vue"),
        meta: { title: "RSS源管理" }
      },
      {
        path: "download-subscription/rss-mirror-items",
        name: "RssMirrorItems",
        component: () => import("@/views/rss-mirror/items/index.vue"),
        meta: { title: "RSS镜像条目" }
      },
      {
        path: "download-subscription/rss-word-segments",
        name: "RssWordSegments",
        component: () => import("@/views/rss/word-segments.vue"),
        meta: { title: "分词统计" }
      },
      {
        path: "download-subscription/filterKeyword",
        name: "FilterKeyword",
        component: () => import("@/views/filterKeyword/index.vue"),
        meta: { title: "关键词过滤管理" }
      },
      // Telegram 管理
      {
        path: "telegram",
        redirect: "/telegram/tg/login"
      },
      {
        path: "telegram/tg/login",
        name: "TGLogin",
        component: () => import("@/views/telegram/login/index.vue"),
        meta: { title: "TG登录" }
      },
      {
        path: "telegram/media",
        name: "Media",
        component: () => import("@/views/telegram/media/index.vue"),
        meta: { title: "媒体管理" }
      },
      {
        path: "telegram/media/chart",
        name: "MediaChart",
        component: () => import("@/views/telegram/media/chart.vue"),
        meta: { title: "媒体图表" }
      },
      {
        path: "telegram/media/externalLink",
        name: "ExternalLink",
        component: () => import("@/views/telegram/media/externalLink.vue"),
        meta: { title: "外部链接管理" }
      },
      // 系统管理
      {
        path: "system",
        redirect: "/system/configuration"
      },
      {
        path: "system/configuration",
        name: "Configuration",
        component: () => import("@/views/configuration/index.vue"),
        meta: { title: "配置管理" }
      },
      {
        path: "system/dynamicIp",
        name: "DynamicIp",
        component: () => import("@/views/dynamicIp/index.vue"),
        meta: { title: "动态IP管理" }
      },
      {
        path: "system/fileUpload",
        name: "FileUpload",
        component: () => import("@/views/fileUpload/index.vue"),
        meta: { title: "文件上传管理" }
      },
      {
        path: "system/logViewer",
        name: "LogViewer",
        component: () => import("@/views/logViewer/index.vue"),
        meta: { title: "日志查看器" }
      },
      {
        path: "system/permission-management",
        name: "PermissionManagement",
        component: () => import("@/views/permission/management/index.vue"),
        meta: { title: "权限管理" }
      },
      {
        path: "system/user-management",
        name: "UserManagement",
        component: () => import("@/views/user-management/index.vue"),
        meta: { title: "用户管理" }
      },
      // 错误页
      {
        path: "error/403",
        name: "Error403",
        component: () => import("@/views/error/403.vue"),
        meta: { title: "403" }
      },
      {
        path: "error/404",
        name: "Error404",
        component: () => import("@/views/error/404.vue"),
        meta: { title: "404" }
      },
      {
        path: "error/500",
        name: "Error500",
        component: () => import("@/views/error/500.vue"),
        meta: { title: "500" }
      }
    ]
  },
  {
    path: "/:pathMatch(.*)*",
    redirect: "/error/404"
  }
];

const router = createRouter({
  history: createWebHistory("/"),
  routes
});

router.beforeEach(to => {
  const appTitle = getAppConfig().title || "DFApp";
  const pageTitle = to.meta?.title as string | undefined;
  document.title = pageTitle ? `${pageTitle} | ${appTitle}` : appTitle;

  const isAuthenticated = restoreAuthSession();
  const isPublic = Boolean(to.meta?.public);

  if (!isAuthenticated && !isPublic) {
    return "/login";
  }

  if (isAuthenticated && to.path === "/login") {
    return "/welcome";
  }

  return true;
});

export default router;

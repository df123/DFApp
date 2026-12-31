using System.Threading.Tasks;
using DFApp.Web.Data.Configuration;
using DFApp.Web.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace DFApp.Web.DTOs.Lottery
{
    /// <summary>
    /// 彩票常量，定义彩票类型和相关配置
    /// </summary>
    public static class LotteryConst
    {
        /// <summary>
        /// 双色球中文名称
        /// </summary>
        public const string SSQ = "双色球";

        /// <summary>
        /// 快乐8中文名称
        /// </summary>
        public const string KL8 = "快乐8";

        /// <summary>
        /// 双色球英文名称（用于代理API请求）
        /// </summary>
        public const string SSQ_ENG = "ssq";

        /// <summary>
        /// 快乐8英文名称（用于代理API请求）
        /// </summary>
        public const string KL8_ENG = "kl8";

        /// <summary>
        /// 双色球起始期号代码
        /// </summary>
        public const string SSQ_START_CODE = "2013001";

        /// <summary>
        /// 快乐8起始期号代码
        /// </summary>
        public const string KL8_STRAT_CODE = "2020001";

        /// <summary>
        /// 七乐彩中文名称
        /// </summary>
        public const string QLC = "七乐彩";

        /// <summary>
        /// 七乐彩英文名称（用于中福彩代理API请求）
        /// </summary>
        public const string QLC_ENG = "qlc";

        /// <summary>
        /// 七乐彩起始期号代码
        /// </summary>
        public const string QLC_START_CODE = "2013001";

        /// <summary>
        /// 超级大乐透中文名称
        /// </summary>
        public const string DLT = "超级大乐透";

        /// <summary>
        /// 超级大乐透官方游戏编号（体彩 API）
        /// </summary>
        public const string DLT_GAME_NO = "85";

        /// <summary>
        /// 7星彩中文名称
        /// </summary>
        public const string QXC = "7星彩";

        /// <summary>
        /// 7星彩官方游戏编号（体彩 API）
        /// </summary>
        public const string QXC_GAME_NO = "04";

        /// <summary>
        /// 排列5中文名称
        /// </summary>
        public const string PL5 = "排列5";

        /// <summary>
        /// 排列5官方游戏编号（体彩 API）
        /// </summary>
        public const string PL5_GAME_NO = "350133";

        /// <summary>
        /// 香港六合彩中文名称
        /// </summary>
        public const string HK_MARKSIX = "香港六合彩";

        /// <summary>
        /// 香港六合彩代码
        /// </summary>
        public const string HK_MARKSIX_CODE = "marksix";

        /// <summary>
        /// 香港赛马会六合彩官方 GraphQL 接口
        /// </summary>
        public const string HKJC_GRAPHQL_URL = "https://info.cld.hkjc.com/graphql/base/";

        /// <summary>
        /// 港元兑人民币实时汇率接口
        /// </summary>
        public const string HKD_FX_API_URL = "https://open.er-api.com/v6/latest/HKD";

        /// <summary>
        /// 港元兑人民币兜底参考汇率（实时接口不可用时使用）
        /// </summary>
        public const decimal DEFAULT_HKD_TO_CNY_RATE = 0.8513m;

        /// <summary>
        /// 体彩历史开奖官方接口基础地址
        /// </summary>
        public const string SPORTTERY_API_BASE_URL = "https://webapi.sporttery.cn";

        /// <summary>
        /// 高额奖金分析核心门槛（元）
        /// </summary>
        public static readonly decimal[] HighPrizeThresholds =
        [
            100_000m,
            1_000_000m,
            3_000_000m,
            5_000_000m,
            10_000_000m
        ];

        /// <summary>
        /// 代理服务器配置键
        /// </summary>
        public const string LOTTERY_PROXY_URL_KEY = "LotteryProxy:Url";

        /// <summary>
        /// 数据库配置模块名（AppConfigurationInfo 表）
        /// </summary>
        public const string MODULE_NAME = "DFApp.Web.Lottery";

        /// <summary>
        /// 代理共享密钥在 AppConfigurationInfo 表中的配置名称
        /// </summary>
        public const string LOTTERY_PROXY_TOKEN_NAME = "LotteryProxyToken";

        /// <summary>
        /// 获取彩票代理服务器URL
        /// </summary>
        /// <param name="configuration">配置对象</param>
        /// <returns>代理服务器地址</returns>
        public static string GetLotteryProxyUrl(IConfiguration configuration)
        {
            return configuration[LOTTERY_PROXY_URL_KEY] ?? "http://localhost:5000";
        }

        /// <summary>
        /// 获取彩票代理共享密钥：只读数据库配置（AppConfigurationInfo），
        /// 未配置或为空返回 null，表示代理未启用令牌校验
        /// </summary>
        /// <param name="configurationInfoRepository">配置信息仓储</param>
        /// <returns>共享密钥</returns>
        public static async Task<string?> GetLotteryProxyTokenAsync(
            IConfigurationInfoRepository configurationInfoRepository)
        {
            try
            {
                string dbToken = await configurationInfoRepository.GetConfigurationInfoValue(
                    LOTTERY_PROXY_TOKEN_NAME, MODULE_NAME);
                if (!string.IsNullOrWhiteSpace(dbToken))
                {
                    return dbToken;
                }
            }
            catch (BusinessException)
            {
                // 数据库未配置该参数时不携带令牌
            }

            return null;
        }
    }
}

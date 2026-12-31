-- 34-lottery-analysis-indexes-and-sync-log.sql
-- 为彩票开奖结果与奖级表补充分析查询复合索引，并创建采集审计日志表 AppLotterySyncLog
-- 本脚本完全幂等，可重复执行

CREATE INDEX IF NOT EXISTS "IX_AppLotteryResult_Name_Code"
    ON "AppLotteryResult" ("Name", "Code");

CREATE INDEX IF NOT EXISTS "IX_AppLotteryResult_Name_Date"
    ON "AppLotteryResult" ("Name", "Date");

CREATE INDEX IF NOT EXISTS "IX_AppLotteryPrizegrades_LotteryResultId_Type"
    ON "AppLotteryPrizegrades" ("LotteryResultId", "Type");

CREATE TABLE IF NOT EXISTS "AppLotterySyncLog" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_AppLotterySyncLog" PRIMARY KEY AUTOINCREMENT,
    "LotteryName" TEXT NOT NULL,
    "Source" TEXT NOT NULL,
    "TriggerType" TEXT NOT NULL,
    "Status" TEXT NOT NULL,
    "FetchedCount" INTEGER NOT NULL DEFAULT 0,
    "InsertedCount" INTEGER NOT NULL DEFAULT 0,
    "PrizeUpdatedCount" INTEGER NOT NULL DEFAULT 0,
    "LatestCode" TEXT NULL,
    "LatestDate" TEXT NULL,
    "DurationMs" INTEGER NOT NULL DEFAULT 0,
    "ErrorMessage" TEXT NULL,
    "ConcurrencyStamp" TEXT NOT NULL,
    "CreationTime" TEXT NOT NULL,
    "CreatorId" TEXT NULL
);

CREATE INDEX IF NOT EXISTS "IX_AppLotterySyncLog_LotteryName_CreationTime"
    ON "AppLotterySyncLog" ("LotteryName", "CreationTime");

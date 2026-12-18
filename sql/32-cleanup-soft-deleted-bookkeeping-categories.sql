-- 清理记账分类表在 ABP 迁移时遗留的历史软删除数据
-- 原因：03-remove-abp-legacy-columns-from-app-tables.sql 直接移除了 IsDeleted 列，
--       未先物理删除 IsDeleted = 1 的 38 条旧分类记录，导致其在本地库重新出现
DELETE FROM AppBookkeepingCategory
WHERE Id IN (
    3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13,
    15, 16, 17, 18,
    20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30,
    32, 33, 34, 35, 36, 37,
    39, 40, 41, 42, 43, 44
)
AND NOT EXISTS (
    SELECT 1
    FROM AppBookkeepingExpenditure e
    WHERE e.CategoryId = AppBookkeepingCategory.Id
);

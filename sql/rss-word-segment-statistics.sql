-- 在 Transient.db 中执行
CREATE INDEX IF NOT EXISTS "IX_AppRssWordSegment_Statistics" ON "AppRssWordSegment" (lower("Word"), "RssMirrorItemId", "Count", "LanguageType", "Word");

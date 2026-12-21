-- 在 Transient.db 执行，先建覆盖索引再移除旧索引。
CREATE INDEX IF NOT EXISTS "IX_AppRssWordSegment_KeywordStats" ON "AppRssWordSegment" (lower("Word"), "RssMirrorItemId", "Count", "LanguageType", "Word", "PartOfSpeech", "CreationTime");
DROP INDEX IF EXISTS "IX_AppRssWordSegment_Statistics";

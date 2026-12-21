-- 在 Transient.db 执行，旧版分词的 PartOfSpeech 为空，不参与唯一约束。
CREATE INDEX IF NOT EXISTS "IX_AppRssWordSegment_CreationTime" ON "AppRssWordSegment" ("CreationTime");
CREATE UNIQUE INDEX IF NOT EXISTS "UX_AppRssWordSegment_Classified" ON "AppRssWordSegment" ("RssMirrorItemId", lower("Word")) WHERE "PartOfSpeech" IS NOT NULL;

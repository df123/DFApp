-- 修正 AppConfigurationInfo 中 aria2ws 配置的 localhost IP 拼写错误（127.0.01 -> 127.0.0.1）
-- 幂等脚本，可重复执行

UPDATE AppConfigurationInfo
SET ConfigurationValue = REPLACE(ConfigurationValue, '127.0.01', '127.0.0.1'),
    LastModificationTime = datetime('now')
WHERE ConfigurationName = 'aria2ws'
  AND ConfigurationValue LIKE '%127.0.01%';

# DFApp 数据库三机备份策略（第一阶段）

为保障个人记账等核心数据安全，采用 **3-2-1 备份架构**与 **Pull（主动只读拉取）模式**：
- **`cc`（生产主节点）**：每天北京时间 `03:00`（`19:00 UTC`）在线热备并校验。
- **`ia`（云端异地节点）**：每天北京时间 `03:15`（`19:15 UTC`）只读拉取、校验并轮转。
- **`k20`（本地物理节点）**：每天北京时间 `03:30`（`19:30 UTC`）只读拉取、校验、轮转并在失败时通过 Bark 告警。

所有 systemd timer 统一使用 UTC 时刻，避免 `ia`（UTC）与 `cc`/`k20`（CST +08:00）时区错位。

## 备份内容与排除项

- **包含**：
  - `/home/telegram/publish/DFApp.db`（通过 `sqlite3 .backup` 在线热备，安全合并 WAL，不停服）
  - `manifest.json`（备份时间、库大小、SHA256、记账分类/支出记录数、是否含词典）
  - `/home/telegram/publish/App_Data/rss-words/dictionary.json`（存在时自动随包归档）
- **不包含**：
  - `Transient.db`（可再生的 RSS 镜像与分词缓存）
  - `Logs/`、`Telegram/` 等大体积可再生或已同步文件
  - 明文凭据（`appsettings.json`、`/etc/dfapp/jwt.env`、`WTelegram.session`），防止密钥扩散到异机

## 节点配置与保留策略

| 节点 | 脚本 | 目录 | 触发时间 | 保留策略 | 告警 |
|---|---|---|---|---|---|
| `cc` | `/usr/local/sbin/dfapp-backup` | `/var/backups/dfapp` | `19:00 UTC`（03:00 CST） | 最新 7 份 | systemd 日志 |
| `ia` | `/usr/local/sbin/dfapp-backup-pull` | `/var/backups/dfapp` | `19:15 UTC`（03:15 CST） | `daily/` 30 份，`monthly/` 12 份 | 可填 `UPTIME_KUMA_PUSH_URL` |
| `k20` | `/usr/local/sbin/dfapp-backup-pull` | `/srv/backups/dfapp` | `19:30 UTC`（03:30 CST） | `daily/` 90 份，`monthly/` 永久保留 | `/usr/local/bin/k20-notify`（Bark）+ 可填 `UPTIME_KUMA_PUSH_URL` |

## 安全隔离设计

- `cc` 创建锁定密码的系统账号 `dfappbackup`，仅允许公钥登录。
- `ia` 与 `k20` 各自使用独立的 ed25519 密钥（`/root/.ssh/id_ed25519_dfapp_backup`）与固定主机指纹（`/root/.ssh/known_hosts_dfapp_backup`）。
- `cc:/home/dfappbackup/.ssh/authorized_keys` 为每把公钥强制绑定：
  `command="/usr/local/sbin/dfapp-backup-serve",restrict`
- 强制命令仅允许 `list` 与 `get <合法备份文件名>`，禁止 shell、转发、路径穿越及任何写/删操作。
- 即使 `cc` 被入侵，也不持有 `ia` 或 `k20` 的任何凭据，历史备份不受影响。

## 常用运维与恢复步骤

### 查看备份状态与定时器
```bash
systemctl list-timers --all '*dfapp-backup*' --no-pager
cat /var/backups/dfapp/last-success.json   # ia
cat /srv/backups/dfapp/last-success.json   # k20
```

### 手动触发一次备份与拉取
```bash
# cc
systemctl start dfapp-backup.service
# ia / k20
systemctl start dfapp-backup-pull.service
```

### 从备份恢复 `DFApp.db`
1. 从 `ia` 或 `k20` 选定一份归档并校验 SHA256：
   ```bash
   sha256sum -c dfapp-backup-YYYYMMDD-HHMMSS.sha256
   mkdir -p /tmp/dfapp-restore
   tar -xzf dfapp-backup-YYYYMMDD-HHMMSS.tar.gz -C /tmp/dfapp-restore
   ```
2. 校验解压出的数据库：
   ```bash
   sqlite3 /tmp/dfapp-restore/DFApp.db "PRAGMA integrity_check;"
   ```
3. 停止 `cc` 后端服务，备份当前损坏/旧库，移除旧 WAL/SHM 后覆盖恢复并修正属主：
   ```bash
   systemctl stop DF.Telegram.Web.service
   cp -a /home/telegram/publish/DFApp.db /home/telegram/DFApp.db.before-restore
   rm -f /home/telegram/publish/DFApp.db-wal /home/telegram/publish/DFApp.db-shm
   cp -f /tmp/dfapp-restore/DFApp.db /home/telegram/publish/DFApp.db
   # 如备份含自定义分词词典，按需恢复
   if [ -f /tmp/dfapp-restore/rss-words/dictionary.json ]; then
     mkdir -p /home/telegram/publish/App_Data/rss-words
     cp -f /tmp/dfapp-restore/rss-words/dictionary.json /home/telegram/publish/App_Data/rss-words/dictionary.json
   fi
   chown -R telegram:telegram /home/telegram/publish/DFApp.db /home/telegram/publish/App_Data
   systemctl start DF.Telegram.Web.service
   ```
4. 清理 `/tmp/dfapp-restore` 并检查 `systemctl status DF.Telegram.Web.service` 及页面数据。

## 后续可选加固
在 `k20` 的 Uptime Kuma 中新增两个 Push 监控（心跳超时 26 小时），将推送 URL 分别写入 `ia` 与 `k20` 的 `/etc/default/dfapp-backup-pull` 中的 `UPTIME_KUMA_PUSH_URL` 字段，即可监控静默停摆。

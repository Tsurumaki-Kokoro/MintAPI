# 数据库初始化与迁移

## 全新初始化

1. 创建空数据库（默认库名 `mintapi`）：

```sql
CREATE DATABASE `mintapi` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
```

2. 配置好 `ConnectionStrings:DefaultConnection` 后启动服务，程序会自动应用全部 EF Core 迁移。如需手动执行，设置连接串后运行：

```sh
dotnet tool restore
dotnet tool run dotnet-ef database update --project MintAPI/MintAPI.csproj --startup-project MintAPI/MintAPI.csproj
```

初始化后包含 8 张业务表（`user`、`user_osu_info_history`、`score_history`、`history_task_run`、`best_play_snapshot`、`player_watch`、`player_subscription`、`player_watch_event`）及 `__EFMigrationsHistory`。

## 开发者：新增与审查迁移

迁移工具版本固定在 `.config/dotnet-tools.json`：

```sh
dotnet tool restore
dotnet tool run dotnet-ef migrations add <Name> --project MintAPI/MintAPI.csproj --startup-project MintAPI/MintAPI.csproj --output-dir Data/Migrations
dotnet tool run dotnet-ef migrations script --project MintAPI/MintAPI.csproj --startup-project MintAPI/MintAPI.csproj
```

- `AppDbContextFactory` 支持在无数据库或 Redis 连接时生成迁移，但执行 `database update` 需提供实际连接串。
- 提交时应同时包含迁移文件与模型快照；生产环境升级前请先审查生成的 SQL 并备份数据库。

## 旧版本升级指引

> [!NOTE]
> 以下内容仅用于**旧版数据库升级**，全新部署可直接跳过。

### 从旧版 `EnsureCreated` 数据库接管

旧版数据库已有 `user` 和 `user_osu_info_history` 表但缺少 `__EFMigrationsHistory` 记录时，服务会拒绝启动以防冲突。每个旧库只需执行一次以下步骤：

1. 停止写入并备份数据库。
2. 执行 `SHOW CREATE TABLE user;` 与 `SHOW CREATE TABLE user_osu_info_history;`，对照 [`InitialCreate`](../../MintAPI/Data/Migrations/20260930023304_InitialCreate.cs) 核对表名、列类型、可空性、主键及索引；如有差异先修正。
3. 确认 `__EFMigrationsHistory` 尚无记录后，在目标库执行基线登记 SQL：

```sql
CREATE TABLE IF NOT EXISTS `__EFMigrationsHistory` (
    `MigrationId` varchar(150) CHARACTER SET utf8mb4 NOT NULL,
    `ProductVersion` varchar(32) CHARACTER SET utf8mb4 NOT NULL,
    CONSTRAINT `PK___EFMigrationsHistory` PRIMARY KEY (`MigrationId`)
) CHARACTER SET=utf8mb4;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20260930023304_InitialCreate', '9.0.4');
```

4. 确认 `__EFMigrationsHistory` 仅含该条记录，再启动新版服务自动应用后续迁移。

### 升级到 `RefineHistoryAndSubscriptions`

- **前置条件**：MySQL 8 或 MariaDB（需支持 `REGEXP_REPLACE`），数据库账号需具备临时表权限；升级前停服备份。
- **常见冲突排查**：迁移前会自动校验以下两类脏数据，若报错中止，清理对应数据后重启或重新执行 `database update` 即可：
  - `Invalid or noncanonical osu_uid`：`user` 或 `user_osu_info_history` 中存在空文本、非数字、前导零、非正数或超过 `2147483647` 的 `osu_uid`。
  - `Duplicate normalized group subscriptions`：`player_subscription` 中同一玩家、模式、平台和群存在多个别名 Scope，需人工确认保留项后清理重复记录。
- **回退**：回退迁移会删除新增列，并在 `total_hits` 越界或 Scope 冲突时拒绝执行；生产环境应优先从备份恢复。

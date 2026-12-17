# 配置参考

## 配置加载与生效

配置按以下优先级叠加（后者覆盖前者）：

1. `appsettings.json`
2. `appsettings.<Environment>.json`
3. `MINTAPI_CONFIG_FILE` 指定的 JSON 文件
4. 环境变量（层级使用双下划线 `__`，例如 `OsuApi__ClientSecret`）
5. 命令行参数

修改配置后需**重启服务**生效。

| 独立环境变量 | 说明 |
| --- | --- |
| `MINTAPI_CONFIG_FILE` | 指定外部 JSON 配置文件（预编译包安装器自动配置） |
| `PLAYWRIGHT_BROWSERS_PATH` | Playwright 浏览器目录；未设置且程序目录下存在 `browsers/` 时自动使用 |
| `ASPNETCORE_URLS` / `Urls` | 服务监听地址 |

## 核心配置

| 键 | 默认值 | 说明 |
| --- | --- | --- |
| `ApiKey` | `""`（必填） | 业务接口 `access_token` 请求头鉴权密钥 |
| `OsuApi:ClientId` | `24578`（必填） | osu! OAuth 应用 Client ID |
| `OsuApi:ClientSecret` | `""`（必填） | osu! OAuth 应用 Client Secret |
| `OsuApi:RateLimitPerMinute` | `50` | osu! API 全局每分钟请求限额 |
| `OsuApi:QueueLimit` | `100` | osu! API 限流排队上限 |
| `ConnectionStrings:DefaultConnection` | 必填 | MySQL / MariaDB 连接字符串 |
| `ConnectionStrings:Redis` | 必填 | Redis 连接字符串 |
| `AllowedHosts` | `"*"` | 允许的 Host 头 |

## 存储路径

| 键 | 默认值 | 说明 |
| --- | --- | --- |
| `CacheDir` | `"cache"` | 资源下载与预览缓存目录 |
| `Storage:LogDirectory` | `"logs"` | 文件日志目录，与 `/task/pack_logs` 共用 |
| `Storage:TokenCacheDirectory` | `null` | OAuth 令牌缓存目录；为空时使用程序目录下 `token_cache` |

- 相对路径以应用 `ContentRootPath` 为基准，三个目录不可相同或互相嵌套。
- `POST /task/clear_cache` 清理磁盘资源与预览缓存，保留用户自定义背景（`user_bg`）、Redis 缓存与 OAuth 令牌。

## 渲染、预览与并发

| 键 | 默认值 | 范围 / 说明 |
| --- | --- | --- |
| `Rendering:MaxConcurrency` | `4` | Playwright 进程级最大并发渲染数 |
| `Rendering:TimeoutMs` | `8000` | 单次页面渲染超时（毫秒） |
| `BeatmapPreview:ExecutablePath` | `"tools/osu-preview/osu-beatmap-preview-cli"` | 预览引擎路径（Windows 自动补 `.exe`） |
| `BeatmapPreview:MaxConcurrency` | `1` | > 0，进程级最大预览并发 |
| `BeatmapPreview:ImageTimeoutSeconds` | `120` | > 0，PNG/GIF 生成超时（秒） |
| `BeatmapPreview:VideoTimeoutSeconds` | `300` | > 0，MP4 生成超时（秒） |
| `BeatmapPreview:MaxVideoDurationSeconds` | `60` | 30–60，视频最大时长（秒） |
| `BeatmapPreview:MaxGifDurationSeconds` | `12` | 6–12，GIF 单片段最大时长（秒） |
| `Concurrency:PpCalculation` | `4` | 1–64，单次分析任务的并行 PP 计算数 |
| `Concurrency:CoverDownload` | `4` | 1–64，单次任务的并行封面下载数 |

## 历史采集与玩家动态订阅

### `History`

| 键 | 默认值 | 范围 / 说明 |
| --- | --- | --- |
| `Enabled` | `true` | 每日自动采集开关 |
| `TimeZone` | `"Asia/Shanghai"` | IANA 或系统时区 ID |
| `InfoTime` | `"00:00"` | 资料与 BP 快照采集时间（`HH:mm`） |
| `ScoreTime` | `"02:00"` | 成绩采集时间（`HH:mm`，须 `>= InfoTime`） |
| `CatchUpOnStartup` | `true` | 启动时是否补跑当天已到时间的任务 |
| `ScoreCollectionEnabled` | `true` | 是否采集无榜谱面成绩 |
| `SummarySessionGapMinutes` | `20` | 两次尝试间隔超过该分钟数时分为两个时段，范围 1–180 |
| `SummaryStarRequests` | `6` | 每次复盘最多额外请求的官方难度属性数，范围 0–30，0 禁止额外请求。有效星级缓存 12 小时 |
| `SummaryCollectionEnabled` | `false` | 与 `Enabled`、`ScoreCollectionEnabled` 同时开启后，定时采集也保存有榜成绩摘要，复盘查询会补存最近成绩。使用现有 `score_history` 表，按成绩 ID 去重，不自动清理，启用前预留数据库空间。关闭时仍可查询实时和已存数据。 |
| `BestSnapshotEnabled` | `true` | 是否每日采集四模式前 100 BP 快照（用于周报） |
| `RecentLimit` | `200` | 1–1000，单次拉取最近成绩上限 |
| `OsuTrackEnabled` | `true` | 是否启用 osu!track 只读查询 |
| `OsuTrackDefaultDays` | `365` | 1–3650，osu!track 默认查询天数 |

### `PlayerWatch`

| 键 | 默认值 | 范围 / 说明 |
| --- | --- | --- |
| `Enabled` | `true` | 玩家动态订阅开关 |
| `PollSeconds` | `300` | 60–86400，轮询间隔（秒） |
| `SubscriptionDays` | `7` | 1–90，订阅有效期与事件保留天数 |
| `MaxTrackedUsers` | `100` | 1–1000，最大同时追踪的玩家/模式组合数 |

共享数据库的多实例需保持 `History` 配置一致；`PlayerWatch` 与其他接口共用 `OsuApi` 全局限流。接口说明见 [玩家历史趋势](../api/users.md#历史趋势) 与 [玩家动态订阅](../api/player-watch.md)。

## 多人比赛实时追踪（`MatchLive`）

| 键 | 默认值 | 范围 / 说明 |
| --- | --- | --- |
| `PollSeconds` | `10` | ≥ 10，房间轮询间隔（秒） |
| `PollConcurrency` | `2` | 1–64，单轮并发轮询场次 |
| `RequestBudgetPerMinute` | `24` | 1–1000，须小于 `OsuApi:RateLimitPerMinute` |
| `MaxMatches` | `4` | 1–50，最大同时追踪房间数 |
| `MaxSubscriptionsPerScope` | `3` | 1–10，单 scope 最大订阅数 |
| `LeaseMinutes` | `30` | ≥ 1，订阅租期（分钟） |
| `RetentionMinutes` | `60` | ≥ 1，无订阅房间的状态保留时长（分钟） |
| `StateTtlHours` | `48` | 1–87600，Redis 状态 TTL（小时） |
| `MaxUpdates` | `1000` | ≥ 100，单场保留最近更新条数 |
| `MockEnabled` | `false` | 模拟房间开关（仅开发环境生效） |
| `MockAutoAdvanceSeconds` | `30` | 0 或 ≥ 10，模拟状态自动推进间隔（0 为手动） |

实时比赛追踪仅支持单实例部署。

## 资源下载源与超时（`Downloads`）

| 键 | 默认值 | 范围 / 说明 |
| --- | --- | --- |
| `TimeoutSeconds` | `100` | 1–86400，头像、徽章、谱面与背景下载超时（秒） |
| `BannerTimeoutSeconds` | `8` | 1–86400，用户 Banner 下载超时（秒） |
| `ListCoverTimeoutSeconds` | `5` | 1–86400，列表封面下载超时（秒） |
| `SearchCoverTimeoutSeconds` | `8` | 1–86400，搜索封面下载超时（秒） |
| `OsuTrackTimeoutSeconds` | `10` | 1–86400，osu!track 请求超时（秒） |
| `MaxSearchCoverBytes` | `4194304` | 1–1073741824，搜索封面最大字节数 |
| `OsuTrackBaseUrl` | `"https://osutrack-api.ameo.dev/"` | 须为以 `/` 结尾的 HTTPS 地址 |
| `BeatmapSources` | 官方 osu! → osu.direct | `.osu` 下载源数组，支持 `{beatmapId}` |
| `BackgroundSources` | osu.direct → Nerinyan → Sayobot | 背景下载源数组，支持 `{beatmapId}`、`{setId}`、`{backgroundName}` |
| `CoverUrlTemplate` | 官方 `cover@2x.jpg` | 封面模板，支持 `{setId}` |
| `SeasonalBackgroundsUrl` | 官方 seasonal-backgrounds | 季节背景列表地址 |
| `SearchCoverAllowedHosts` | `["assets.ppy.sh"]` | 搜索封面下载域名白名单 |

- URL 与模板均须为无凭据、无 fragment 的 HTTPS 地址。
- 数组在 .NET 多层配置中按索引合并；缩短数组请直接编辑主配置文件。更换封面域名时需同步更新 `SearchCoverAllowedHosts`。

## 缓存有效期（`CachePolicy`）

| 键 | 默认值 | 单位与说明 |
| --- | --- | --- |
| `AvatarHours` | `24` | 小时（正整数，上限约 10 年） |
| `BannerHours` | `24` | 小时（正整数） |
| `SearchSeconds` | `120` | 秒（正整数） |
| `SearchCoverMinutes` | `30` | 分钟（正整数） |
| `OsuTrackMinutes` | `10` | 分钟（正整数） |
| `BeatmapFileHours` | `0` | 小时（`0` 表示永久缓存） |
| `BackgroundHours` | `0` | 小时（`0` 表示永久缓存） |
| `BadgeHours` | `0` | 小时（`0` 表示永久缓存） |
| `ListCoverHours` | `0` | 小时（`0` 表示永久缓存） |
| `PreviewArtifactHours` | `0` | 小时（`0` 表示永久缓存） |

缓存到期后在下次请求时按需刷新，不运行定时清理任务；修改下载源后如需立即刷新，可调用 `POST /task/clear_cache`。

## 日志策略

`Logging:LogLevel` 控制日志级别（`Trace`、`Debug`、`Information`、`Warning`、`Error`、`Critical`、`None`），`Default` 默认为 `Information`。

| `LogFiles` 下的键 | 默认值 | 说明 |
| --- | --- | --- |
| `Enabled` | `true` | 文件日志开关 |
| `ConsoleEnabled` | `true` | 控制台日志开关 |
| `FileName` | `".log"` | 仅文件名，目录由 `Storage:LogDirectory` 决定 |
| `RollingInterval` | `"Day"` | `Infinite`、`Year`、`Month`、`Day`、`Hour`、`Minute` |
| `RetainedFileCountLimit` | `31` | > 0，保留日志文件数 |
| `FileSizeLimitBytes` | `1073741824` | > 0，单文件大小上限（字节） |
| `RollOnFileSizeLimit` | `false` | 达上限后是否立即切分新文件 |
| `OutputTemplate` | 见 `appsettings.json` | 日志行输出模板 |

不要在 `Serilog:WriteTo` 中重复注册 Console 或 File sink。

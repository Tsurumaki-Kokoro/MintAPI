# MintAPI 渲染索引与预览导出

本表汇总当前渲染主题、模板、尺寸/署名约定、集成测试与预览环境变量，便于快速定位目标文件并导出真实 PNG/HTML 对照图。

| 输出场景 | 主题 / 渲染器与模板 | 画布尺寸与署名 | 集成测试 | 预览导出与素材环境变量 |
|---|---|---|---|---|
| 单成绩 / 成绩列表 / BP Fix / 新 BP | `MintAPI/Rendering/ScoreTheme/DefaultScoreTheme.cs`<br>`templates/default/{single,index,list}.html`、`templates/yaowan/index.html` | `default` 宽 1500（compact `height=0`，其余计算高度，含署名）；`yaowan` 宽 1500（无默认署名） | `ScoreRenderingTests`、`BpFixRenderingTests`、`NewBestPlaysControllerTests` | `SCORE_PREVIEW_DIR`、`SCORE_PREVIEW_AVATAR`、`SCORE_PREVIEW_IMAGE`、`SCORE_PREVIEW_BG_ROOT` |
| 玩家信息 | `MintAPI/Rendering/UserInfoTheme/DefaultUserInfoTheme.cs`<br>`templates/{default,yaowan}/index.html` | `default` 1500×0（含署名）；`yaowan` 1000×1350（无默认署名） | `UserInfoRenderingTests` | `USER_INFO_PREVIEW_DIR`、`USER_INFO_PREVIEW_BANNER`、`USER_INFO_PREVIEW_AVATAR`、`USER_INFO_PREVIEW_BADGES` |
| Avatar Card | `MintAPI/Rendering/AvatarCardTheme/AvatarCardTheme.cs` | 512×512（**禁止署名 / 水印 / 日期**） | `AvatarCardRenderingTests` | 默认输出到 `<TempPath>/mintapi-avatar-card-preview` |
| 单谱面 / 谱面集 / BPM | `MintAPI/Rendering/BeatmapTheme/DefaultBeatmapTheme.cs`、`BeatmapBpmTheme.cs`、`BeatmapStrainChart.cs`、`BeatmapBpmChart.cs`<br>`templates/default/{beatmap,beatmapset,bpm}.html`、`templates/yaowan/{beatmap,beatmapset}.html` | `default` beatmap 2000×计算、beatmapset 1500×计算、bpm 2000×0（含署名）；`yaowan` 宽 1200（无默认署名） | `BeatmapInfoRenderingTests` | `BEATMAP_INFO_PREVIEW_DIR`、`BEATMAP_INFO_PREVIEW_AVATAR`、`BEATMAP_INFO_PREVIEW_BG`、`BEATMAP_ANALYSIS_ASSET_DIR` |
| 谱面搜索 | `MintAPI/Rendering/BeatmapSearchTheme/BeatmapSearchTheme.cs`<br>`templates/search.html` | 900×0（含署名） | `BeatmapSearchRenderingTests` | `MINT_SEARCH_PREVIEW_DIR` |
| BP / 表现分析 | `MintAPI/Rendering/PerformanceAnalyzeTheme/PerformanceAnalyzeTheme.cs`<br>`templates/default/index.html` | 2000×1800（含署名） | `PerformanceAnalyzeRenderingTests` | `BP_ANALYSIS_PREVIEW_DIR`、`BP_ANALYSIS_PREVIEW_AVATAR`、`BP_ANALYSIS_PREVIEW_BG_ROOT` |
| 多人历史 / Rating / Live | `MintAPI/Rendering/MultiplayerTheme/MultiplayerTheme.cs`<br>`templates/default/{history,rating,live}.html` | 1500×0（含署名） | `MultiplayerRenderingTests`、`MatchLiveHttpTests` | `MULTIPLAYER_PREVIEW_DIR` |
| 玩家周报 / 对比 | `MintAPI/Rendering/PlayerFeatures/PlayerFeatureRenderer.cs`<br>`templates/{weekly,comparison}.html` | 1200×0（含署名） | `PlayerFeatureRenderingTests`、`PlayerFeatureTests` | `PLAYER_FEATURE_PREVIEW_DIR`、`PLAYER_FEATURE_AVATAR`、`PLAYER_FEATURE_BANNER`、`PLAYER_FEATURE_BACKGROUND` |
| 历史趋势 / 本地记录 | `MintAPI/Services/HistoryRenderer.cs` | 趋势 1000×1040、成绩 1100×(300+72n)（含署名） | `HistoryRenderingTests`、`HistoryAttributionRenderingTests` | 默认输出到 `<TempPath>/mintapi-history-preview` |
| 玩家排名 | `MintAPI/Services/UserRankingRenderer.cs` | Top5 1440×0、全量 1080×0（含署名） | `UserRankingRenderingTests` | `RANKING_PREVIEW_DIR` |
| 指令帮助海报 | `MintAPI/Rendering/HelpTheme/HelpTheme.cs`<br>`help.html` | 2800×0（含署名） | `HelpRenderingTests` | `MINTHELP_PREVIEW_DIR` |

## 常用导出与验收提示

- **定向导出预览图（输出到 `/tmp`，不污染仓库）**：
  ```bash
  SCORE_PREVIEW_DIR=/tmp/mintapi-preview/score dotnet test tests/MintAPI.Tests --filter FullyQualifiedName~ScoreRenderingTests
  ```
- **高度与署名机制**：
  - `MintAPI/Services/PlaywrightRenderer.cs` 在 `height == 0` 时等待 `document.fonts.ready` 后按 `body.getBoundingClientRect().height` 测量裁切。
  - `MintAPI/Rendering/RenderAttribution.cs` 按 `height > 0`（`position:fixed` 右下角）或 `height == 0`（`position:relative` 文档流底部）注入署名。
  - 集成测试通过 `RenderingAttributionAssertions.CheckAsync` 校验署名存在性、可见性与无重叠。

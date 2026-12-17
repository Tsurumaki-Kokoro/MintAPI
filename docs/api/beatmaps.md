# 谱面信息、搜索与预览

谱面搜索图片通过响应头 `X-Beatmap-Rows` 返回逗号分隔的 `图中序号:难度ID:谱面集ID:模式`，未知字段留空。

单谱面信息图片返回 `X-Beatmap-Id`、`X-Beatmapset-Id` 和 `X-Game-Mode`。图片和视频预览返回前两个 ID，旧缓存可能缺少谱面集 ID。

所有接口均通过 `access_token` 请求头鉴权。错误格式见 [鉴权与错误响应](api-errors.md)。

## 谱面与谱面集信息图

| 接口 | 用途 | 核心参数 | 输出 |
| --- | --- | --- | --- |
| `GET /beatmap/beatmap` | 单谱面信息图（含各模式 PP、难度曲线与 Mods 对比） | `beatmap_id`（必填）、`theme`（`default` \| `yaowan`） | `image/png` |
| `GET /beatmap/beatmapset` | 谱面集信息图（含基础资料与难度列表） | `beatmapset_id`（必填）、`theme`（`default` \| `yaowan`） | `image/png` |
| `GET /beatmap/cover` | 谱面背景原图 | `beatmap_id` 或 `beatmapset_id`（二选一） | `image/jpeg` |
| `GET /beatmap/bpm` | 独立 BPM 阶梯曲线与变速放大图（2000px 宽） | `beatmap_id`（必填）、`include_details`（默认 `false`） | `image/png` |

```text
GET /beatmap/beatmap?beatmap_id=1949106&theme=default
GET /beatmap/beatmapset?beatmapset_id=933630&theme=default
GET /beatmap/cover?beatmap_id=1949106
GET /beatmap/bpm?beatmap_id=5148257&include_details=true
```

- `/beatmap/bpm` 响应头 `X-Bpm-Segment-Count` 返回完整变速区间数量；无可用 BPM 数据返回 `404 RECORD_NOT_FOUND`。

## 谱面搜索

### 搜索 JSON

`GET /beatmap/search` 透传官方谱面集搜索，返回与 osu! API 一致的 JSON 结构（默认缓存 2 分钟）。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `query` | Query | 是 | — | 1–500 字符关键词或官方搜索表达式（如 `star>=5 bpm>=180`） |
| `mode` | Query | 否 | `any` | `any`、`osu`、`taiko`、`catch`、`mania` |
| `status` | Query | 否 | `any` | `any`、`leaderboard`、`ranked`、`qualified`、`loved`、`pending`、`wip`、`graveyard` |
| `sort` | Query | 否 | 官方默认 | `<字段>_asc` / `_desc`（如 `relevance_desc`、`ranked_desc`、`plays_desc`） |
| `cursor_string` | Query | 否 | — | 上次响应的游标；翻页时原样传回并保持其他参数一致 |

```text
GET /beatmap/search?query=Freedom%20Dive&mode=osu&status=ranked&sort=relevance_desc
```

响应示例（无结果时返回 `200` 且 `total: 0`）：

```json
{
  "total": 12,
  "beatmapsets": [
    {
      "id": 39804,
      "title": "Freedom Dive",
      "artist": "xi",
      "beatmaps": []
    }
  ],
  "cursor_string": "eyJ..."
}
```

### 搜索结果图片

`GET /beatmap/search/image` 接受与 `GET /beatmap/search` 相同的筛选参数，另加 `page`（默认 `1`），返回宽 900px 的列表 PNG（每页最多 5 个谱面集，最多展示 18 个难度图标）。

```text
GET /beatmap/search/image?query=Freedom%20Dive&mode=osu&status=ranked&page=1
```

| 响应头 | 说明 |
| --- | --- |
| `X-Page` | 当前官方批次内的图片页码 |
| `X-Page-Count` | 当前批次的图片总页数 |
| `X-Total` | 官方匹配的谱面集总数 |
| `X-Next-Cursor` | 下一官方批次的游标（如有） |

翻页时先递增 `page` 读完本批（到达 `X-Page-Count`），再携带 `X-Next-Cursor` 并将 `page` 重置为 `1`。

## 谱面图片与视频预览

预览引擎并发与超时设置见 [配置参考](../deploy/configuration.md#渲染预览与并发)，源码构建见 [开发指南](../dev/development.md#谱面预览引擎)。

### 图片 / 动图预览

`GET /beatmap/preview/image` 生成四模式静态 PNG 或多片段 GIF（30 FPS）。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `beatmap_id` | Query | 是 | — | 正整数谱面 ID |
| `format` | Query | 否 | `gif` | `gif` 或 `png` |
| `mods` | Query | 否 | — | 可重复传入，例如 `mods=hd&mods=hr` 或 `mods=dt1.25` |
| `convert` | Query | 否 | — | `standard`、`taiko`、`ctb`、`mania`（仅 Standard 谱面可转谱） |
| `time_points` | Query | 否 | — | 起点秒数或 `preview`，可重复传入（GIF / Standard PNG 最多 4 项） |
| `duration` | Query | 否 | `6` | GIF 每片段时长 `(0, 12]` 秒；非 Standard 区间 PNG 最长 60 秒 |
| `selection` | Query | 否 | `auto` | `auto`（预览时间 + 3 个高难段）或 `hardest`（最多 4 个高难段） |
| `show_time_labels` | Query | 否 | `true` | 是否在 GIF 片段显示时间标签 |

```text
GET /beatmap/preview/image?beatmap_id=3881559&format=gif&selection=hardest&duration=6
GET /beatmap/preview/image?beatmap_id=738063&format=png&time_points=preview
```

- 显式 `time_points` 优先于 `selection`；Standard PNG 不接受 `duration`。
- Taiko / Catch / Mania PNG 默认全谱概览；区间预览须同时传一个 `time_points` 与 `duration`。

### 带音频视频预览

`GET /beatmap/preview/video` 同步生成带音频的 MP4（30 FPS），支持 HTTP Range 请求（`206 Partial Content`）。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `beatmap_id` | Query | 是 | — | 正整数谱面 ID |
| `mods` | Query | 否 | — | 同图片预览 |
| `convert` | Query | 否 | — | 同图片预览 |
| `start` | Query | 否 | `preview` | 起点秒数或 `preview` |
| `duration` | Query | 否 | `30` | 时长（秒），最大 `60` |

```text
GET /beatmap/preview/video?beatmap_id=738063&start=preview&duration=30
```

预览引擎缺失或失败返回 `502 PREVIEW_UNAVAILABLE`；并发已满或超时返回 `503 SERVICE_BUSY`。

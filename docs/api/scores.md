# 成绩、BP 分析与同图对比

最近成绩与 BP 列表通过响应头 `X-Beatmap-Rows` 返回逗号分隔的 `图中序号:难度ID:谱面集ID:模式`，未知字段留空。

所有接口均通过 `access_token` 请求头鉴权。错误格式见 [鉴权与错误响应](api-errors.md)。

单条最近成绩、BP 和同图成绩图片通过响应头 `X-Beatmap-Id`、`X-Beatmapset-Id`、`X-Game-Mode` 返回难度 ID、谱面集 ID 和成绩模式。

## 最近游玩与 BP 列表

- `GET /score/recent_play`：渲染最近游玩单条成绩；传入 `recent_end` 时渲染列表。
- `GET /score/best_play`：渲染单条 BP 成绩。
- `GET /score/best_plays`：渲染 BP 区间列表（默认第 `1`–`10` 条）。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `platform` | Query | 是 | — | 绑定平台 |
| `platform_uid` | Query | 是 | — | 平台用户 ID |
| `game_mode` | Query | 否 | 绑定模式 | 模式 `0`–`3` |
| `recent_index` / `best_index` | Query | 否 | `1` | 起始序号（`1`–`100`） |
| `recent_end` / `best_end` | Query | 否 | `best_plays` 默认 `10` | 结束序号（含，每次最多 `20` 条，上限 `100`） |
| `include_fails` | Query | 否 | `false` | `recent_play` 是否包含失败成绩 |
| `legacy_only` | Query | 否 | 省略 | `true` 仅 Stable，`false` 含 Lazer，省略使用 API 默认 |
| `theme` | Query | 否 | `default` | 单条支持 `default` / `yaowan`；列表仅支持 `default` |

```text
GET /score/recent_play?platform=qq&platform_uid=123456&include_fails=true
GET /score/best_play?platform=qq&platform_uid=123456&best_index=3&theme=yaowan
GET /score/best_plays?platform=qq&platform_uid=123456&best_index=1&best_end=10
```

- 成功返回 `image/png`，成绩时间按 UTC 显示。
- Standard 单条图包含本地计算的 AIM / SPEED / ACC PP 分项。

## 近 N 日新增 BP

`GET /score/new_best_plays` 从当前前 200 BP 中筛选指定时间窗口内完成且仍在榜的成绩，返回 `default` 主题 PNG 列表。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `platform` | Query | 是 | — | 绑定平台 |
| `platform_uid` | Query | 是 | — | 平台用户 ID |
| `days` | Query | 否 | `1` | 向前滚动天数（`1`–`365`） |
| `game_mode` | Query | 否 | 绑定模式 | 模式 `0`–`3` |
| `legacy_only` | Query | 否 | 省略 | `true` 仅 Stable，`false` 含 Lazer |
| `mods` | Query | 否 | — | 逗号分隔 Mods 缩写（包含匹配，忽略 `CL`）；`NM` 须单独使用 |
| `first` / `last` | Query | 否 | `1` / `20` | 筛选结果起止位置（`1`–`200`，每次最多 `20` 条） |

```text
GET /score/new_best_plays?platform=qq&platform_uid=123456&days=7&mods=HD,HR&first=1&last=10
```

无匹配成绩或页码超出范围时返回 `404 RECORD_NOT_FOUND`。

## BP 补 FC 分析

`GET /score/fix` 分析绑定玩家前 100 BP 中可修复的掉连或少量 Miss 成绩（保留原 Acc 与 Mods，跳过 SS、完整 FC 及 Miss 超过物件数 1% 的成绩），最多展示收益最高的 12 条，返回 PNG。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `platform` | Query | 是 | — | 绑定平台 |
| `platform_uid` | Query | 是 | — | 平台用户 ID |
| `game_mode` | Query | 否 | 绑定模式 | 模式 `0`–`3` |
| `legacy_only` | Query | 否 | 省略 | `true` 仅 Stable，`false` 含 Lazer |

```text
GET /score/fix?platform=qq&platform_uid=123456&game_mode=0
```

没有可分析成绩时返回 `404 RECORD_NOT_FOUND`；部分计算失败保留原 PP，全部失败返回 `500 INTERNAL_ERROR`。

## BP 谱面集列表

`GET /score/best_play_beatmapsets` 提取绑定玩家前 100 BP 中的去重谱面集元数据，返回 JSON。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `platform` | Query | 是 | — | 绑定平台 |
| `platform_uid` | Query | 是 | — | 平台用户 ID |
| `game_mode` | Query | 否 | 绑定模式 | 模式 `0`–`3` |

响应示例：

```json
{
  "userId": 2,
  "username": "peppy",
  "gameMode": 0,
  "beatmapsets": [
    {
      "id": 933630,
      "title": "Example Title",
      "titleUnicode": "Example Title",
      "artist": "Artist",
      "artistUnicode": "Artist",
      "beatmapId": 1949106,
      "beatmapMode": 0
    }
  ]
}
```

## 指定谱面成绩与历史

### 单张谱面成绩图

`GET /score/user_score` 渲染指定玩家在指定谱面上的成绩 PNG（有榜谱面取官网成绩，无榜谱面取本地采集最近一条成绩）。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `platform` | Query | 是 | — | 绑定平台 |
| `platform_uid` | Query | 是 | — | 平台用户 ID |
| `beatmap_id` | Query | 是 | — | 谱面 ID |
| `game_mode` | Query | 否 | 绑定模式 | 模式 `0`–`3` |
| `theme` | Query | 否 | `default` | `default` 或 `yaowan` |

```text
GET /score/user_score?platform=qq&platform_uid=123456&beatmap_id=1949106
```

有榜无成绩返回 `404 SCORE_NOT_FOUND`；无榜且本地未收录返回 `404 LOCAL_SCORE_NOT_COLLECTED`。

### 指定谱面成绩历史列表

`GET /score/history` 按时间倒序分页返回指定谱面的成绩列表（有榜返回官网各 Mods 最佳，无榜返回本地已采集记录）。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `platform` | Query | 是 | — | 绑定平台 |
| `platform_uid` | Query | 是 | — | 平台用户 ID |
| `beatmap_id` | Query | 是 | — | 谱面 ID |
| `game_mode` | Query | 否 | 绑定模式 | 模式 `0`–`3` |
| `mods` | Query | 否 | — | 逗号分隔 Mods 缩写（精确匹配，忽略 `CL`；`NM` 为无 Mod） |
| `legacy_only` | Query | 否 | `false` | `true` 仅筛选 Stable 成绩 |
| `page` | Query | 否 | `1` | 页码（从 `1` 开始） |
| `page_size` | Query | 否 | `20` | 每页条数（`1`–`50`） |
| `format` | Query | 否 | `json` | `json` 或 `png`（PNG 时间显示 UTC） |

JSON 响应示例：

```json
{
  "user_id": 2,
  "beatmap_id": 456,
  "game_mode": 0,
  "source": "official",
  "notice": "...",
  "total": 2,
  "page": 1,
  "page_size": 20,
  "scores": []
}
```

页码超出范围返回 `404 SCORE_PAGE_NOT_FOUND`。

## 同图成绩对比

`GET /score/compare` 对比两名玩家在同一难度上的最佳匹配成绩，返回 PNG。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `left_user` | Query | 是 | — | 左侧 osu! UID 或用户名 |
| `right_user` | Query | 是 | — | 右侧 osu! UID 或用户名 |
| `beatmap_id` | Query | 是 | — | 具体难度 ID（非谱面集 ID） |
| `game_mode` | Query | 否 | `0` | 模式 `0`–`3` |
| `mods` | Query | 否 | — | 逗号分隔 Mods 缩写（精确匹配，忽略 `CL`；`NM` 为无 Mod） |
| `legacy_only` | Query | 否 | 省略 | `true` 仅 Stable，`false` 仅 Lazer，省略兼容两者 |

```text
GET /score/compare?left_user=42&right_user=43&beatmap_id=657917&game_mode=0&mods=HD,HR
```

- 双方均按“有 PP 且 PP 最高 → API 总分 → 成绩时间”优先级选取最佳匹配成绩。
- 仅在双方 Mods（含设置）、客户端类型及已知 Lazer Build 完全一致时显示优胜高亮与差值。

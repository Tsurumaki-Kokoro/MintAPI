# 用户、资料卡与排行榜

所有接口均通过 `access_token` 请求头鉴权。错误格式见 [鉴权与错误响应](api-errors.md)。

## 账号绑定

### 绑定账号

`POST /users/bind` 将平台账号与 osu! 用户绑定（默认游戏模式为 `0`）。

| 字段 | 位置 | 必填 | 说明 |
| --- | --- | --- | --- |
| `osuUsername` | Body | 是 | osu! 用户名或 UID |
| `platform` | Body | 是 | 平台标识（如 `qq`、`discord`） |
| `platformUid` | Body | 是 | 平台用户 ID |

```http
POST /users/bind
access_token: YOUR_API_KEY
Content-Type: application/json

{"osuUsername":"peppy","platform":"qq","platformUid":"123456"}
```

成功返回 `200 {"message":"bind user success"}`。已绑定返回 `409 CONFLICT`；上游查询失败返回 `502 OSU_API_UNAVAILABLE`。

### 解除绑定

`POST /users/unbind` 解除指定平台账号的绑定关系。

```http
POST /users/unbind
access_token: YOUR_API_KEY
Content-Type: application/json

{"platform":"qq","platformUid":"123456"}
```

成功返回 `200 {"message":"unbind user success"}`；未绑定返回 `404 USER_NOT_BOUND`。

### 修改默认模式

`POST /users/update_mode` 修改已绑定账号的默认游戏模式。

```http
POST /users/update_mode
access_token: YOUR_API_KEY
Content-Type: application/json

{"platform":"qq","platformUid":"123456","gameMode":0}
```

成功返回 `200 {"message":"update user game mode success"}`；未绑定返回 `404 USER_NOT_BOUND`。

### 批量筛选已绑定用户

`POST /users/bindings` 从候选平台用户列表中筛选出已绑定的用户（不请求 osu! API）。

| 字段 | 位置 | 必填 | 说明 |
| --- | --- | --- | --- |
| `platform` | Body | 是 | 平台标识 |
| `platformUids` | Body | 是 | 平台用户 ID 数组，1–100 项 |

```http
POST /users/bindings
access_token: YOUR_API_KEY
Content-Type: application/json

{"platform":"qq","platformUids":["123456","789012"]}
```

响应示例：

```json
{ "platform_uids": ["123456"] }
```

无已绑定用户时返回空数组。

## 资料卡与自定义背景

### 玩家资料卡

`GET /user_info` 渲染玩家信息卡 PNG，支持通过绑定身份或直接指定 `user_name` 查询。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `platform` | Query | 条件 | — | 绑定平台；未传 `user_name` 时与 `platform_uid` 同填 |
| `platform_uid` | Query | 条件 | — | 平台用户 ID |
| `user_name` | Query | 条件 | — | 直接指定 osu! 用户名或 UID（免绑定） |
| `game_mode` | Query | 否 | 绑定模式或 `0` | 模式 `0`–`3` |
| `compare_with` | Query | 否 | `0` | 对比 N 天前最近历史快照；`0` 或省略时对比当日快照 |
| `theme` | Query | 否 | `default` | 渲染主题：`default` 或 `yaowan` |

```text
GET /user_info?platform=qq&platform_uid=123456&theme=default
GET /user_info?user_name=peppy&game_mode=0&compare_with=7
```

成功返回 `image/png`。

### 上传自定义背景

`POST /user_info/update_background` 为已绑定用户上传资料卡背景图（当 osu! Banner 获取失败时回退使用）。

| 字段 | 位置 | 必填 | 说明 |
| --- | --- | --- | --- |
| `platform` | Form | 是 | 绑定平台 |
| `platform_uid` | Form | 是 | 平台用户 ID |
| `background_file` | Form | 是 | 非空图片文件（`multipart/form-data`） |

成功返回 `200 {"message":"Background updated successfully"}`。

### 方形名片

`GET /user_info/avatar_card` 返回 512×512 PNG 方形名片（仅包含头像、国旗与 osu! 用户名，不含水印及日期）。

| 参数 | 位置 | 必填 | 说明 |
| --- | --- | --- | --- |
| `user` | Query | 条件 | osu! UID 或用户名，优先于平台参数 |
| `platform` | Query | 条件 | 未提供 `user` 时必填 |
| `platform_uid` | Query | 条件 | 未提供 `user` 时必填 |

```text
GET /user_info/avatar_card?user=peppy
GET /user_info/avatar_card?platform=qq&platform_uid=123456
```

成功返回 `image/png`；缺少国旗时显示国家代码。

## PP 预测与 BP 分析

### 目标 PP 计算

`GET /user_info/extra/performance_control` 计算达到目标总 PP 所需的单图 PP 及在当前 BP 中的位置（使用玩家绑定模式）。

| 参数 | 位置 | 必填 | 说明 |
| --- | --- | --- | --- |
| `platform` | Query | 是 | 绑定平台 |
| `platform_uid` | Query | 是 | 平台用户 ID |
| `pp` | Query | 是 | 目标总 PP 数值 |

```text
GET /user_info/extra/performance_control?platform=qq&platform_uid=123456&pp=8000
```

响应示例：

```json
{ "required_pp": 320.5, "position": 12 }
```

### BP 综合分析图

`GET /user_info/extra/performance_analyze` 渲染绑定玩家前 100 BP 的综合分析图。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `platform` | Query | 是 | — | 绑定平台 |
| `platform_uid` | Query | 是 | — | 平台用户 ID |
| `game_mode` | Query | 否 | 绑定模式 | 模式 `0`–`3` |
| `theme` | Query | 否 | `default` | 仅支持 `default` |

成功返回 `image/png`。

## 历史趋势

`GET /user_info/history` 查询玩家每日 PP 与全球排名趋势，合并本地每日快照与 osu!track 只读数据（同日期优先本地）。调度配置见 [配置参考](../deploy/configuration.md#history)。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `platform` | Query | 是 | — | 绑定平台 |
| `platform_uid` | Query | 是 | — | 平台用户 ID |
| `game_mode` | Query | 否 | 绑定模式 | 模式 `0`–`3` |
| `days` | Query | 否 | `0` | 回溯天数 `0`–`3650`；`0` 返回全部本地历史，外部历史使用 `OsuTrackDefaultDays` |
| `format` | Query | 否 | `json` | `json` 或 `png` |

```text
GET /user_info/history?platform=qq&platform_uid=123456&days=30&format=json
```

JSON 响应示例：

```json
{
  "user_id": "2",
  "game_mode": 0,
  "sources": ["local", "osutrack"],
  "points": [
    { "date": "2026-10-18", "pp": 8120.4, "globalRank": 12345, "source": "local" }
  ]
}
```

无任何历史数据时返回 `404 HISTORY_NOT_FOUND`。

## 今日与七日游玩统计

`GET /user_info/play_summary?platform=qq&platform_uid=123456&period=last7days&game_mode=3` 返回 JSON。必填 `platform` 和 `platform_uid`，可选 `game_mode` 为 0–3，默认使用绑定模式。按 `History:TimeZone` 从今日（`today`，默认）或含今天的七个自然日（`last7days`）首日零点统计至查询时刻。

- `samples`、`passed`、`maps` 和 `days` 来自实时最近成绩与本地历史按成绩 ID 去重后的样本。每日明细只列有样本的日期。无样本返回 200 和 `samples=0`，无法据此断定未游玩。`recentLimitReached` 表示拉取达到上限，即使未达到上限也可能缺少历史记录。
- `passedAccuracyPercent` 为通过成绩的平均准确率（百分数）。`highlights` 按 PP、准确率降序，每张难度取一条，最多五条。`passedJudgments` 和 `modeMetrics` 只统计通过成绩。Standard 提供零 Miss 次数和最高连击，太鼓提供 300 占 300 与 100 之和的比例，接水果提供小果滴接取率，Mania 提供 MAX/300 比值和 `maniaKeys` 键数分布。比率为小数，未知值或分母为零时返回 null。
- `ppChange`、`rankGain`、`playCountChange`、`playSecondsChange` 以起始日资料快照为基准，缺少对应数据时为 null。排名提升为正。官方游玩次数与已收录成绩数量可能不同。
- 需要积累有榜成绩时，开启 [历史采集配置](../deploy/configuration.md) 中的 `History:SummaryCollectionEnabled`。旧记录不会自动补齐。

响应中的 `analysis` 用于生成复盘。所有 ACC 和通过率均以百分数表示，变化量以百分点表示。

- `previousSevenDays` 统计所选周期开始前的七个自然日。今日与前七日时长不同，请勿直接比较总量。实时和历史记录都可能缺失。
- `bp` 对比起始日快照与当前前 100，缺少快照或当前无样本时为 null。最多列出 8 条变化。新进入不等于首次游玩。`weights` 按 0.95 的排名衰减拆分新进贡献、保留谱面分数变化、位置影响及移出贡献，各项独立四舍五入。合计仅估算前 100 的变化，不等于账户 PP 净增。
- `practice` 提供最多 6 个采样最多的时段、5 段连续重试及 5 组跨时段同图轨迹。按模式、难度 ID、Mod 参数和 Mania 键数区分。首次、最高和末次均指已收录的通过成绩。时段按活动间隔划分，缺少起始时间时使用结束时间估算间隔，实际记录秒数未知。前后半段按尝试次数等分，至少 6 条才计算。
- `difficulty` 最多返回 8 组 Mod、10 组半星区间（左闭右开）。原生 NM 使用原始星级，适用的 Mod 或转谱使用官方难度属性。自定义设置、未知 Mod 或超过查询预算时可能缺少星级，见 `unknownStarAttempts`。同组至少 5 次且覆盖 3 张谱面时，按样本通过率 90%、60%、25% 分为 stable、developing、challenge、limit 四档，仅描述该组样本。
- `findings` 提供最多 8 条观察。snapshot 表示快照差异，sample 表示收录事实，low 和 medium 分别表示有限样本和有一定依据的对照。同图比较对每张图的通过 ACC 中位数变化等权平均。旧归档缺少的 Mod 设置、开始时间和星级不会回填。

参数无效返回 400，未绑定或玩家不存在返回 404，依赖异常返回 502，繁忙返回 503，内部异常返回 500。错误格式见 [错误响应](api-errors.md)。

## 个人周报

`GET /user_info/weekly` 渲染指定完整自然周的个人周报 PNG，包含 PP/排名变化、活动概览、每日 PP 曲线及本周新增 BP（最多展示 3 条）。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `platform` | Query | 是 | — | 绑定平台 |
| `platform_uid` | Query | 是 | — | 平台用户 ID |
| `game_mode` | Query | 否 | 绑定模式 | 模式 `0`–`3` |
| `week_start` | Query | 否 | 上一完整自然周周一 | 已结束自然周的周一（`yyyy-MM-dd`，2000 年起） |

```text
GET /user_info/weekly?platform=qq&platform_uid=123456&week_start=2026-10-12
```

- 统计区间为周一至下周一（按 `History:TimeZone` 划分）；缺少边界快照时对应增量为 `—`。
- 新增 BP 取自下周一前 100 BP 快照，需设置 `History:BestSnapshotEnabled=true`；全周无任何资料和期末 BP 快照返回 `404 HISTORY_NOT_FOUND`。

## 绑定用户排行榜

`POST /users/ranking` 返回指定模式全员排名；`POST /users/ranking/top5` 返回四模式各自的前五名（不足五人返回全部）。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `game_mode` | Query | 仅 `/ranking` 必填 | — | 模式 `0`–`3` |
| `format` | Query | 否 | `png` | `png` 或 `json` |
| `platform` | Body | 是 | — | 平台标识 |
| `platformUids` | Body | 是 | — | 平台用户 ID 列表，1–100 项（自动去重） |

```http
POST /users/ranking?game_mode=0&format=json
access_token: YOUR_API_KEY
Content-Type: application/json

{"platform":"qq","platformUids":["123456","789012"]}
```

单模式 JSON 响应示例（`top5` 返回四个该结构组成的数组）：

```json
{
  "gameMode": 0,
  "users": [
    {
      "platformUid": "123456",
      "osuUid": "2",
      "username": "peppy",
      "rank": 100,
      "pp": 12000.5,
      "acc": 98.6,
      "avatarUrl": "https://a.ppy.sh/2",
      "countryCode": "AU"
    }
  ]
}
```

- 按全球 `rank` 升序排列，无排名者置后，缺失统计为 `null`。
- 列表中存在任一未绑定 ID 时返回 `404 USER_NOT_BOUND`；可先调用 `POST /users/bindings` 过滤候选列表。

# 玩家动态订阅

提供玩家新 BP、排名里程碑与总 PP 整千突破的纯文本增量订阅，所有接口通过 `access_token` 请求头鉴权。服务端轮询与配额配置见 [配置参考](../deploy/configuration.md#playerwatch)，错误格式见 [鉴权与错误响应](api-errors.md)。

首次订阅仅建立基线，不推送历史事件。

## 1. 创建 / 续期订阅

`POST /players/watch/subscriptions` 创建或续期订阅；相同玩家、模式与群（或 `scope`）返回同一订阅 ID。

| 字段 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `user` | Body | 是 | — | osu! UID 或用户名 |
| `gameMode` | Body | 否 | `0` | 模式 `0`–`3` |
| `platform` | Body | 条件 | — | 平台（1–32 位字母/数字/`_`/`-`，忽略大小写），与 `groupId` 同填 |
| `groupId` | Body | 条件 | — | 群号（1–80 字符，不含空白与控制字符） |
| `scope` | Body | 条件 | — | 自定义命名空间（1–128 字符，区分大小写）；与群字段同传时须等于 `platform:group:groupId` |

```http
POST /players/watch/subscriptions
access_token: YOUR_API_KEY
Content-Type: application/json

{"user":"42","platform":"qq","groupId":"123456","gameMode":0}
```

响应示例：

```json
{
  "id": "0123456789abcdef0123456789abcdef",
  "userId": 42,
  "gameMode": 0,
  "cursor": 1,
  "expiresAt": "2026-10-26T00:00:00Z"
}
```

达到追踪上限时返回 `409 CONFLICT`；服务禁用 `PlayerWatch` 时返回 `503 SERVICE_BUSY`。

## 2. 增量拉取更新

`GET /players/watch/subscriptions/{id}/updates` 读取 `after` 之后的动态事件并自动续期。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `id` | Path | 是 | — | 32 位订阅 ID |
| `after` | Query | 是 | — | 上次消费返回的 `cursor`（非负整数） |
| `format` | Query | 否 | `json` | `json` 或 `text`（纯文本以空行分隔多条事件） |

响应头：`X-PlayerWatch-Cursor`（新游标）、`X-PlayerWatch-Has-More`（`true` / `false`）。

```text
GET /players/watch/subscriptions/0123456789abcdef0123456789abcdef/updates?after=1
```

JSON 响应示例：

```json
{
  "cursor": 3,
  "checkedAt": "2026-10-20T12:05:00Z",
  "expiresAt": "2026-10-27T12:05:00Z",
  "hasMore": false,
  "updates": [
    {
      "cursor": 2,
      "observedAt": "2026-10-20T12:04:10Z",
      "text": "peppy 在 [osu!] 刷新了 BP #3 (+12.4pp)..."
    }
  ]
}
```

- 每次最多返回 100 条事件；`hasMore` 为 `true` 时使用返回的 `cursor` 继续拉取。
- 应在成功投递消息后再保存新 `cursor`；使用旧 `cursor` 重试可重放同一批事件。
- 订阅或游标过期返回 `410 RESOURCE_EXPIRED`，需重新调用创建接口。

## 3. 按群统计与查询订阅

以下只读查询均不请求 osu! API、不续期且不推进消费游标。

### 按群聚合统计

`GET /players/watch/groups` 按 `platform + groupId` 聚合统计各群订阅数与去重玩家数（不包含非群 `scope`）。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `platform` | Query | 否 | — | 平台筛选（如 `qq`） |
| `include_expired` | Query | 否 | `false` | 是否计入尚未清理的过期订阅 |
| `page` | Query | 否 | `1` | 页码（从 `1` 开始） |
| `page_size` | Query | 否 | `50` | 每页条数（`1`–`100`） |

响应示例：

```json
{
  "page": 1,
  "pageSize": 50,
  "total": 1,
  "items": [
    {
      "platform": "qq",
      "groupId": "123456",
      "subscriptionCount": 3,
      "userCount": 2
    }
  ]
}
```

### 查询订阅列表

`GET /players/watch/subscriptions` 分页筛选订阅；`platform` + `group_id` 与 `scope` 不可同时传入。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `platform` / `group_id` | Query | 否 | — | 群筛选（两者必须同时提供） |
| `scope` | Query | 否 | — | 精确匹配 `scope` |
| `user_id` | Query | 否 | — | osu! 数字 ID |
| `game_mode` | Query | 否 | — | 模式 `0`–`3` |
| `include_expired` | Query | 否 | `false` | 是否包含尚未清理的过期订阅 |
| `page` / `page_size` | Query | 否 | `1` / `50` | 分页参数（`page_size` `1`–`100`） |

响应示例：

```json
{
  "page": 1,
  "pageSize": 50,
  "total": 1,
  "items": [
    {
      "id": "0123456789abcdef0123456789abcdef",
      "userId": 42,
      "username": "peppy",
      "gameMode": 0,
      "scope": "qq:group:123456",
      "platform": "qq",
      "groupId": "123456",
      "startCursor": 1,
      "expiresAt": "2026-10-27T12:05:00Z",
      "isExpired": false,
      "checkedAt": "2026-10-20T12:05:00Z"
    }
  ]
}
```

### 查询单条订阅

`GET /players/watch/subscriptions/{id}` 获取单条有效订阅详情；可附带 `platform` 与 `group_id` 校验群归属（不匹配返回 `404 RECORD_NOT_FOUND`，过期返回 `410 RESOURCE_EXPIRED`）。

## 4. 取消订阅

### 按订阅 ID 取消

```text
DELETE /players/watch/subscriptions/{id}
DELETE /players/watch/subscriptions/{id}?platform=qq&group_id=123456
```

成功返回 `204`；归属不符返回 `404 RECORD_NOT_FOUND`；已过期或不存在返回 `410 RESOURCE_EXPIRED`。

### 按群批量取消

```text
DELETE /players/watch/subscriptions?platform=qq&group_id=123456
DELETE /players/watch/subscriptions?platform=qq&group_id=123456&user_id=42&game_mode=0
```

必填 `platform` 与 `group_id`，可选 `user_id`、`game_mode` 收窄范围。成功返回 `200 {"removed": 2}`（零匹配亦成功）。

## 触发规则摘要

- **新 BP**：成绩发生于上次观测之后且进入当前前 100 BP（同次观测多条合并为一条文本，最多展开 10 条）。
- **排名里程碑**：跨入前 `100000`、`50000`、`25000`、`10000`、`5000`、`1000`、`500`、`100`、`50`、`10`、`1`。
- **PP 里程碑**：总 PP 跨过新的整千门槛。

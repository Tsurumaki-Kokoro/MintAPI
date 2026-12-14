# 多人比赛历史与实时追踪

所有接口均通过 `access_token` 请求头鉴权。错误格式见 [鉴权与错误响应](api-errors.md)。

## 比赛历史与玩家评分

- `GET /multiplayer/history`：渲染已结束且含成绩的对局历史 PNG（每页约 32 行成绩，保持单局完整）。
- `GET /multiplayer/rating`：渲染玩家评分排名 PNG（每页最多 24 位玩家，按评分降序）。

| 参数 | 位置 | 必填 | 默认值 | 说明 |
| --- | --- | --- | --- | --- |
| `mp_id` | Query | 是 | — | 正整数多人房 ID |
| `theme` | Query | 否 | `default` | 仅支持 `default` |
| `page` | Query | 否 | `1` | 页码；`0` 表示输出全部内容为单张长图 |
| `team_type` | Query | 否 | — | `head-to-head`、`team-vs`、`tag-coop`、`tag-team-vs` |
| `trim` | Query | 否 | `0,0` | `开头局数,结尾局数`（如 `2,1`），在 `team_type` 筛选后生效，至少保留 1 局 |
| `algorithm` | Query | 否 | `osuplus` | 仅 `/rating`：`osuplus`、`bathbot`、`flashlight` |

```text
GET /multiplayer/history?mp_id=12345&page=1&trim=2,1
GET /multiplayer/rating?mp_id=12345&algorithm=osuplus&page=1
```

响应头：`X-Page`、`X-Page-Count`（`page=0` 时分别为 `0` 和 `1`）。

- `/rating` 仅支持 Score / Score V2 计分的 `head-to-head` 或 `team-vs` 对局；混合模式需通过 `team_type` 筛选。
- 不同评分算法的分值不可跨算法比较。

## 实时比赛追踪

实时追踪配额与 Redis 状态配置见 [配置参考](../deploy/configuration.md#多人比赛实时追踪matchlive)，开发环境模拟调试见 [开发指南](../dev/development.md#实时比赛模拟)。

### 1. 创建 / 续期订阅

`POST /multiplayer/live/subscriptions` 订阅指定比赛；相同 `matchId` 与 `scope` 重复调用会续期并返回同一 `subscriptionId`。

```http
POST /multiplayer/live/subscriptions
access_token: YOUR_API_KEY
Content-Type: application/json

{"matchId":109975520,"scope":"bot:qq:123456"}
```

响应示例：

```json
{
  "subscriptionId": "sub_123456",
  "expiresAt": "2026-10-20T12:30:00Z",
  "cursor": 15,
  "snapshot": {
    "matchId": 109975520,
    "name": "Match Name",
    "status": "playing",
    "isMock": false,
    "revision": 15,
    "lastSuccess": "2026-10-20T12:00:00Z",
    "error": null,
    "currentGame": { "id": 999 },
    "completedGames": 2,
    "users": [],
    "games": [{ "gameId": 998, "ready": true }]
  }
}
```

- `snapshot.status` 为 `waiting`、`playing` 或 `closed`。
- `snapshot.games` 按时间列出已结束单局，`ready` 为 `true` 表示该局含成绩，中止无成绩局为 `false`。

### 2. 增量拉取更新

`GET /multiplayer/live/subscriptions/{id}/updates?after={cursor}` 获取 `after` 之后的事件并续租订阅（无变化时 `updates` 为空数组）。

```text
GET /multiplayer/live/subscriptions/sub_123456/updates?after=15
```

响应示例：

```json
{
  "snapshot": { "matchId": 109975520, "status": "playing", "revision": 16 },
  "cursor": 16,
  "updates": [
    {
      "revision": 16,
      "type": "game-finished",
      "eventId": 888888,
      "gameId": 999,
      "text": "第 3 局已结束",
      "timestamp": "2026-10-20T12:03:00Z",
      "event": {}
    }
  ]
}
```

`type` 取值：`game-started`、`game-finished`、`game-aborted`、`player-joined`、`player-left`、`player-kicked`、`host-changed`、`room-created`、`room-closed`、`room-event`、`polling-error`、`recovered`（模拟模式另含 `mock-reset`）。

### 3. 单局结果图

`GET /multiplayer/live/{mp_id}/games/{game_id}/image` 按对局当前状态返回开局图、成绩结算图或中止图（`image/png`）。

响应头：`X-MatchLive-Revision`、`X-MatchLive-Mock`。

### 4. 取消订阅

`DELETE /multiplayer/live/subscriptions/{id}` 取消订阅，成功返回 `204`；所有订阅取消后停止轮询该房间。

### 接入要点

1. 首次订阅保存 `subscriptionId` 与 `cursor`，按 `snapshot` 展示当前状态（`currentGame` 非空可直接拉取开局图）。
2. 定时轮询 `/updates`，收到 `game-started` / `game-finished` / `game-aborted` 时拉取对应单局图。
3. **成功处理消息后再保存新 `cursor`**；使用旧 `cursor` 重试可实现至少一次语义（按 `revision` 去重）。
4. 订阅或游标过期返回 `410 RESOURCE_EXPIRED`，需重新订阅重建快照；收到 `room-closed` 后调用 `DELETE` 清理订阅。实时追踪仅支持单实例部署。

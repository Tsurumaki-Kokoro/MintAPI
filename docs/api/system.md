# 服务信息、健康检查与运维任务

鉴权与错误格式见 [鉴权与错误响应](api-errors.md)。

## 服务信息

`GET /api/info` 返回服务版本、已启用功能标识及运行时组件版本，需携带 `access_token` 请求头。

```http
GET /api/info
access_token: YOUR_API_KEY
```

响应示例：

```json
{
  "name": "MintAPI",
  "version": "1.0.0",
  "apiVersion": "1.0",
  "commit": "abc1234",
  "builtAt": "2026-10-20T00:00:00Z",
  "features": [
    "help.image",
    "player.weekly",
    "score.compare",
    "player.watch.group",
    "score.history",
    "beatmap.preview"
  ],
  "gameModes": ["osu", "taiko", "catch", "mania"],
  "themes": ["default", "yaowan"],
  "limits": { "bestPlayList": 20 },
  "components": {
    "playwright": "1.50.0.0",
    "chromium": "134.0.6998.35",
    "preview": "0.1.0"
  }
}
```

- 客户端应通过 `features` 判断可用能力（关闭 `PlayerWatch` 时不含 `player.watch.group`，预览引擎不可用时不含 `beatmap.preview`）。
- 不可用组件的版本字段为 `null`。

## 健康检查

健康检查接口**无需鉴权**，且不请求 osu! API。

| 接口 | 正常响应 | 异常响应 | 说明 |
| --- | --- | --- | --- |
| `GET /health/live` | `200` `{"status":"alive"}` | 连接失败 | 进程存活检查 |
| `GET /health/ready` | `200` `{"status":"ready"}` | `503` `SERVICE_NOT_READY`（附 `Retry-After: 10`） | 检查 MySQL、Redis、Chromium 与预览工具就绪状态 |

## 帮助海报

`GET /help/image` 默认返回完整指令海报，等同于 `?variant=full`。QQ 官方机器人使用 `GET /help/image?variant=qq_official` 获取精简版，省略群排行、猜歌及订阅。两版均无需绑定玩家账号。未知版本返回 `400 INVALID_ARGUMENT`。

```http
GET /help/image
access_token: YOUR_API_KEY
Accept: image/png
```

成功返回 `image/png`；渲染失败返回 `500 RENDER_FAILED`，繁忙返回 `503 SERVICE_BUSY`。

## 运维任务

### 清理磁盘缓存

`POST /task/clear_cache` 清空 `.osu` 谱面、预览产物及下载的头像、Banner、徽章缓存。

```http
POST /task/clear_cache
access_token: YOUR_API_KEY
```

成功返回 `200`：

```json
{ "message": "Cache cleared" }
```

用户上传的自定义背景（`user_bg`）、Redis 搜索缓存与 OAuth 令牌不受影响。

### 打包导出日志

`POST /task/pack_logs` 将配置的文件日志目录（`Storage:LogDirectory`）打包为 ZIP 下载。

```http
POST /task/pack_logs
access_token: YOUR_API_KEY
```

- 成功返回 `application/zip`（文件名 `logs.zip`）。
- 日志目录不存在时返回 `404 RECORD_NOT_FOUND`。

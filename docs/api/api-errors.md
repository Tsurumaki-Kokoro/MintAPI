# 鉴权与错误响应

## 鉴权

除 `/health/live` 与 `/health/ready` 外，所有业务接口均需在请求头传入 `access_token`：

```sh
curl --fail 'http://localhost:8080/beatmap/beatmap?beatmap_id=1949106' \
  -H 'access_token: YOUR_API_KEY' \
  -H 'Accept: image/png' \
  -o beatmap.png
```

## 通用参数约定

- `game_mode`：`0`（osu!）、`1`（taiko）、`2`（catch）、`3`（mania）。省略时多数接口使用玩家绑定的默认模式。
- **绑定身份**：多数接口通过 `platform`（如 `qq`、`discord`）+ `platform_uid` 定位已绑定玩家；部分接口支持直接传入 osu! UID 或用户名。

## 统一错误格式

控制器业务错误统一返回 `application/problem+json`（即使请求声明 `Accept: image/png` 或纯文本），并保留对应 HTTP 状态码：

```json
{
  "status": 404,
  "code": "SCORE_NOT_FOUND",
  "message": "未查询到符合模式及筛选条件的成绩",
  "traceId": "00-..."
}
```

- 调用方应根据 HTTP 状态码及 `code` 判断业务结果，未知 `code` 显示通用错误提示。
- 排查服务异常时，记录 `traceId` 并在服务日志中检索对应请求。
- 鉴权中间件返回的 403、静态资源及未匹配路由不适用此错误结构。

## 错误码一览

| HTTP 状态 | `code` | 含义 |
| --- | --- | --- |
| 400 | `INVALID_ARGUMENT` | 请求参数或格式无效 |
| 401 | `UNAUTHORIZED` | 身份凭据无效 |
| 403 | `FORBIDDEN` | 没有访问该资源的权限 |
| 404 | `USER_NOT_BOUND` | 平台账号未绑定 |
| 404 | `OSU_USER_NOT_FOUND` | osu! 用户不存在 |
| 404 | `BEATMAP_NOT_FOUND` | 谱面或谱面集不存在 |
| 404 | `SCORE_NOT_FOUND` | 指定模式或筛选条件下没有成绩 |
| 404 | `LOCAL_SCORE_NOT_COLLECTED` | 无榜谱面本地尚未收录成绩 |
| 404 | `RECENT_PLAY_NOT_FOUND` | 没有符合条件的最近游玩记录 |
| 404 | `BEST_PLAY_NOT_FOUND` | 该模式下没有 BP 成绩 |
| 404 | `HISTORY_NOT_FOUND` | 暂无该玩家的历史数据 |
| 404 | `SCORE_PAGE_NOT_FOUND` | 页码超出已有成绩范围 |
| 404 | `RECORD_NOT_FOUND` | 其他资源或记录未找到 |
| 409 | `CONFLICT` | 当前状态与请求冲突（如重复绑定、订阅达上限） |
| 410 | `RESOURCE_EXPIRED` | 订阅或游标已过期，需重新建立订阅 |
| 500 | `RENDER_FAILED` | 图片生成失败 |
| 500 | `INTERNAL_ERROR` | 其他服务内部错误 |
| 502 | `OSU_API_UNAVAILABLE` | 上游 osu! 服务查询失败 |
| 502 | `PREVIEW_UNAVAILABLE` | 预览引擎不可用或执行失败 |
| 503 | `SERVICE_BUSY` | 服务繁忙或限流，按 `Retry-After` 响应头重试 |
| 503 | `SERVICE_NOT_READY` | 依赖服务尚未就绪，按 `Retry-After` 响应头重试 |

# 开发指南

本文供 MintAPI 开发者使用。安装预编译服务见 [部署文档](../deploy/deployment.md)。

## 环境与仓库

准备 .NET 10 SDK、Rust、Python 3、Git 与 C/C++ 工具链。MintAPI 通过项目引用使用相邻的 `mint-osuapi` 仓库，两个仓库需位于同一父目录：

```text
RiderProjects/
├── MintAPI/
└── mint-osuapi/
```

```sh
git clone https://github.com/Tsurumaki-Kokoro/MintAPI.git
git clone https://github.com/Tsurumaki-Kokoro/mint-osuapi.git
cd MintAPI
```

打开 `MintAPI.sln` 即可同时编辑 API、独立库及其测试。客户端代码与测试在 `../mint-osuapi` 修改；发布构建使用 `deploy/dependencies.json` 指定的客户端提交（准备发布时先检出到该提交并保持工作区干净）。

准备可连接的 MySQL / MariaDB、Redis 和 osu! OAuth 应用凭证：

```sh
cp MintAPI/appsettings.Development.json.example MintAPI/appsettings.Development.json
```

填写 `ApiKey`、`OsuApi` 和 `ConnectionStrings`，按 [数据库迁移](../deploy/database-migrations.md) 创建空库。

## 构建与运行

```sh
dotnet build MintAPI.sln
pwsh MintAPI/bin/Debug/net10.0/playwright.ps1 install --only-shell chromium
dotnet run --project MintAPI --launch-profile http
```

Linux 可为 Playwright 命令追加 `--with-deps`（需 `sudo` 权限）安装系统共享库。

开发服务地址为 `http://localhost:5251`，交互文档为 [Scalar](http://localhost:5251/scalar/v1)，OpenAPI JSON 为 [openapi/v1.json](http://localhost:5251/openapi/v1.json)。

### Docker 源码构建

Docker 构建需通过命名构建上下文提供相邻的 `mint-osuapi` 仓库（在 MintAPI 仓库根目录执行）：

```sh
docker buildx build --build-context mint-osuapi=../mint-osuapi \
  -f MintAPI/Dockerfile -t mintapi --load .
```

## 谱面预览引擎

在目标操作系统与架构上运行：

```sh
python3 scripts/install-preview-cli.py
```

脚本会将固定源码版本、许可证和平台清单安装到忽略目录 `MintAPI/tools/osu-preview/`（Windows 为 `.exe`）。勿在 CLI 旁添加 `config.yml`。

- **源码构建支持**：Windows x64、Linux x64 glibc、macOS x64/arm64；Release 原生包仅含 Linux x64 与 Windows x64。
- 指定 `.NET RuntimeIdentifier` 不会交叉编译预览引擎或 `rosu-pp-ffi`，须在目标平台构建。Linux 发布基线见 [发布维护](releasing.md)。

## 测试与预览

```sh
dotnet test MintAPI.sln
python3 -m unittest discover -s tests/deployment -v
python3 scripts/smoke-preview-cli.py MintAPI/tools/osu-preview/osu-beatmap-preview-cli artifacts/preview-smoke
```

Windows 的最后一条命令为 CLI 路径加上 `.exe`。

- **导出渲染样例**：

```sh
MULTIPLAYER_PREVIEW_DIR="$PWD/artifacts/multiplayer" dotnet test tests/MintAPI.Tests/MintAPI.Tests.csproj --filter FullyQualifiedName~MultiplayerRenderingTests
```

- **真实数据库迁移测试**（默认跳过）：将 `MINTAPI_TEST_MYSQL` 设为**专用测试实例**的连接字符串（测试账号需具备建库、删库和创建临时表权限）后运行：

```sh
dotnet test tests/MintAPI.Tests/MintAPI.Tests.csproj --filter FullyQualifiedName~SchemaMigrationTests
```

客户端真实响应检查见 [契约检查工具](../../tools/MintOsuApi.ContractValidation/README.md)。

## 代码位置

| 目录 | 内容 |
| --- | --- |
| `MintAPI/Controllers/` | HTTP 接口与 OpenAPI XML 注释 |
| `MintAPI/Services/` | 查询、计算与渲染服务 |
| `MintAPI/Errors/` | 错误目录与响应包装 |
| `MintAPI/Data/` | 数据模型与 EF Core 迁移 |
| `MintAPI/Rendering/` | Scriban HTML/SVG 图片模板 |
| `MintAPI/wwwroot/` | 字体、图标与静态图片 |
| `native/rosu-pp-ffi/` | PP 原生库与 C# 绑定 |
| `tests/MintAPI.Tests/` | API 与渲染测试 |
| `../mint-osuapi/` | osu! API 客户端及其测试 |

## 错误契约与接口测试

控制器业务错误统一通过 `MintAPI/Errors/ErrorCatalog.cs` 返回，不返回裸字符串、匿名对象或重复定义状态码/文案：

```csharp
if (binding is null)
    return ApiErrors.Result(ErrorCatalog.UserNotBound);

// diagnostic 仅写入服务端日志，不进入响应 JSON
return ApiErrors.Result(ErrorCatalog.InternalError,
    diagnostic: "Score has no beatmap info");
```

- **契约与分类**：新增业务错误时，同步在 `ErrorCatalog.cs` 添加具名 `ErrorDefinition`，更新控制器 XML 注释和 [鉴权与错误响应](../api/api-errors.md)，保持已有 `code` 与 HTTP 状态码稳定（除非明确批准兼容性变更）。区分未绑定用户、资源不存在、官方无成绩、本地未收录成绩、空筛选/分页、上游故障与渲染失败；本地历史为空不能证明玩家从未游玩，网络或服务故障不得转为“无记录”或 `400`。上游 `404` 在资源查找边界使用 `ApiLookupException` 转换。
- **序列化与关联**：由全局 `ApiErrorFilter` 和请求日志作用域负责响应序列化与 `traceId` 关联。控制器错误统一返回 `application/problem+json`（含 `status`、`code`、`message`、`traceId`），即使请求声明 `Accept: image/png`；成功媒体响应保持不变，新代码不得依赖旧文本分类器。
- **日志级别与隔离**：预期内的查询/校验错误使用 `Information`；可重试的资源压力使用 `Warning` 并附 `Retry-After`；服务故障使用 `Error`，捕获异常时记录原始异常对象与相关资源 ID。`diagnostic:` 仅用于内部原因，严禁向玩家消息泄露异常详情、路径、凭据、令牌或上游响应体。请求上下文仅通过 `ApiErrors.Context` 白名单记录，不记录完整请求头、认证令牌或任意 query/body。不得吞掉可重试异常或请求取消。
- **HTTP 契约测试**：新增端点应编写真实 HTTP 测试并复用 `ApiErrorAssertions.AssertAsync`，覆盖相关业务错误分支、至少一处依赖失败及 `Accept: image/png`（参考 `ApiErrorContractTests`、`ScoreErrorContractTests`）。保持通用 `ApiErrorContractTests` 通过：纯图片 Accept 协商、模型校验、显式 500、未处理异常、上游故障、trace/日志关联、diagnostic 隔离与 503 重试头。仅做控制器方法单元测试无法验证 HTTP 格式化或防止 406 回归。

## 实时比赛模拟

开发环境可用固定房间 `109975520` 调试订阅与消息生命周期：

```text
ASPNETCORE_ENVIRONMENT=Development
MatchLive__MockEnabled=true
MatchLive__MockAutoAdvanceSeconds=30
```

订阅该房间后依次进入等待、开局、结算、关闭阶段（生产环境禁用）。将 `MockAutoAdvanceSeconds` 设为 `0` 后，可通过带 API Key 的请求手动推进：

```text
POST /multiplayer/live/mock/109975520/advance
POST /multiplayer/live/mock/109975520/reset
```

重置后原订阅仍有效。接口协议见 [多人比赛实时追踪](../api/multiplayer.md#实时比赛追踪)。

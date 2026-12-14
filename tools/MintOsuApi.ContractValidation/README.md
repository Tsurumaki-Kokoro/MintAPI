# MintOsuApi 响应契约检查

独立于 MintAPI 服务运行的命令行工具，用于校验真实 osu! API 响应与 `MintOsuApi` 模型是否匹配。在线采集需在 `MintAPI/appsettings.Development.json` 中配置 osu! 凭证（无需 MySQL 或 Redis）。

## 采集与回放

在仓库根目录执行：

```sh
# 1. 在线采集原始响应
dotnet run --project tools/MintOsuApi.ContractValidation -- "$PWD" tools/MintOsuApi.ContractValidation/cases.json MintAPI/cache/mintosuapi-validation/run

# 2. 离线回放比对（无需网络与凭证）
dotnet run --project tools/MintOsuApi.ContractValidation -- "$PWD" tools/MintOsuApi.ContractValidation/cases.json MintAPI/cache/mintosuapi-validation/run --replay
```

- 请求间隔至少 1.1 秒，遇到 `429` 立即停止并记录 `Retry-After`；仅执行公开只读与难度计算请求。
- 采集目录保存原始响应与校验元数据（不含认证头或密钥），位于已忽略的缓存目录，勿提交到仓库。

## 用例清单（`cases.json`）

每条用例包含唯一 `name`、客户端 `method`、C# 参数名 `arguments` 及可选 `resultPath`。枚举使用 C# 名称，模式使用 `osu`、`taiko`、`fruits`、`mania`。可复制 `cases.json` 删减为所需子集运行。

## 语义检查

回放比对原始 JSON 与模型转换结果，存在差异或失败时退出码非零。进一步校验样本间语义一致性：

```sh
python3 tools/MintOsuApi.ContractValidation/check_semantics.py MintAPI/cache/mintosuapi-validation/run
```

更换样本时需同步调整预期；脱敏后的回归样本可存入 `../mint-osuapi/tests/MintOsuApi.Tests/Fixtures/`。

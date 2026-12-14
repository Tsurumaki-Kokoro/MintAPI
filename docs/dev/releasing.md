# 发布维护

本文供发布维护者使用。服务安装与升级见 [部署文档](../deploy/deployment.md)。

## 配置 GitHub Actions

仓库 `Settings → Secrets and variables → Actions`：

| 类型 | 名称 | 用途 |
| --- | --- | --- |
| Variable | `DOCKERHUB_USERNAME` | Docker Hub 用户名（仓库 `<用户名>/mintapi`） |
| Secret | `DOCKERHUB_TOKEN` | 具备镜像读写权限的访问令牌 |

GitHub Release 使用内置 `GITHUB_TOKEN`，构建过程无需生产 osu! 凭证或数据库密码。

## 触发方式

| 触发方式 | 检查内容 | 发布行为 |
| --- | --- | --- |
| 推送 `main` 或提交 PR | 部署脚本、Bash、Compose 配置 | 不编译、不发布 |
| 手动运行 Release packages | 双平台编译、测试、打包与容器冒烟 | 不发布（临时产物随 runner 清理） |
| 推送 `v<语义版本>` 标签 | 完整构建与验证 | 发布 Release 与 Docker Hub 镜像 |

建议先手动运行工作流验证，再推送版本标签：

```sh
git tag v0.1.0
git push origin v0.1.0
```

预发布使用 `v0.1.0-preview.1`；仅稳定版本更新 Docker Hub 的 `latest` 标签。失败的草稿 Release 会保留，修复后可重试同一标签。

## 构建依赖

- `deploy/dependencies.json` 固定了 `MintOsuApi`、预览引擎源码提交与 Windows MySQL 下载版本。
- 相邻 `mint-osuapi` 仓库须检出到指定提交且工作区干净；私有客户端仓库需另配跨仓库读取令牌。
- 升级 Playwright 时需重新打包配套 Chromium 并核验实际渲染 PNG。

## 本地构建发布包

Linux 原生包使用 Debian 12 基线镜像构建：

```sh
docker build -f deploy/build-linux.Dockerfile -t mintapi-linux-builder .
docker run --rm -v "$PWD:/work/mintapi" -v "$PWD/../mint-osuapi:/work/mint-osuapi" \
  -w /work/mintapi mintapi-linux-builder \
  python3 scripts/package-release.py --rid linux-x64 --version 0.1.0
```

Windows x64 构建机：

```powershell
python scripts/package-release.py --rid win-x64 --version 0.1.0
```

输出位于 `artifacts/`（平台安装包、`SHA256SUMS`、渲染自检图片及包内 `manifest.sha256.json`）。

## 发布前检查

- 双平台测试、发布包自检与四模式 PNG/GIF/MP4 测试通过。
- 在干净目标系统验证安装、重启、升级及已有配置保留。
- 使用有效 osu! 凭证验证一次真实查询和出图请求。
- 更新 Release Notes，注明配置变化、迁移要求与测试平台。
- 核对第三方字体、图标、插画的分发许可并保留随包声明。

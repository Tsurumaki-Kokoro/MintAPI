# 部署与升级

从 [GitHub Releases](https://github.com/Tsurumaki-Kokoro/MintAPI/releases) 下载对应平台的预编译包或 Compose 包。部署前先在 osu! 账号设置中创建 OAuth 应用，准备 `Client ID` 和 `Client Secret`。

## 支持环境

| 部署方式 | 目标环境 | 前置条件 |
| --- | --- | --- |
| Linux 原生 | Debian 12/13、Ubuntu 22.04/24.04/26.04（x64） | `sudo` 权限；首次安装需联网安装系统共享库 |
| Windows 原生 | Windows 11、Windows Server 2019+（x64） | 管理员权限；提前准备可用的 Redis（或兼容缓存） |
| Docker Compose | Linux amd64 容器环境（Docker Engine / Docker Desktop） | Compose v2；可拉取 Docker Hub 镜像 |

原生包已内置 .NET 运行时、Chromium、PP 原生库和谱面预览引擎，无需安装 SDK 或编译工具；暂不支持 ARM64 与 Alpine。

## Debian / Ubuntu 原生部署

下载 `mintapi-<版本>-linux-x64.tar.gz` 并核验 `SHA256SUMS` 后，解压到无空格路径并运行安装脚本：

```sh
tar -xzf mintapi-<版本>-linux-x64.tar.gz
cd mintapi-<版本>-linux-x64
sudo bash install.sh
```

交互向导将依次确认：

1. **MySQL / MariaDB**：可选自动代装 MariaDB，或输入已有数据库连接参数（需已建空库且账号具备迁移权限）。
2. **Redis**：可选自动代装本机 Redis，或输入已有连接参数（支持 ACL 与 TLS）。
3. **osu! OAuth 凭证与监听地址**：默认监听 `http://127.0.0.1:8080`；`ApiKey` 首次自动生成，重装可沿用。

| 项目 | 路径 / 命令 |
| --- | --- |
| 应用目录 | `/opt/mintapi/releases/`（当前版本软链 `/opt/mintapi/current`） |
| 配置文件 | `/var/lib/mintapi/appsettings.Production.json` |
| 数据目录 | `/var/lib/mintapi/{cache,logs,tokens}`（升级时保留） |
| 服务管理 | `systemctl status\|restart\|stop mintapi` |
| 查看日志 | `journalctl -u mintapi -n 100` |

如需局域网或公网访问，可改为具体网卡地址或通过反向代理提供 HTTPS。

## Windows 原生部署

下载 `mintapi-<版本>-win-x64.zip` 并核验 `SHA256SUMS`，解压后以管理员身份运行 PowerShell：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

- **数据库**：可选代装独立 MySQL 服务 `MintAPIMySQL`（root 随机密码保存在 `%ProgramData%\MintAPI-MySQL\root-password.txt`），或连接已有 MySQL / MariaDB。
- **缓存**：不代装，需直接输入已有 Redis 连接参数（支持 ACL 与 TLS）。

| 项目 | 路径 / 命令 |
| --- | --- |
| 应用目录 | `%ProgramFiles%\MintAPI\releases\` |
| 配置文件 | `%ProgramData%\MintAPI\appsettings.Production.json` |
| 服务管理 | `Get-Service MintAPI` / `Restart-Service MintAPI`（以 `LocalService` 运行） |

## Docker Compose 部署

从 Release 下载 Compose 包并解压后运行配置脚本（也可手动复制 `.env.example` 为 `.env`）：

```sh
cd compose
bash configure.sh
```

Windows 运行 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\configure.ps1`。

默认编排 `mintapi`、`mysql:8.4.8` 和 `redis:7.4.2`，自动生成随机密钥写入 `.env`（已有 `.env` 时不会覆盖），默认仅映射 `127.0.0.1:8080`，数据保存在三个命名卷中。

```sh
docker compose ps
docker compose logs --tail=100 mintapi
docker compose stop
```

若改用外部数据库或 Redis，移除 `compose.yaml` 中对应服务及 `depends_on`，并修改 `ConnectionStrings__*` 环境变量。

## 状态检查与诊断

### HTTP 探针

| 接口 | 说明 |
| --- | --- |
| `GET /health/live` | 进程存活检查，正常返回 `200` |
| `GET /health/ready` | 依赖就绪检查（MySQL、Redis、浏览器与预览工具），未就绪返回 `503` |

### 内置 CLI 命令

在应用目录运行（Windows 使用 `MintAPI.exe`，失败退出码非零）：

| 命令 | 用途 |
| --- | --- |
| `./MintAPI --self-test --output help-smoke.png` | 校验原生 PP 库、Chromium 渲染和预览工具 |
| `./MintAPI --check --config <配置文件>` | 校验数据库与 Redis 连接（不执行迁移） |
| `./MintAPI --probe --url http://127.0.0.1:8080/health/ready` | 探测已运行服务 |
| `./MintAPI --wait-ready --config <配置文件>` | 轮询等待服务就绪 |

## 升级与回退

1. 备份数据库、配置文件与数据目录，查看新版 Release Notes。
2. **原生部署**：解压新包重新运行 `install.sh` / `install.ps1`，选择保留现有连接和 `ApiKey`。**Docker Compose**：修改 `.env` 中的 `MINTAPI_VERSION`，运行 `docker compose pull && docker compose up -d --wait`（**切勿使用 `docker compose down -v`**，否则会删除数据卷）。
3. 新版本启动时自动执行数据库迁移。
4. 检查 `/health/ready`、带鉴权的 `/api/info`，并验证一次真实查询和出图请求。

> [!WARNING]
> **数据库迁移不会自动回滚**。原生部署虽保留旧版本目录，但回退前必须确认表结构兼容，必要时从备份恢复数据库。

---

[配置参考](configuration.md) · [数据库与迁移](database-migrations.md) · [服务信息与帮助](../api/system.md) · [开发指南](../dev/development.md)

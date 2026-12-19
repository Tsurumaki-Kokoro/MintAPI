# MintAPI 文档导航

按读者角色分类：

## 部署与运维

- [部署与升级](deploy/deployment.md)：Linux / Windows 原生包与 Docker Compose 安装、诊断及升级
- [配置参考](deploy/configuration.md)：全量配置项、环境变量、默认值与校验范围
- [数据库与迁移](deploy/database-migrations.md)：初始化、EF Core 迁移及旧版数据库升级

## API 接入

字段级完整契约以控制器 XML 注释与 `/openapi/v1.json`（Scalar）为准，下列文档聚焦接入流程、错误语义与业务规则。

- [鉴权与错误响应](api/api-errors.md)：`access_token` 鉴权、通用参数与统一 `problem+json` 错误码
- [服务信息、健康检查与运维任务](api/system.md)：`/api/info`、`/health/*`、帮助海报、清缓存与导出日志
- [用户、资料卡与排行榜](api/users.md)：账号绑定、资料卡、名片、PP 预测、历史趋势、周报与排行榜
- [玩家动态订阅](api/player-watch.md)：新 BP、排名与 PP 里程碑的群组/自定义订阅与增量拉取
- [成绩、BP 分析与同图对比](api/scores.md)：Recent / BP / 新增 BP / 补 FC / 指定谱面成绩历史与同图对比
- [谱面信息、搜索与预览](api/beatmaps.md)：谱面与谱面集信息图、封面、BPM 明细、搜索与 PNG/GIF/MP4 预览
- [多人比赛历史与实时追踪](api/multiplayer.md)：多人房历史、评分排名与实时比赛订阅

## 开发与发布

- [开发指南](dev/development.md)：环境准备、源码运行、MintOsuApi 联调、Docker 构建与测试
- [发布维护](dev/releasing.md)：版本标签、GitHub Actions、Release 与 Docker Hub
- [MintOsuApi 响应契约检查](../tools/MintOsuApi.ContractValidation/README.md)：真实 osu! API 响应采集与回放

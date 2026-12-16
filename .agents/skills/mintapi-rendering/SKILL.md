---
name: mintapi-rendering
description: 设计、调整或验证 MintAPI 的 HTML/SVG 图片模板和 PNG 渲染输出，包括成绩、玩家信息、谱面、列表及分析报告。用于排版、横竖版选择、阅读尺寸和视觉验收；纯后端业务或 JSON 接口变更无需使用。
---

# MintAPI 渲染

设计或调整图片前，先阅读 [设计规范 v1](references/design-spec.md)，通过 [渲染索引与预览导出](references/rendering-map.md) 定位目标路径、测试与预览环境变量，并遵循仓库 `AGENTS.md` 与用户当前要求。规范描述目标方向，不代表现有模板已全部改造；仅修改本次请求涉及的输出。

## 工作流程

- 依据 [references/rendering-map.md](references/rendering-map.md) 定位 `MintAPI/Rendering/` 或 `MintAPI/Services/` 的主题/渲染器/模板、`MintAPI/wwwroot/` 资源及对应集成测试；检查调用方、数据准备、导出宽高（`height == 0` 自动测高 vs 固定高度）与字段语义后再定布局。
- 列表优先竖版，单项详情与分析报告优先横版，avatar card 保持方形。保留现有字段、四模式差异和未知值（`—`）。提高空间利用率时先调分组、比例和分页，再调字号。
- 仅请求规范或建议时交付方案；要求实现时仅改动目标输出，不从规范推导出全站改造授权。

## 外部 Skill 协同边界

- **`impeccable`**：用于 `critique`、`polish`、`typeset`、`layout`、`colorize`、`distill`、`harden` 评审与精修，限定在 **`Operate` / `Read`** 模式。以 `references/design-spec.md` 与 `AGENTS.md` 为最高 brief，**不生成 `PRODUCT.md` / `DESIGN.md`**，不引入动画、hover 交互提示、Web 响应式断点或外部 Web 字体。
- **`frontend-design`**：可辅助视觉方向、排版与自检，具体输出服从项目规范。
- **`webapp-testing`**：可辅助对导出的临时 `*.html` 做 Chromium DOM/CSS/字体排查，不把 Python Playwright 脚本移植进已有 C# 测试流程。

## 不可违背的约束

- **`height == 0` 自动测高与署名定位**：`PlaywrightRenderer` 在 `height == 0` 时等待 `document.fonts.ready` 后按 `body.getBoundingClientRect().height` 裁切；`RenderAttribution` 在 `height == 0` 时以 `position:relative` 追加到底部，在 `height > 0` 时以 `position:fixed` 贴右下角。避免 `min-height: 100vh`、`height: 100%` 或 body 外边距塌陷导致多余留白或遮挡署名。
- **署名与例外**：默认主题通过共享 `RenderAttribution` 保留署名与北京时间绘制日期，并用 `RenderingAttributionAssertions` 检查可见性与不重叠。`/user_info/avatar_card`（`AvatarCardTheme`）必须直接渲染，不调用 `RenderAttribution`，不添加任何水印、署名或日期；已有非默认主题（如 `yaowan`）按现行约定保持无默认署名。
- **数据与模板分离**：计算、资源准备与格式化留在 C# 服务或主题模型中，HTML/CSS 仅负责展示；外部文本插入前必须转义。

## 视觉验收与交付

- 复用 `IRenderService` / Chromium 渲染管线及对应集成测试（使用 [references/rendering-map.md](references/rendering-map.md) 中的预览环境变量）；临时 PNG/HTML 输出到 `/tmp`（或 agent scratch 目录），不要写入仓库工作区。
- 用相同数据生成改前/改后对照图，在 **100% 原图** 与 **约 380–420px 聊天预览宽** 两种阅读尺寸下打开检查；覆盖长文本、大数值、缺失字段、可变条目数、四模式差异，以及背景融合下的亮/暗/高对比度背景。
- 交付时说明修改范围、真实图片路径、执行的测试命令与视觉检查结论；仅有构建或 HTML 断言时，不宣称视觉验收完成。

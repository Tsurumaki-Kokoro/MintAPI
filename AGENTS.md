# Repository Guidelines

## Project & Commands

- Layout: `MintAPI/` (`Controllers/`, `Services/`, `Data/`, `Errors/`, `Middleware/`, `Rendering/`, `wwwroot/`); `../mint-osuapi/src/MintOsuApi/` (`OsuClient`, `OsuV1Client`); `native/rosu-pp-ffi/`; xUnit tests in `tests/MintAPI.Tests/` and `../mint-osuapi/tests/MintOsuApi.Tests/` (`Fixtures/`).
- Commands: `dotnet build MintAPI.sln` (also runs `cargo build --release` for native library); `dotnet test MintAPI.sln`; `dotnet run --project MintAPI --launch-profile http` (`http://localhost:5251`, Scalar/OpenAPI enabled).
- Secrets: copy `MintAPI/appsettings.Development.json.example` to ignored `appsettings.Development.json`; never commit secrets, `cache/`, or `logs/`. Production uses env vars (e.g. `OsuApi__ClientSecret`, `ConnectionStrings__DefaultConnection`).

## Code, Testing & Git

- C#: 4-space indent, file-scoped namespaces, PascalCase types/public members, camelCase locals, `_camelCase` private fields, nullable + implicit usings. Keep interfaces beside services; register DI in `Program.cs`. Add XML comments on changed controller actions and parameters (they are the OpenAPI source of truth). Match nearby code.
- Tests: xUnit `[Fact]`/`[Theory]` in `Unit/` or `Integration/`, named `{Subject}Tests` and `{Behavior}`. Playwright rendering tests require Chromium installed via Playwright.
- Commits: type prefix + emoji (e.g. `feat: :memo: 控制器注释接入 OpenAPI 文档`). PRs summarize behavior/config changes, test results, and example API output or rendered images when changed.

## API Error & Logging Contract

- Return business errors via `ApiErrors.Result(ErrorCatalog.X)` only (no raw strings or anonymous objects). Add named `ErrorDefinition` entries in `MintAPI/Errors/ErrorCatalog.cs`, update `docs/api/api-errors.md`, and keep existing `code`/HTTP status stable.
- Always return `application/problem+json` (`status`, `code`, `message`, `traceId`), even for `Accept: image/png`; keep successful media responses unchanged.
- Translate upstream 404 at lookup boundaries with `ApiLookupException`. Never conflate empty local history or upstream failures with "never played" or "not found".
- Put internal details in `diagnostic:` only (never leak exceptions, paths, tokens, or upstream bodies in `message`). Log caught exceptions with appropriate level and `ApiErrors.Context` allowlist; never swallow cancellation or retryable errors.
- Verify new/changed endpoints over HTTP with `ApiErrorAssertions.AssertAsync` and keep `ApiErrorContractTests` passing. See [docs/dev/development.md#错误契约与接口测试](docs/dev/development.md#错误契约与接口测试) for full contract details.

## Documentation

- Public docs (`README.md`, `docs/`) stay concise, current, and task-oriented; controller XML comments are the field-level OpenAPI source of truth.
- Never reference `devdocs/`, local paths, or private validation outputs from public docs. Keep ephemeral working notes in gitignored `devdocs/` (never force-add) and remove obsolete notes/previews once shipped.
- After doc edits, verify relative links, anchors, and release-exported docs (`docs/deploy/deployment.md`).

## Rendering

- For any HTML/SVG/PNG template work, read the `mintapi-rendering` skill first (it owns layout, visual rules, preview export, and visual acceptance).
- Hard exception: `/user_info/avatar_card` (`AvatarCardTheme`) must render directly without `RenderAttribution` — no watermark, MintAPI attribution, or rendering date anywhere.

<p align="center">
  <img src="src/GoogleMCP.App/Assets/appicon.png" width="96" alt="GoogleMCP Icon" />
</p>

<h1 align="center">GoogleMCP v1 (v1.0.1)</h1>

<p align="center">
  Portable Windows desktop companion &amp; BYO OAuth 2.0 PKCE setup client for the all-in-one Google Workspace MCP Aggregator — built with .NET 10, Avalonia UI 12, and CommunityToolkit.Mvvm.
</p>

<p align="center">
  <a href="https://github.com/aozora-kenzu/Google-MCP/actions/workflows/ci.yml"><img src="https://badges.botsec.dev/github/actions/workflow/status/aozora-kenzu/Google-MCP/ci.yml?logo=githubactions&amp;logoColor=white" alt="CI" /></a>
  <a href="https://github.com/aozora-kenzu/Google-MCP/actions/workflows/release.yml"><img src="https://badges.botsec.dev/github/actions/workflow/status/aozora-kenzu/Google-MCP/release.yml?logo=githubactions&amp;label=release&amp;logoColor=white" alt="Release build" /></a>
  <a href="https://github.com/aozora-kenzu/Google-MCP/releases"><img src="https://badges.botsec.dev/github/v/release/aozora-kenzu/Google-MCP?logo=github&amp;logoColor=white" alt="Release" /></a>
  <a href="https://github.com/aozora-kenzu/Google-MCP/commits/main"><img src="https://badges.botsec.dev/github/last-commit/aozora-kenzu/Google-MCP?logo=github&amp;logoColor=white" alt="Last commit" /></a>
</p>
<p align="center">
  <a href="LICENSE"><img src="https://badges.botsec.dev/github/license/aozora-kenzu/Google-MCP?logo=github&amp;logoColor=white" alt="License" /></a>
  <a href="https://github.com/aozora-kenzu/Google-MCP/releases"><img src="https://badges.botsec.dev/github/downloads/aozora-kenzu/Google-MCP/total?logo=github&amp;logoColor=white" alt="Total downloads" /></a>
  <img src="https://badges.botsec.dev/badge/Windows-10%2F11-0078D4" alt="Windows 10/11" />
  <img src="https://badges.botsec.dev/badge/.NET-10-512BD4?logo=dotnet&amp;logoColor=white" alt=".NET 10" />
  <img src="https://badges.botsec.dev/badge/Avalonia-12.2-3fb950?logo=avaloniaui&amp;logoColor=white" alt="Avalonia 12.2" />
</p>
<p align="center">
  <a href="https://m8ven.ai/mcp/aozora-kenzu/google-mcp?s=readme"><img src="https://m8ven.ai/badge/mcp/aozora-kenzu/google-mcp" alt="M8ven Score" /></a>
</p>
<p align="center">
  <a href="https://t.me/AozoraKZ"><img src="https://badges.botsec.dev/badge/Telegram-2CA5E0?logo=telegram&amp;logoColor=white" alt="Telegram" /></a>
  <a href="mailto:aozora@botsec.dev"><img src="https://badges.botsec.dev/badge/Email-D14836?logo=gmail&amp;logoColor=white" alt="Email" /></a>
  <a href="https://akzhub.dev"><img src="https://badges.botsec.dev/badge/Website-58a6ff?logo=googlechrome&amp;logoColor=white" alt="Website" /></a>
  <a href="https://sociabuzz.com/akz_team/tribe"><img src="https://badges.botsec.dev/badge/Donate-SociaBuzz-7ACA41?logo=githubsponsors&amp;logoColor=white" alt="Donate on SociaBuzz" /></a>
</p>

<p align="center">
  <img src="docs/screenshots/hero-overview.png" width="100%" alt="GoogleMCP Overview Workspace" />
</p>

## Overview

**GoogleMCP** is a 100% portable, single-file Windows desktop companion application for the **Google Workspace MCP Aggregator** (`https://google-mcp.botsec.dev`). It lets you register or recover your server account, provision your own Google Cloud OAuth 2.0 client (BYO OAuth), select any combination of 10 Google products (9 Workspace + Search Console), complete local OAuth 2.0 PKCE (`S256`) loopback sign-in without administrator privileges, test the unified `/mcp` JSON-RPC 2.0 endpoint directly, and copy ready-to-paste snippets for AI clients. Once provisioned, your `/mcp` endpoint stays online 24/7 on the server even when **GoogleMCP** is closed.

> [!IMPORTANT]
> **Unofficial Client Disclaimer:** **GoogleMCP** is an independent, unofficial third-party desktop application developed by Aozora Kenzu / AKZ Team. It is **not affiliated with, endorsed, sponsored, or officially supported by** Google, Google Workspace, Google Cloud, or any related service providers. All trademarks belong to their respective owners.

## Screenshots

| Overview & 10-Product Matrix | Account & One-Time API Key |
| :---: | :---: |
| ![Overview Workspace](docs/screenshots/hero-overview.png) | ![Account & API Key](docs/screenshots/account-apikey.png) |
| **BYO Google OAuth & Products** | **MCP JSON-RPC Endpoint Tester** |
| ![BYO Google OAuth](docs/screenshots/google-oauth.png) | ![MCP Endpoint Tester](docs/screenshots/mcp-tester.png) |

## Highlights

- **Full Google MCP Aggregator Provisioning:** Supports `POST /api/register`, `POST /api/login` (record recovery on a new PC), `POST /api/apikey/rotate`, `PUT /api/credentials` (with optional secret preservation), `PUT /api/tokens`, `GET /api/status`, `DELETE /api/credentials`, `GET /api/health`, and `GET /`.
- **Zero-UAC Local OAuth 2.0 PKCE (`S256`) Loopback:** Runs a pure `TcpListener` loopback HTTP callback (`http://127.0.0.1:8765/callback` by default, configurable) so Windows never prompts for UAC elevation or `netsh` URL ACL reservations.
- **10 Unified Google Namespaces:** Select any subset of `drive` (`drive_*`), `gmail` (`gmail_*`), `docs` (`docs_*`), `sheets` (`sheets_*`), `slides` (`slides_*`), `calendar` (`calendar_*`), `chat` (`chat_*`), `tasks` (`tasks_*`), `people` (`people_*`), and `searchconsole` (`searchconsole_*`, read-only Search Console API via the aggregator) with automatic deduplicated scope calculation.
- **Built-in MCP JSON-RPC 2.0 & SSE Tester:** Execute `initialize`, `ping`, `tools/list`, and interactive `tools/call` against `/mcp`, decoding both `application/json` and `text/event-stream` (SSE Streamable HTTP) responses while clearly surfacing Google MCP form elicitation payloads.
- **Hardened Portable Security & UX:** Strictly styled in **GitHub Dark** with embedded **Ioskeley Mono** typography and 48 embedded **Hugeicons** SVGs, DPAPI (`CurrentUser`) local secret encryption, automatic log secret redaction (`gmcp_*`, Google OAuth tokens, Bearer headers), single-instance named Mutex guard, `ForceSmoothAnimations` override, and SHA-256 verified GitHub Releases self-updater.

## Supported Capabilities

- Account registration (`POST /api/register`), recovery login (`POST /api/login`), and immediate API key rotation (`POST /api/apikey/rotate`) with one-time `gmcp_...` reveal banner
- BYO Google Cloud OAuth 2.0 Client ID + Secret provisioning (`PUT /api/credentials`) and server credential cleanup (`DELETE /api/credentials`)
- Local PKCE (`S256`) browser consent flow with constant-time `state` validation and automatic token submission (`PUT /api/tokens`)
- Live server health, service metadata sync, token expiry tracking, and per-product `selected`/`connected` status badges (`GET /api/status`)
- Interactive `/mcp` JSON-RPC 2.0 tester (`initialize`, `ping`, `tools/list`, `tools/call`) with tool filtering and SSE Streamable HTTP parsing
- One-click AI client config snippets (`mcpServers` JSON, VS Code `.vscode/mcp.json`, and `curl`) with mask/reveal toggle
- Collapsible Live Logs drawer (`ALL` / `INFO` / `WARN` / `ERROR`), daily redacted log files, and portable window state restoration

## Portable Setup & Directory Layout

Download `GoogleMCP.exe` (or extract `GoogleMCP-v1.0.1-win-x64-portable.zip`) into any writable folder and run it directly — no installer, no Registry entries, and no `%AppData%` writes:

```text
GoogleMCP/
|-- GoogleMCP.exe
`-- data/
    |-- settings.json        (DPAPI-encrypted api_key & client_secret, server URL, loopback port, selected products)
    |-- window-state.json    (clamped window position, size, and maximized state)
    |-- logs/
    |   `-- googlemcp-YYYY-MM-DD.log
    `-- updates/             (temporary SHA-256 verified updater staging)
```

> [!NOTE]
> **Single-file native library extraction:** Because `GoogleMCP.exe` is published as a self-contained .NET single-file executable (`IncludeNativeLibrariesForSelfExtract=true`), .NET extracts bundled native DLLs to `%TEMP%\.net\` by default. All application settings, secrets, and logs remain strictly inside `<ExeDir>\data\`. Set `DOTNET_BUNDLE_EXTRACT_BASE_DIR=<ExeDir>\data\runtime` if you also want runtime native extraction kept beside the executable.

## Build, Test & Publish from Source

Requirements: **.NET 10 SDK** on Windows (`win-x64`).

```bat
build.bat --no-pause
```

This runs `dotnet test` on `GoogleMCP.slnx`, publishes a self-contained single-file `dist\win-x64\GoogleMCP.exe`, and generates `dist\win-x64\GoogleMCP.exe.sha256`.

To regenerate the programmatic GitHub Dark application icons (`appicon.png` and multi-size `icon.ico`):

```powershell
.\scripts\generate-icon.ps1
```

## Solution Architecture

```text
GoogleMCP.slnx
|-- src/
|   |-- GoogleMCP.Core/       (Models, 10-product catalog, REST API client, PKCE TcpListener OAuth, MCP JSON/SSE client, DPAPI, SecretRedactor, SingleInstanceGuard, WindowState, GitHubUpdateService)
|   `-- GoogleMCP.App/        (Avalonia UI 12 desktop client, CommunityToolkit.Mvvm ViewModels, GitHub Dark theme, SvgIcon renderer, embedded IoskeleyMono & Hugeicons)
|-- tests/
|   `-- GoogleMCP.Core.Tests/ (xUnit unit tests covering DPAPI, redaction, OAuth PKCE, REST API, MCP JSON/SSE, config snippets, updater)
|-- scripts/
|   |-- publish.ps1           (test + single-file publish + SHA-256 checksum)
|   `-- generate-icon.ps1     (programmatic GitHub Dark icon generator)
`-- .github/workflows/
    |-- ci.yml                (Windows .NET 10 restore, Release build, unit tests)
    `-- release.yml           (tag validation, CHANGELOG extraction, 4-asset GitHub Release)
```

## Support & Links

- **Developer:** Aozora Kenzu
- **Organization:** AKZ Team
- **Email:** [aozora@botsec.dev](mailto:aozora@botsec.dev)
- **Website:** [https://akzhub.dev](https://akzhub.dev)
- **Telegram:** [@AozoraKZ](https://t.me/AozoraKZ)
- **Repository:** [https://github.com/aozora-kenzu/Google-MCP](https://github.com/aozora-kenzu/Google-MCP)
- **Donate:** [Support via SociaBuzz](https://sociabuzz.com/akz_team/tribe)

## License

Licensed under the [MIT License](LICENSE) — Copyright © 2026 Aozora Kenzu / AKZ Team.

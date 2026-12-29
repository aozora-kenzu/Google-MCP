# AGENTS.md - GoogleMCP

Spesifikasi khusus project **GoogleMCP** (mengikuti standar global `C:\EnvStackUI\www\apps_build\AGENTS.md`).

## Ringkasan Project
- **Nama Aplikasi / Binary:** `GoogleMCP` (`GoogleMCP.exe`)
- **Repository GitHub:** `aozora-kenzu/Google-MCP`
- **Domain:** Companion & setup desktop portable untuk server **Google MCP Aggregator** (`https://google-mcp.botsec.dev`, endpoint `/mcp`, 9 produk Google Workspace: `drive`, `gmail`, `docs`, `sheets`, `slides`, `calendar`, `chat`, `tasks`, `people`).
- **Arsitektur:**
  - `src/GoogleMCP.Core`: Model domain & katalog 9 produk Google Workspace, HTTP client REST API (`/api/health`, `/`, `/api/register`, `/api/login`, `/api/credentials`, `/api/tokens`, `/api/status`, `/api/apikey/rotate`), OAuth 2.0 Authorization Code + PKCE (`S256`) via `TcpListener` loopback lokal (`127.0.0.1:8765/callback`, zero UAC), MCP JSON-RPC 2.0 tester (JSON + SSE Streamable HTTP), generator config client AI, DPAPI (`CurrentUser`) secret store, `SecretRedactor`, `SingleInstanceGuard`, `WindowStateService`, dan `GitHubUpdateService`.
  - `src/GoogleMCP.App`: UI Avalonia 12 + CommunityToolkit.Mvvm bergaya Zed.dev dengan palet ketat **GitHub Dark**, font tunggal embedded `IoskeleyMono`, ikon SVG Hugeicons embedded, frameless custom titlebar, collapsible live logs, in-app toast, modal konfirmasi custom, dan modal About + portable updater.
  - `tests/GoogleMCP.Core.Tests`: Unit test xUnit untuk protokol server, PKCE/loopback, parser MCP JSON+SSE, redaksi secret (`gmcp_*`, token Google), DPAPI, window state, dan updater.

## Override & Catatan Khusus
- **Tidak membutuhkan UAC (`asInvoker`):** OAuth loopback memakai `TcpListener` di `127.0.0.1` agar tidak membutuhkan reservasi URL ACL `HttpListener`/admin.
- **Keamanan Secret Lokal:** Password akun tidak pernah disimpan ke disk. `api_key` (`gmcp_...`) dan `client_secret` disimpan terenkripsi Windows DPAPI (`CurrentUser`) di `data/settings.json` dan selalu diredaksi pada log UI maupun file log.
- **Disclaimer:** Wajib mencantumkan disclaimer bahwa GoogleMCP adalah aplikasi third-party independen dan tidak berafiliasi dengan Google / Google Workspace.

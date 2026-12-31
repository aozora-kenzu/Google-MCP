# Changelog

All notable changes to **GoogleMCP** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.1] - 2026-12-31

Search Console product card for the aggregator's native Search Console API.

### Added
- Search Console (`searchconsole`) product card in the selector, with the read-only `webmasters.readonly` OAuth scope aggregated into Connect Google consent and sent in the saved product list. Requires the Google Search Console API enabled in your own Google Cloud project and aggregator v1.4.0 or newer.

## [1.0.0] - 2026-12-30

Initial portable release of GoogleMCP companion client for Google Workspace MCP.

### Added
- Portable single-file Windows desktop app (`win-x64`, `asInvoker`, zero Registry, zero `%AppData%`) built with .NET 10, Avalonia UI 12.2, and CommunityToolkit.Mvvm.
- Zed-style frameless GitHub Dark interface with embedded `IoskeleyMono` typography, 48 embedded Hugeicons SVGs, collapsible Live Logs drawer, in-app toast notifications, custom dark confirmation modals, and About modal with portable updater.
- Full Google MCP Aggregator REST client (`GET /api/health`, `GET /`, `POST /api/register`, `POST /api/login`, `PUT /api/credentials`, `PUT /api/tokens`, `GET /api/status`, `DELETE /api/credentials`, `POST /api/apikey/rotate`).
- Local OAuth 2.0 Authorization Code + PKCE (`S256`) loopback server powered by `TcpListener` (`http://127.0.0.1:8765/callback`) requiring zero administrator rights or URL ACL reservations.
- Interactive 9-product Google Workspace selector (`drive`, `gmail`, `docs`, `sheets`, `slides`, `calendar`, `chat`, `tasks`, `people`) with canonical scope aggregation and live status synchronization.
- Built-in MCP JSON-RPC 2.0 Endpoint Tester (`initialize`, `ping`, `tools/list`, `tools/call`) supporting both JSON and SSE Streamable HTTP responses plus Google form elicitation detection.
- Ready-to-copy AI client configuration generator (`mcpServers`, VS Code `mcp.json`, and `curl`).
- Windows DPAPI (`CurrentUser`) local encryption for `api_key` and `client_secret`, automatic secret redaction in live & daily logs, single-instance named Mutex guard, window state persistence, `ForceSmoothAnimations` override, and SHA-256 verified GitHub Releases (`aozora-kenzu/Google-MCP`) portable updater.

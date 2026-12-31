using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GoogleMCP.Core.Models;

// Pengaturan aplikasi portabel yang disimpan di data/settings.json (secret terenkripsi DPAPI)
public sealed class AppSettings
{
    public const string DefaultServerBaseUrl = "https://google-mcp.botsec.dev";
    public const int DefaultLoopbackPort = 8765;
    public const string DefaultLoopbackPath = "/callback";

    public string ServerBaseUrl { get; set; } = DefaultServerBaseUrl;
    public string SavedEmail { get; set; } = string.Empty;
    public string EncryptedApiKey { get; set; } = string.Empty;
    public string McpUrl { get; set; } = "https://google-mcp.botsec.dev/mcp";
    public string ClientId { get; set; } = string.Empty;
    public string EncryptedClientSecret { get; set; } = string.Empty;
    public List<string> SelectedProducts { get; set; } = ["drive", "gmail", "calendar"];
    public int LoopbackPort { get; set; } = DefaultLoopbackPort;
    public string LoopbackPath { get; set; } = DefaultLoopbackPath;

    // Pengaturan animasi (ForceSmoothAnimations default true & saling eksklusif dengan ReducedMotion)
    public bool ForceSmoothAnimations { get; set; } = true;
    public bool ReducedMotion { get; set; } = false;
    public bool CheckUpdatesOnStartup { get; set; } = true;
    public bool LogsPanelOpen { get; set; } = false;
    public double LogsPanelHeight { get; set; } = 190;
}

// State posisi dan ukuran jendela utama di data/window-state.json
public sealed class WindowState
{
    public double X { get; set; } = 120;
    public double Y { get; set; } = 80;
    public double Width { get; set; } = 1240;
    public double Height { get; set; } = 800;
    public bool IsMaximized { get; set; }
}

// Entri log terstruktur untuk panel live logs dan file log harian
public sealed class AppLogEntry
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public string Level { get; init; } = "INFO";
    public string Category { get; init; } = "App";
    public string Message { get; init; } = string.Empty;

    public string FormattedTime => Timestamp.ToString("HH:mm:ss");
    public string FormattedLine => $"[{Timestamp:HH:mm:ss.fff}] [{Level,-5}] [{Category}] {Message}";
}

// Informasi pembaruan rilis GitHub Releases
public sealed class UpdateInfo
{
    public string CurrentVersion { get; init; } = "1.0.0";
    public string LatestVersion { get; init; } = "1.0.0";
    public bool IsUpdateAvailable { get; init; }
    public string ReleaseTitle { get; init; } = string.Empty;
    public string ReleaseNotes { get; init; } = string.Empty;
    public string ReleasePageUrl { get; init; } = string.Empty;
    public string ExeDownloadUrl { get; init; } = string.Empty;
    public string Sha256DownloadUrl { get; init; } = string.Empty;
}

// Definisi resmi satu produk Google Workspace yang didukung server aggregator
public sealed record GoogleProductDefinition(
    string Id,
    string Label,
    string NamespacePrefix,
    string IconName,
    string Description,
    string GoogleCloudApiName,
    string McpServiceHint,
    IReadOnlyList<string> Scopes);

// Katalog 10 produk Google (9 Workspace + Search Console native) beserta scope OAuth kanoniknya
public static class GoogleProductCatalog
{
    public const string ScopePrefix = "https://www.googleapis.com/";

    public static readonly IReadOnlyList<GoogleProductDefinition> All =
    [
        new(
            Id: "drive",
            Label: "Google Drive",
            NamespacePrefix: "drive_*",
            IconName: "drive",
            Description: "Search, read, and manage Drive files and folders.",
            GoogleCloudApiName: "Google Drive API",
            McpServiceHint: "drivemcp.googleapis.com",
            Scopes:
            [
                "https://www.googleapis.com/auth/drive.readonly",
                "https://www.googleapis.com/auth/drive.file"
            ]),
        new(
            Id: "gmail",
            Label: "Gmail",
            NamespacePrefix: "gmail_*",
            IconName: "gmail",
            Description: "Read threads, search messages, and draft emails.",
            GoogleCloudApiName: "Gmail API",
            McpServiceHint: "gmailmcp.googleapis.com",
            Scopes:
            [
                "https://www.googleapis.com/auth/gmail.readonly",
                "https://www.googleapis.com/auth/gmail.compose"
            ]),
        new(
            Id: "docs",
            Label: "Google Docs",
            NamespacePrefix: "docs_*",
            IconName: "docs",
            Description: "Read, create, and edit Google Docs documents.",
            GoogleCloudApiName: "Google Docs API",
            McpServiceHint: "docsmcp.googleapis.com",
            Scopes:
            [
                "https://www.googleapis.com/auth/drive.readonly",
                "https://www.googleapis.com/auth/drive.file",
                "https://www.googleapis.com/auth/documents.readonly",
                "https://www.googleapis.com/auth/documents"
            ]),
        new(
            Id: "sheets",
            Label: "Google Sheets",
            NamespacePrefix: "sheets_*",
            IconName: "sheets",
            Description: "Read and update Google Sheets spreadsheets.",
            GoogleCloudApiName: "Google Sheets API",
            McpServiceHint: "sheetsmcp.googleapis.com",
            Scopes:
            [
                "https://www.googleapis.com/auth/drive.readonly",
                "https://www.googleapis.com/auth/drive.file",
                "https://www.googleapis.com/auth/spreadsheets.readonly",
                "https://www.googleapis.com/auth/spreadsheets"
            ]),
        new(
            Id: "slides",
            Label: "Google Slides",
            NamespacePrefix: "slides_*",
            IconName: "slides",
            Description: "Read and edit Google Slides presentations.",
            GoogleCloudApiName: "Google Slides API",
            McpServiceHint: "slidesmcp.googleapis.com",
            Scopes:
            [
                "https://www.googleapis.com/auth/drive.readonly",
                "https://www.googleapis.com/auth/drive.file",
                "https://www.googleapis.com/auth/presentations.readonly",
                "https://www.googleapis.com/auth/presentations"
            ]),
        new(
            Id: "calendar",
            Label: "Google Calendar",
            NamespacePrefix: "calendar_*",
            IconName: "calendar",
            Description: "Inspect calendars, events, and free/busy slots.",
            GoogleCloudApiName: "Google Calendar API",
            McpServiceHint: "calendarmcp.googleapis.com",
            Scopes:
            [
                "https://www.googleapis.com/auth/calendar.calendarlist.readonly",
                "https://www.googleapis.com/auth/calendar.events.freebusy",
                "https://www.googleapis.com/auth/calendar.events.readonly"
            ]),
        new(
            Id: "chat",
            Label: "Google Chat",
            NamespacePrefix: "chat_*",
            IconName: "chat",
            Description: "Read spaces, memberships, and post Chat messages.",
            GoogleCloudApiName: "Google Chat API",
            McpServiceHint: "chatmcp.googleapis.com",
            Scopes:
            [
                "https://www.googleapis.com/auth/chat.spaces.readonly",
                "https://www.googleapis.com/auth/chat.memberships.readonly",
                "https://www.googleapis.com/auth/chat.messages.readonly",
                "https://www.googleapis.com/auth/chat.messages.create",
                "https://www.googleapis.com/auth/chat.users.readstate.readonly"
            ]),
        new(
            Id: "tasks",
            Label: "Google Tasks",
            NamespacePrefix: "tasks_*",
            IconName: "tasks",
            Description: "Read and manage Google Tasks lists and items.",
            GoogleCloudApiName: "Google Tasks API",
            McpServiceHint: "tasksmcp.googleapis.com",
            Scopes:
            [
                "https://www.googleapis.com/auth/tasks.readonly",
                "https://www.googleapis.com/auth/tasks"
            ]),
        new(
            Id: "people",
            Label: "People",
            NamespacePrefix: "people_*",
            IconName: "people",
            Description: "Read profile, directory, and Google Contacts.",
            GoogleCloudApiName: "Google People API",
            McpServiceHint: "peoplemcp.googleapis.com",
            Scopes:
            [
                "https://www.googleapis.com/auth/directory.readonly",
                "https://www.googleapis.com/auth/userinfo.profile",
                "https://www.googleapis.com/auth/contacts.readonly"
            ]),
        new(
            Id: "searchconsole",
            Label: "Search Console",
            NamespacePrefix: "searchconsole_*",
            IconName: "globe",
            Description: "Read Search Console properties, performance, sitemaps, and URL inspection.",
            GoogleCloudApiName: "Google Search Console API",
            McpServiceHint: "searchconsole.googleapis.com",
            Scopes:
            [
                "https://www.googleapis.com/auth/webmasters.readonly"
            ])
    ];

    public static readonly IReadOnlyDictionary<string, GoogleProductDefinition> ById =
        All.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);

    public static bool IsValidProductId(string? id)
        => !string.IsNullOrWhiteSpace(id) && ById.ContainsKey(id.Trim());

    // Gabungkan seluruh scope unik dari produk terpilih (mendukung override scope dari respons server)
    public static IReadOnlyList<string> CollectScopes(
        IEnumerable<string> selectedProductIds,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? serverScopeOverrides = null)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();

        foreach (var rawId in selectedProductIds)
        {
            if (string.IsNullOrWhiteSpace(rawId)) continue;
            var id = rawId.Trim().ToLowerInvariant();

            IEnumerable<string>? scopes = null;
            if (serverScopeOverrides is not null && serverScopeOverrides.TryGetValue(id, out var overrideScopes) && overrideScopes.Count > 0)
            {
                scopes = overrideScopes;
            }
            else if (ById.TryGetValue(id, out var def))
            {
                scopes = def.Scopes;
            }

            if (scopes is null) continue;
            foreach (var scope in scopes)
            {
                var normalized = NormalizeScope(scope);
                if (!string.IsNullOrWhiteSpace(normalized) && seen.Add(normalized))
                {
                    result.Add(normalized);
                }
            }
        }

        return result;
    }

    public static string NormalizeScope(string scope)
    {
        var trimmed = scope.Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return string.Empty;
        if (trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }
        return ScopePrefix + trimmed.TrimStart('/');
    }
}

// Wrapper hasil panggilan REST API server aggregator
public sealed class ApiResult<T>
{
    public bool Success { get; init; }
    public int StatusCode { get; init; }
    public T? Data { get; init; }
    public string ErrorMessage { get; init; } = string.Empty;
    public string RawBody { get; init; } = string.Empty;
    public long LatencyMs { get; init; }

    public static ApiResult<T> Ok(T data, int statusCode, long latencyMs, string rawBody = "") => new()
    {
        Success = true,
        StatusCode = statusCode,
        Data = data,
        LatencyMs = latencyMs,
        RawBody = rawBody
    };

    public static ApiResult<T> Fail(int statusCode, string errorMessage, long latencyMs, string rawBody = "") => new()
    {
        Success = false,
        StatusCode = statusCode,
        ErrorMessage = errorMessage,
        LatencyMs = latencyMs,
        RawBody = rawBody
    };
}

public sealed class HealthResponse
{
    [JsonPropertyName("ok")]
    public bool Ok { get; set; }

    [JsonPropertyName("service")]
    public string Service { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;
}

public sealed class ServerProductMeta
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("scopes")]
    public List<string> Scopes { get; set; } = [];
}

public sealed class ServiceInfoResponse
{
    [JsonPropertyName("ok")]
    public bool Ok { get; set; }

    [JsonPropertyName("service")]
    public string Service { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("mcp_url")]
    public string McpUrl { get; set; } = string.Empty;

    [JsonPropertyName("endpoints")]
    public Dictionary<string, string> Endpoints { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("products")]
    public List<ServerProductMeta> Products { get; set; } = [];
}

public sealed class AuthResponse
{
    public bool Ok { get; set; }
    public string Email { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string McpUrl { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

public sealed class CredentialsUpdateResponse
{
    public bool Ok { get; set; }
    public bool ReconnectRequired { get; set; }
    public string ClientId { get; set; } = string.Empty;
    public List<string> Products { get; set; } = [];
    public string Message { get; set; } = string.Empty;
}

public sealed class ProductStatusItem
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public bool Selected { get; set; }
    public bool Connected { get; set; }
    public List<string> Scopes { get; set; } = [];
}

public sealed class ServerStatusResponse
{
    public bool Ok { get; set; }
    public string Email { get; set; } = string.Empty;
    public string McpUrl { get; set; } = string.Empty;
    public bool CredentialsConfigured { get; set; }
    public string ClientId { get; set; } = string.Empty;
    public bool Connected { get; set; }
    public string ConnectionState { get; set; } = string.Empty;
    public DateTimeOffset? TokenExpiresAtUtc { get; set; }
    public List<string> GrantedScopes { get; set; } = [];
    public List<string> SelectedProducts { get; set; } = [];
    public List<ProductStatusItem> Products { get; set; } = [];
}

public sealed class OAuthTokenExchangeResult
{
    public bool Success { get; init; }
    public string AccessToken { get; init; } = string.Empty;
    public string RefreshToken { get; init; } = string.Empty;
    public long ExpiresAtEpochSeconds { get; init; }
    public DateTimeOffset ExpiresAtUtc { get; init; }
    public List<string> Scopes { get; init; } = [];
    public string ErrorMessage { get; init; } = string.Empty;
}

public sealed class McpToolInfo
{
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string ProductNamespace { get; init; } = string.Empty;
    public JsonNode? InputSchema { get; init; }
    public string InputSchemaPretty { get; init; } = "{}";
}

public sealed class McpRpcResult
{
    public bool Success { get; init; }
    public int StatusCode { get; init; }
    public long LatencyMs { get; init; }
    public bool WasSseStream { get; init; }
    public string Method { get; init; } = string.Empty;
    public JsonNode? ResultNode { get; init; }
    public JsonNode? ErrorNode { get; init; }
    public bool HasElicitationPayload { get; init; }
    public string FormattedResponse { get; init; } = string.Empty;
    public string ErrorMessage { get; init; } = string.Empty;
    public List<McpToolInfo> Tools { get; init; } = [];
}

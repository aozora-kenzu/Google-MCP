using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GoogleMCP.Core.Models;
using GoogleMCP.Core.Storage;

namespace GoogleMCP.Core.Services;

// Client HTTP untuk seluruh endpoint REST JSON server Google MCP Aggregator
public sealed class GoogleMcpApiClient
{
    private readonly HttpClient _http;
    private readonly AppLogService _log;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public GoogleMcpApiClient(HttpClient http, AppLogService log)
    {
        _http = http;
        _log = log;
    }

    public static string NormalizeBaseUrl(string? rawBaseUrl)
    {
        var candidate = string.IsNullOrWhiteSpace(rawBaseUrl)
            ? AppSettings.DefaultServerBaseUrl
            : rawBaseUrl.Trim();

        if (!candidate.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            && !candidate.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            candidate = "https://" + candidate;
        }

        return candidate.TrimEnd('/');
    }

    public async Task<ApiResult<HealthResponse>> GetHealthAsync(string baseUrl, CancellationToken ct = default)
    {
        var url = $"{NormalizeBaseUrl(baseUrl)}/api/health";
        return await SendJsonAsync(
            HttpMethod.Get,
            url,
            apiKey: null,
            bodyObj: null,
            parser: (root, _) => new HealthResponse
            {
                Ok = GetBool(root, "ok") ?? true,
                Service = GetString(root, "service") ?? "google-mcp-aggregator",
                Version = GetString(root, "version") ?? string.Empty
            },
            logCategory: "Health",
            ct: ct);
    }

    public async Task<ApiResult<ServiceInfoResponse>> GetServiceInfoAsync(string baseUrl, CancellationToken ct = default)
    {
        var url = $"{NormalizeBaseUrl(baseUrl)}/";
        return await SendJsonAsync(
            HttpMethod.Get,
            url,
            apiKey: null,
            bodyObj: null,
            parser: (_, raw) => JsonSerializer.Deserialize<ServiceInfoResponse>(raw, JsonOptions) ?? new ServiceInfoResponse(),
            logCategory: "Server",
            ct: ct);
    }

    public async Task<ApiResult<AuthResponse>> RegisterAsync(
        string baseUrl,
        string email,
        string password,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return ApiResult<AuthResponse>.Fail(0, "Email address is required.", 0);
        }

        if (string.IsNullOrEmpty(password) || password.Length < 8)
        {
            return ApiResult<AuthResponse>.Fail(0, "Password must be at least 8 characters.", 0);
        }

        var url = $"{NormalizeBaseUrl(baseUrl)}/api/register";
        var payload = new Dictionary<string, object>
        {
            ["email"] = email.Trim(),
            ["password"] = password
        };

        return await SendJsonAsync(
            HttpMethod.Post,
            url,
            apiKey: null,
            bodyObj: payload,
            parser: (root, _) => ParseAuthResponse(root, email.Trim(), NormalizeBaseUrl(baseUrl)),
            logCategory: "Auth",
            ct: ct);
    }

    public async Task<ApiResult<AuthResponse>> LoginAsync(
        string baseUrl,
        string email,
        string password,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return ApiResult<AuthResponse>.Fail(0, "Email address is required.", 0);
        }

        if (string.IsNullOrEmpty(password))
        {
            return ApiResult<AuthResponse>.Fail(0, "Password is required.", 0);
        }

        var url = $"{NormalizeBaseUrl(baseUrl)}/api/login";
        var payload = new Dictionary<string, object>
        {
            ["email"] = email.Trim(),
            ["password"] = password
        };

        return await SendJsonAsync(
            HttpMethod.Post,
            url,
            apiKey: null,
            bodyObj: payload,
            parser: (root, _) => ParseAuthResponse(root, email.Trim(), NormalizeBaseUrl(baseUrl)),
            logCategory: "Auth",
            ct: ct);
    }

    public async Task<ApiResult<CredentialsUpdateResponse>> UpdateCredentialsAsync(
        string baseUrl,
        string apiKey,
        string clientId,
        string? clientSecret,
        IEnumerable<string> products,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return ApiResult<CredentialsUpdateResponse>.Fail(0, "Active API key is required. Register or sign in first.", 0);
        }

        if (string.IsNullOrWhiteSpace(clientId))
        {
            return ApiResult<CredentialsUpdateResponse>.Fail(0, "Google OAuth Client ID is required.", 0);
        }

        var validProducts = products
            .Where(GoogleProductCatalog.IsValidProductId)
            .Select(p => p.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (validProducts.Count == 0)
        {
            return ApiResult<CredentialsUpdateResponse>.Fail(0, "Select at least one Google Workspace product.", 0);
        }

        var payload = new Dictionary<string, object>
        {
            ["client_id"] = clientId.Trim(),
            ["products"] = validProducts
        };

        // Pada pembaruan dengan client_id sama, client_secret boleh dikosongkan untuk mempertahankan secret lama
        if (!string.IsNullOrWhiteSpace(clientSecret))
        {
            payload["client_secret"] = clientSecret.Trim();
        }

        var url = $"{NormalizeBaseUrl(baseUrl)}/api/credentials";
        return await SendJsonAsync(
            HttpMethod.Put,
            url,
            apiKey: apiKey,
            bodyObj: payload,
            parser: (root, _) => new CredentialsUpdateResponse
            {
                Ok = GetBool(root, "ok") ?? true,
                ReconnectRequired = GetBool(root, "reconnect_required")
                    ?? GetBool(root, "reconnectRequired")
                    ?? false,
                ClientId = GetString(root, "client_id") ?? clientId.Trim(),
                Products = GetStringList(root, "products").Count > 0 ? GetStringList(root, "products") : validProducts,
                Message = GetString(root, "message") ?? "Credentials updated."
            },
            logCategory: "Credentials",
            ct: ct);
    }

    public async Task<ApiResult<bool>> UploadTokensAsync(
        string baseUrl,
        string apiKey,
        string refreshToken,
        string? accessToken,
        long? expiresAtEpochSeconds,
        IEnumerable<string>? scopes,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return ApiResult<bool>.Fail(0, "Active API key is required.", 0);
        }

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return ApiResult<bool>.Fail(0, "Google refresh_token is required. Ensure prompt=consent and access_type=offline were approved.", 0);
        }

        var payload = new Dictionary<string, object>
        {
            ["refresh_token"] = refreshToken.Trim()
        };

        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            payload["access_token"] = accessToken.Trim();
        }

        if (expiresAtEpochSeconds is > 0)
        {
            payload["expires_at"] = expiresAtEpochSeconds.Value;
        }

        var scopeList = scopes?
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (scopeList is { Count: > 0 })
        {
            payload["scopes"] = scopeList;
        }

        var url = $"{NormalizeBaseUrl(baseUrl)}/api/tokens";
        return await SendJsonAsync(
            HttpMethod.Put,
            url,
            apiKey: apiKey,
            bodyObj: payload,
            parser: (root, _) => GetBool(root, "ok") ?? true,
            logCategory: "Tokens",
            ct: ct);
    }

    public async Task<ApiResult<ServerStatusResponse>> GetStatusAsync(
        string baseUrl,
        string apiKey,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return ApiResult<ServerStatusResponse>.Fail(0, "Active API key is required.", 0);
        }

        var normalizedBase = NormalizeBaseUrl(baseUrl);
        var url = $"{normalizedBase}/api/status";

        return await SendJsonAsync(
            HttpMethod.Get,
            url,
            apiKey: apiKey,
            bodyObj: null,
            parser: (root, _) => ParseStatusResponse(root, normalizedBase),
            logCategory: "Status",
            ct: ct);
    }

    public async Task<ApiResult<bool>> DeleteCredentialsAsync(
        string baseUrl,
        string apiKey,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return ApiResult<bool>.Fail(0, "Active API key is required.", 0);
        }

        var url = $"{NormalizeBaseUrl(baseUrl)}/api/credentials";
        return await SendJsonAsync(
            HttpMethod.Delete,
            url,
            apiKey: apiKey,
            bodyObj: null,
            parser: (root, _) => GetBool(root, "ok") ?? true,
            logCategory: "Credentials",
            ct: ct);
    }

    public async Task<ApiResult<AuthResponse>> RotateApiKeyAsync(
        string baseUrl,
        string apiKey,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return ApiResult<AuthResponse>.Fail(0, "Active API key is required.", 0);
        }

        var normalizedBase = NormalizeBaseUrl(baseUrl);
        var url = $"{normalizedBase}/api/apikey/rotate";
        return await SendJsonAsync(
            HttpMethod.Post,
            url,
            apiKey: apiKey,
            bodyObj: new Dictionary<string, object>(),
            parser: (root, _) => ParseAuthResponse(root, string.Empty, normalizedBase),
            logCategory: "Auth",
            ct: ct);
    }

    private async Task<ApiResult<T>> SendJsonAsync<T>(
        HttpMethod method,
        string url,
        string? apiKey,
        object? bodyObj,
        Func<JsonNode?, string, T> parser,
        string logCategory,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var req = new HttpRequestMessage(method, url);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
            }

            if (bodyObj is not null)
            {
                var jsonBody = JsonSerializer.Serialize(bodyObj);
                req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
            }

            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            var raw = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            sw.Stop();

            JsonNode? root = null;
            if (!string.IsNullOrWhiteSpace(raw))
            {
                try { root = JsonNode.Parse(raw); } catch { }
            }

            if (!resp.IsSuccessStatusCode)
            {
                var errMsg = ExtractErrorMessage(root, (int)resp.StatusCode, raw);
                _log.Warn(logCategory, $"{method.Method} {new Uri(url).AbsolutePath} -> HTTP {(int)resp.StatusCode} ({sw.ElapsedMilliseconds} ms): {errMsg}");
                return ApiResult<T>.Fail((int)resp.StatusCode, errMsg, sw.ElapsedMilliseconds, raw);
            }

            var data = parser(root, raw);
            _log.Info(logCategory, $"{method.Method} {new Uri(url).AbsolutePath} -> HTTP {(int)resp.StatusCode} ({sw.ElapsedMilliseconds} ms)");
            return ApiResult<T>.Ok(data, (int)resp.StatusCode, sw.ElapsedMilliseconds, raw);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            sw.Stop();
            _log.Warn(logCategory, $"{method.Method} {url} cancelled.");
            return ApiResult<T>.Fail(0, "Request was cancelled.", sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            _log.Error(logCategory, $"{method.Method} {url} failed", ex);
            return ApiResult<T>.Fail(0, $"Network error: {ex.Message}", sw.ElapsedMilliseconds);
        }
    }

    internal static AuthResponse ParseAuthResponse(JsonNode? root, string fallbackEmail, string normalizedBaseUrl)
    {
        return new AuthResponse
        {
            Ok = GetBool(root, "ok") ?? true,
            Email = GetString(root, "email") ?? fallbackEmail,
            ApiKey = GetString(root, "api_key") ?? GetString(root, "apiKey") ?? string.Empty,
            McpUrl = GetString(root, "mcp_url") ?? GetString(root, "mcpUrl") ?? $"{normalizedBaseUrl}/mcp",
            Message = GetString(root, "message") ?? string.Empty
        };
    }

    internal static ServerStatusResponse ParseStatusResponse(JsonNode? root, string normalizedBaseUrl)
    {
        var email = GetString(root, "email")
            ?? GetString(root?["account"], "email")
            ?? string.Empty;

        var mcpUrl = GetString(root, "mcp_url")
            ?? GetString(root, "mcpUrl")
            ?? $"{normalizedBaseUrl}/mcp";

        var clientId = GetString(root, "client_id")
            ?? GetString(root, "clientId")
            ?? GetString(root?["credentials"], "client_id")
            ?? GetString(root?["oauth"], "client_id")
            ?? string.Empty;

        var credsConfigured = GetBool(root, "credentials_configured")
            ?? GetBool(root, "has_credentials")
            ?? GetBool(root, "credentialsConfigured")
            ?? GetBool(root?["credentials"], "configured")
            ?? !string.IsNullOrWhiteSpace(clientId);

        var connected = GetBool(root, "connected")
            ?? GetBool(root, "google_connected")
            ?? GetBool(root, "has_tokens")
            ?? GetBool(root?["tokens"], "connected")
            ?? false;

        var connState = GetString(root, "connection_status")
            ?? GetString(root, "status")
            ?? (connected ? "connected" : credsConfigured ? "awaiting_google_oauth" : "not_configured");

        if (!connected && string.Equals(connState, "connected", StringComparison.OrdinalIgnoreCase))
        {
            connected = true;
        }

        var expiresAt = ParseFlexibleTimestamp(
            root?["expires_at"]
            ?? root?["token_expires_at"]
            ?? root?["tokenExpiresAt"]
            ?? root?["tokens"]?["expires_at"]);

        var grantedScopes = GetStringList(root, "scopes");
        if (grantedScopes.Count == 0)
        {
            grantedScopes = GetStringList(root, "granted_scopes");
        }
        if (grantedScopes.Count == 0 && root?["tokens"] is not null)
        {
            grantedScopes = GetStringList(root["tokens"], "scopes");
        }

        var selectedProducts = GetStringList(root, "selected_products");
        var products = ParseProductsNode(root?["products"]);

        if (selectedProducts.Count == 0 && products.Count > 0)
        {
            selectedProducts = products.Where(p => p.Selected).Select(p => p.Id).ToList();
        }
        else if (products.Count == 0 && selectedProducts.Count > 0)
        {
            foreach (var def in GoogleProductCatalog.All)
            {
                var isSelected = selectedProducts.Contains(def.Id, StringComparer.OrdinalIgnoreCase);
                products.Add(new ProductStatusItem
                {
                    Id = def.Id,
                    Label = def.Label,
                    Selected = isSelected,
                    Connected = isSelected && connected,
                    Scopes = [.. def.Scopes]
                });
            }
        }

        return new ServerStatusResponse
        {
            Ok = GetBool(root, "ok") ?? true,
            Email = email,
            McpUrl = mcpUrl,
            CredentialsConfigured = credsConfigured,
            ClientId = clientId,
            Connected = connected,
            ConnectionState = connState,
            TokenExpiresAtUtc = expiresAt,
            GrantedScopes = grantedScopes,
            SelectedProducts = selectedProducts,
            Products = products
        };
    }

    private static List<ProductStatusItem> ParseProductsNode(JsonNode? node)
    {
        var list = new List<ProductStatusItem>();
        if (node is JsonArray arr)
        {
            foreach (var item in arr)
            {
                if (item is JsonValue val && val.TryGetValue<string>(out var strId))
                {
                    var def = GoogleProductCatalog.ById.TryGetValue(strId, out var found) ? found : null;
                    list.Add(new ProductStatusItem
                    {
                        Id = strId,
                        Label = def?.Label ?? strId,
                        Selected = true,
                        Connected = false,
                        Scopes = def is not null ? [.. def.Scopes] : []
                    });
                }
                else if (item is JsonObject obj)
                {
                    var id = GetString(obj, "id") ?? GetString(obj, "product") ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    var def = GoogleProductCatalog.ById.TryGetValue(id, out var found) ? found : null;
                    list.Add(new ProductStatusItem
                    {
                        Id = id,
                        Label = GetString(obj, "label") ?? def?.Label ?? id,
                        Selected = GetBool(obj, "selected") ?? GetBool(obj, "enabled") ?? false,
                        Connected = GetBool(obj, "connected") ?? false,
                        Scopes = GetStringList(obj, "scopes")
                    });
                }
            }
        }
        else if (node is JsonObject mapObj)
        {
            foreach (var kv in mapObj)
            {
                if (kv.Value is not JsonObject obj) continue;
                var id = kv.Key;
                var def = GoogleProductCatalog.ById.TryGetValue(id, out var found) ? found : null;
                list.Add(new ProductStatusItem
                {
                    Id = id,
                    Label = GetString(obj, "label") ?? def?.Label ?? id,
                    Selected = GetBool(obj, "selected") ?? GetBool(obj, "enabled") ?? false,
                    Connected = GetBool(obj, "connected") ?? false,
                    Scopes = GetStringList(obj, "scopes")
                });
            }
        }

        return list;
    }

    internal static DateTimeOffset? ParseFlexibleTimestamp(JsonNode? node)
    {
        if (node is null) return null;

        if (node is JsonValue val)
        {
            if (val.TryGetValue<long>(out var num))
            {
                // Epoch milidetik bila > 10^11, selain itu epoch detik
                return num > 100_000_000_000L
                    ? DateTimeOffset.FromUnixTimeMilliseconds(num)
                    : DateTimeOffset.FromUnixTimeSeconds(num);
            }

            if (val.TryGetValue<double>(out var dbl) && dbl > 0)
            {
                var whole = (long)dbl;
                return whole > 100_000_000_000L
                    ? DateTimeOffset.FromUnixTimeMilliseconds(whole)
                    : DateTimeOffset.FromUnixTimeSeconds(whole);
            }

            if (val.TryGetValue<string>(out var str) && !string.IsNullOrWhiteSpace(str))
            {
                if (long.TryParse(str.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedLong))
                {
                    return parsedLong > 100_000_000_000L
                        ? DateTimeOffset.FromUnixTimeMilliseconds(parsedLong)
                        : DateTimeOffset.FromUnixTimeSeconds(parsedLong);
                }

                if (DateTimeOffset.TryParse(str.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
                {
                    return dto.ToUniversalTime();
                }
            }
        }

        return null;
    }

    private static string ExtractErrorMessage(JsonNode? root, int statusCode, string rawBody)
    {
        var serverErr = GetString(root, "error")
            ?? GetString(root, "message")
            ?? GetString(root?["error"], "message");

        if (!string.IsNullOrWhiteSpace(serverErr))
        {
            return statusCode switch
            {
                409 => $"{serverErr} Use Login to recover your existing account.",
                401 => $"{serverErr} Check your credentials or API key.",
                _ => serverErr
            };
        }

        return statusCode switch
        {
            401 => "Unauthorized (HTTP 401). Invalid email/password or API key.",
            409 => "Account already exists (HTTP 409). Sign in using Login to recover your account.",
            429 => "Rate limit exceeded (HTTP 429). Wait a moment and try again.",
            _ => string.IsNullOrWhiteSpace(rawBody)
                ? $"Request failed with HTTP {statusCode}."
                : $"HTTP {statusCode}: {Truncate(rawBody.Trim(), 220)}"
        };
    }

    private static string? GetString(JsonNode? node, string key)
    {
        if (node is not JsonObject obj) return null;
        if (!obj.TryGetPropertyValue(key, out var val) || val is null) return null;
        if (val is JsonValue jv && jv.TryGetValue<string>(out var s)) return s;
        return null;
    }

    private static bool? GetBool(JsonNode? node, string key)
    {
        if (node is not JsonObject obj) return null;
        if (!obj.TryGetPropertyValue(key, out var val) || val is null) return null;
        if (val is JsonValue jv && jv.TryGetValue<bool>(out var b)) return b;
        return null;
    }

    private static List<string> GetStringList(JsonNode? node, string key)
    {
        var result = new List<string>();
        if (node is not JsonObject obj) return result;
        if (!obj.TryGetPropertyValue(key, out var val) || val is not JsonArray arr) return result;
        foreach (var item in arr)
        {
            if (item is JsonValue jv && jv.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s))
            {
                result.Add(s.Trim());
            }
        }
        return result;
    }

    private static string Truncate(string text, int max)
        => text.Length <= max ? text : text[..max] + "...";
}

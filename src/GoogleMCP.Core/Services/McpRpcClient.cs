using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GoogleMCP.Core.Models;
using GoogleMCP.Core.Storage;

namespace GoogleMCP.Core.Services;

// Client JSON-RPC 2.0 untuk mengetes endpoint /mcp (mendukung respons JSON biasa maupun SSE Streamable HTTP)
public sealed class McpRpcClient
{
    public const string ProtocolVersion = "2025-03-26";

    private readonly HttpClient _http;
    private readonly AppLogService _log;
    private int _requestId;

    private static readonly JsonSerializerOptions PrettyOptions = new()
    {
        WriteIndented = true
    };

    public McpRpcClient(HttpClient http, AppLogService log)
    {
        _http = http;
        _log = log;
    }

    public Task<McpRpcResult> InitializeAsync(string mcpUrl, string apiKey, CancellationToken ct = default)
    {
        var paramsObj = new JsonObject
        {
            ["protocolVersion"] = ProtocolVersion,
            ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject
            {
                ["name"] = "GoogleMCP",
                ["version"] = "1.0.0"
            }
        };
        return SendRpcAsync(mcpUrl, apiKey, "initialize", paramsObj, ct);
    }

    public Task<McpRpcResult> PingAsync(string mcpUrl, string apiKey, CancellationToken ct = default)
        => SendRpcAsync(mcpUrl, apiKey, "ping", new JsonObject(), ct);

    public Task<McpRpcResult> ListToolsAsync(string mcpUrl, string apiKey, CancellationToken ct = default)
        => SendRpcAsync(mcpUrl, apiKey, "tools/list", new JsonObject(), ct);

    public Task<McpRpcResult> CallToolAsync(
        string mcpUrl,
        string apiKey,
        string toolName,
        string? argumentsJson,
        CancellationToken ct = default)
    {
        JsonNode argsNode;
        if (string.IsNullOrWhiteSpace(argumentsJson))
        {
            argsNode = new JsonObject();
        }
        else
        {
            try
            {
                argsNode = JsonNode.Parse(argumentsJson) ?? new JsonObject();
            }
            catch (JsonException ex)
            {
                return Task.FromResult(new McpRpcResult
                {
                    Success = false,
                    Method = "tools/call",
                    ErrorMessage = $"Invalid JSON arguments: {ex.Message}"
                });
            }
        }

        var paramsObj = new JsonObject
        {
            ["name"] = toolName.Trim(),
            ["arguments"] = argsNode
        };

        return SendRpcAsync(mcpUrl, apiKey, "tools/call", paramsObj, ct);
    }

    public async Task<McpRpcResult> SendRpcAsync(
        string mcpUrl,
        string apiKey,
        string method,
        JsonNode? @params,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(mcpUrl))
        {
            return new McpRpcResult { Success = false, Method = method, ErrorMessage = "MCP endpoint URL is empty." };
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new McpRpcResult { Success = false, Method = method, ErrorMessage = "Active API key is required to test /mcp." };
        }

        var id = Interlocked.Increment(ref _requestId);
        var rpcBody = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["method"] = method
        };
        if (@params is not null)
        {
            rpcBody["params"] = @params.DeepClone();
        }

        var sw = Stopwatch.StartNew();
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, mcpUrl.Trim());
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            req.Content = new StringContent(rpcBody.ToJsonString(), Encoding.UTF8, "application/json");

            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            var raw = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var contentType = resp.Content.Headers.ContentType?.MediaType ?? string.Empty;
            sw.Stop();

            var isSse = contentType.Contains("event-stream", StringComparison.OrdinalIgnoreCase)
                || raw.TrimStart().StartsWith("event:", StringComparison.OrdinalIgnoreCase)
                || raw.TrimStart().StartsWith("data:", StringComparison.OrdinalIgnoreCase);

            var parsed = ParseJsonOrSsePayload(raw, isSse);

            if (!resp.IsSuccessStatusCode)
            {
                var errMsg = ExtractRpcErrorMessage(parsed) ?? $"MCP HTTP {(int)resp.StatusCode}";
                _log.Warn("MCP", $"{method} -> HTTP {(int)resp.StatusCode} ({sw.ElapsedMilliseconds} ms): {errMsg}");
                return new McpRpcResult
                {
                    Success = false,
                    StatusCode = (int)resp.StatusCode,
                    LatencyMs = sw.ElapsedMilliseconds,
                    WasSseStream = isSse,
                    Method = method,
                    ErrorNode = parsed?["error"]?.DeepClone(),
                    HasElicitationPayload = DetectElicitationPayload(parsed, raw),
                    FormattedResponse = FormatJsonOrRaw(parsed, raw),
                    ErrorMessage = errMsg
                };
            }

            if (parsed?["error"] is JsonNode rpcErr)
            {
                var errMsg = ExtractRpcErrorMessage(parsed) ?? "MCP JSON-RPC returned an error.";
                var hasElicitation = DetectElicitationPayload(parsed, raw);
                _log.Warn("MCP", $"{method} -> JSON-RPC error ({sw.ElapsedMilliseconds} ms): {errMsg}");
                return new McpRpcResult
                {
                    Success = false,
                    StatusCode = (int)resp.StatusCode,
                    LatencyMs = sw.ElapsedMilliseconds,
                    WasSseStream = isSse,
                    Method = method,
                    ErrorNode = rpcErr.DeepClone(),
                    HasElicitationPayload = hasElicitation,
                    FormattedResponse = FormatJsonOrRaw(parsed, raw),
                    ErrorMessage = hasElicitation
                        ? $"{errMsg} (Google interactive approval / MCP form elicitation required)"
                        : errMsg
                };
            }

            var tools = method.Equals("tools/list", StringComparison.OrdinalIgnoreCase)
                ? ExtractTools(parsed)
                : [];

            _log.Info("MCP", $"{method} -> OK ({sw.ElapsedMilliseconds} ms, {(isSse ? "SSE" : "JSON")}{(tools.Count > 0 ? $", {tools.Count} tools" : "")})");
            return new McpRpcResult
            {
                Success = true,
                StatusCode = (int)resp.StatusCode,
                LatencyMs = sw.ElapsedMilliseconds,
                WasSseStream = isSse,
                Method = method,
                ResultNode = parsed?["result"]?.DeepClone(),
                FormattedResponse = FormatJsonOrRaw(parsed, raw),
                Tools = tools
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            sw.Stop();
            return new McpRpcResult { Success = false, Method = method, LatencyMs = sw.ElapsedMilliseconds, ErrorMessage = "MCP request cancelled." };
        }
        catch (Exception ex)
        {
            sw.Stop();
            _log.Error("MCP", $"{method} failed", ex);
            return new McpRpcResult { Success = false, Method = method, LatencyMs = sw.ElapsedMilliseconds, ErrorMessage = $"MCP request error: {ex.Message}" };
        }
    }

    // Parse payload JSON langsung atau ekstrak event JSON terakhir dari respons SSE (Streamable HTTP)
    public static JsonNode? ParseJsonOrSsePayload(string raw, bool isSse)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        if (!isSse)
        {
            try { return JsonNode.Parse(raw); } catch { }
        }

        JsonNode? lastValid = null;
        var dataLines = new List<string>();

        void FlushEvent()
        {
            if (dataLines.Count == 0) return;
            var payload = string.Join('\n', dataLines).Trim();
            dataLines.Clear();
            if (string.IsNullOrWhiteSpace(payload) || payload == "[DONE]") return;
            try
            {
                var node = JsonNode.Parse(payload);
                if (node is not null) lastValid = node;
            }
            catch { }
        }

        using var reader = new StringReader(raw);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                FlushEvent();
                continue;
            }

            if (line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                dataLines.Add(line[5..].TrimStart());
            }
        }
        FlushEvent();

        if (lastValid is not null) return lastValid;

        try { return JsonNode.Parse(raw); } catch { return null; }
    }

    public static List<McpToolInfo> ExtractTools(JsonNode? root)
    {
        var list = new List<McpToolInfo>();
        var toolsArr = root?["result"]?["tools"] as JsonArray ?? root?["tools"] as JsonArray;
        if (toolsArr is null) return list;

        foreach (var item in toolsArr)
        {
            if (item is not JsonObject obj) continue;
            var name = obj["name"]?.GetValue<string>() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name)) continue;

            var desc = obj["description"]?.GetValue<string>() ?? string.Empty;
            var schema = obj["inputSchema"]?.DeepClone();
            var underscore = name.IndexOf('_');
            var ns = underscore > 0 ? name[..underscore] : "general";

            list.Add(new McpToolInfo
            {
                Name = name,
                Description = desc,
                ProductNamespace = ns,
                InputSchema = schema,
                InputSchemaPretty = schema?.ToJsonString(PrettyOptions) ?? "{}"
            });
        }

        return list;
    }

    public static bool DetectElicitationPayload(JsonNode? root, string raw)
    {
        if (raw.Contains("elicitation", StringComparison.OrdinalIgnoreCase)) return true;
        var errData = root?["error"]?["data"];
        return errData is not null && errData.ToJsonString().Contains("elicitation", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExtractRpcErrorMessage(JsonNode? root)
    {
        var msg = root?["error"]?["message"]?.GetValue<string>()
            ?? root?["error"]?.GetValue<string>()
            ?? root?["message"]?.GetValue<string>();
        var code = root?["error"]?["code"]?.ToJsonString();
        if (!string.IsNullOrWhiteSpace(msg))
        {
            return string.IsNullOrWhiteSpace(code) ? msg : $"[{code}] {msg}";
        }
        return null;
    }

    private static string FormatJsonOrRaw(JsonNode? parsed, string raw)
    {
        if (parsed is not null)
        {
            try { return parsed.ToJsonString(PrettyOptions); } catch { }
        }
        return raw;
    }
}

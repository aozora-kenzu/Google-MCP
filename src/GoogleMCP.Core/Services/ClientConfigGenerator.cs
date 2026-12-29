using System.Text.Encodings.Web;
using System.Text.Json;
using GoogleMCP.Core.Security;

namespace GoogleMCP.Core.Services;

// Generator potongan konfigurasi MCP siap tempel untuk berbagai client AI (Streamable HTTP)
public static class ClientConfigGenerator
{
    private static readonly JsonSerializerOptions PrettyOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string BuildStandardMcpServersJson(string mcpUrl, string? apiKey, bool revealSecret)
    {
        var token = ResolveTokenDisplay(apiKey, revealSecret);
        var obj = new
        {
            mcpServers = new Dictionary<string, object>
            {
                ["google-workspace"] = new
                {
                    url = NormalizeMcpUrl(mcpUrl),
                    headers = new Dictionary<string, string>
                    {
                        ["Authorization"] = $"Bearer {token}"
                    }
                }
            }
        };
        return JsonSerializer.Serialize(obj, PrettyOptions);
    }

    public static string BuildVsCodeMcpJson(string mcpUrl, string? apiKey, bool revealSecret)
    {
        var token = ResolveTokenDisplay(apiKey, revealSecret);
        var obj = new
        {
            servers = new Dictionary<string, object>
            {
                ["google-workspace"] = new
                {
                    type = "http",
                    url = NormalizeMcpUrl(mcpUrl),
                    headers = new Dictionary<string, string>
                    {
                        ["Authorization"] = $"Bearer {token}"
                    }
                }
            }
        };
        return JsonSerializer.Serialize(obj, PrettyOptions);
    }

    public static string BuildCurlTestCommand(string mcpUrl, string? apiKey, bool revealSecret)
    {
        var token = ResolveTokenDisplay(apiKey, revealSecret);
        var url = NormalizeMcpUrl(mcpUrl);
        return $"curl -X POST \"{url}\" \\\n  -H \"Authorization: Bearer {token}\" \\\n  -H \"Content-Type: application/json\" \\\n  -d '{{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\",\"params\":{{}}}}'";
    }

    private static string ResolveTokenDisplay(string? apiKey, bool revealSecret)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return "<YOUR_GMCP_API_KEY>";
        }

        return revealSecret ? apiKey.Trim() : DpapiSecretStore.Mask(apiKey.Trim());
    }

    private static string NormalizeMcpUrl(string? mcpUrl)
        => string.IsNullOrWhiteSpace(mcpUrl) ? "https://google-mcp.botsec.dev/mcp" : mcpUrl.Trim();
}

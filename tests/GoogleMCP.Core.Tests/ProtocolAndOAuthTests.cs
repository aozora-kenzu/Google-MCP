using System.Net;
using System.Security.Cryptography;
using System.Text;
using GoogleMCP.Core.Models;
using GoogleMCP.Core.Security;
using GoogleMCP.Core.Services;
using GoogleMCP.Core.Storage;
using Xunit;

namespace GoogleMCP.Core.Tests;

public sealed class ProtocolAndOAuthTests : IDisposable
{
    private readonly string _tempDir;
    private readonly AppLogService _log;

    public ProtocolAndOAuthTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "GoogleMCP_ProtoTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _log = new AppLogService(new PortablePaths(_tempDir), new SecretRedactor());
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { }
    }

    [Fact]
    public void GoogleProductCatalog_HasAllTenProducts_AndDeduplicatesSharedScopes()
    {
        Assert.Equal(10, GoogleProductCatalog.All.Count);
        var ids = GoogleProductCatalog.All.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var expected in new[] { "drive", "gmail", "docs", "sheets", "slides", "calendar", "chat", "tasks", "people", "searchconsole" })
        {
            Assert.Contains(expected, ids);
        }

        // drive + docs + sheets berbagi scope drive.readonly & drive.file -> harus terdeduplikasi
        var scopes = GoogleProductCatalog.CollectScopes(["drive", "docs", "sheets"]);
        Assert.Equal(scopes.Count, scopes.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains("https://www.googleapis.com/auth/drive.readonly", scopes);
        Assert.Contains("https://www.googleapis.com/auth/documents", scopes);
        Assert.Contains("https://www.googleapis.com/auth/spreadsheets", scopes);
        Assert.Contains("https://www.googleapis.com/auth/webmasters.readonly",
            GoogleProductCatalog.CollectScopes(["searchconsole"]));
    }

    [Fact]
    public void GoogleOAuthLoopbackService_PkceChallengeAndAuthUrl_AreRfcCompliant()
    {
        var (verifier, challenge) = GoogleOAuthLoopbackService.GeneratePkcePair();
        var expectedChallenge = GoogleOAuthLoopbackService.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        Assert.Equal(expectedChallenge, challenge);

        var redirect = GoogleOAuthLoopbackService.BuildRedirectUri(8765, "/callback");
        Assert.Equal("http://127.0.0.1:8765/callback", redirect);

        var authUrl = GoogleOAuthLoopbackService.BuildAuthorizationUrl(
            "12345.apps.googleusercontent.com",
            redirect,
            ["https://www.googleapis.com/auth/drive.readonly", "https://www.googleapis.com/auth/gmail.readonly"],
            challenge,
            "state-xyz");

        Assert.Contains("response_type=code", authUrl);
        Assert.Contains("access_type=offline", authUrl);
        Assert.Contains("prompt=consent", authUrl);
        Assert.Contains("code_challenge_method=S256", authUrl);
        Assert.Contains("state=state-xyz", authUrl);
        Assert.Contains(Uri.EscapeDataString(redirect), authUrl);

        var (path, query) = GoogleOAuthLoopbackService.ParseHttpRequestTarget("GET /callback?code=auth_123&state=state-xyz HTTP/1.1");
        Assert.Equal("/callback", path);
        Assert.Equal("auth_123", query["code"]);
        Assert.Equal("state-xyz", query["state"]);
        Assert.True(GoogleOAuthLoopbackService.FixedTimeEquals("state-xyz", query["state"]));
        Assert.False(GoogleOAuthLoopbackService.FixedTimeEquals("state-xyz", "state-other"));
    }

    [Fact]
    public async Task GoogleMcpApiClient_HandlesRegisterLoginCredentialsStatusAndRotate()
    {
        var issuedKey = "gmcp_" + new string('B', 43);
        var rotatedKey = "gmcp_" + new string('C', 43);
        string? lastPutCredBody = null;

        var handler = new StubHttpHandler(async (req, _) =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (req.Method == HttpMethod.Post && path == "/api/register")
            {
                return JsonResp(HttpStatusCode.Created, $$"""{"ok":true,"api_key":"{{issuedKey}}","mcp_url":"https://google-mcp.botsec.dev/mcp"}""");
            }
            if (req.Method == HttpMethod.Put && path == "/api/credentials")
            {
                lastPutCredBody = await req.Content!.ReadAsStringAsync();
                return JsonResp(HttpStatusCode.OK, """{"ok":true,"reconnect_required":true,"client_id":"cid.apps.googleusercontent.com","products":["drive","gmail"]}""");
            }
            if (req.Method == HttpMethod.Get && path == "/api/status")
            {
                return JsonResp(HttpStatusCode.OK, """
                {
                  "ok": true,
                  "email": "user@example.com",
                  "mcp_url": "https://google-mcp.botsec.dev/mcp",
                  "credentials_configured": true,
                  "client_id": "cid.apps.googleusercontent.com",
                  "connected": true,
                  "expires_at": 1767225600,
                  "scopes": ["https://www.googleapis.com/auth/drive.readonly"],
                  "products": [
                    {"id":"drive","label":"Google Drive","selected":true,"connected":true,"scopes":["https://www.googleapis.com/auth/drive.readonly"]},
                    {"id":"gmail","label":"Gmail","selected":true,"connected":true,"scopes":["https://www.googleapis.com/auth/gmail.readonly"]}
                  ]
                }
                """);
            }
            if (req.Method == HttpMethod.Post && path == "/api/apikey/rotate")
            {
                return JsonResp(HttpStatusCode.OK, $$"""{"ok":true,"api_key":"{{rotatedKey}}"}""");
            }
            return JsonResp(HttpStatusCode.NotFound, """{"error":"not found"}""");
        });

        using var http = new HttpClient(handler);
        var client = new GoogleMcpApiClient(http, _log);

        var reg = await client.RegisterAsync("https://google-mcp.botsec.dev", "user@example.com", "password-1234");
        Assert.True(reg.Success);
        Assert.Equal(issuedKey, reg.Data!.ApiKey);

        // Uji update credentials dengan client_secret kosong (mempertahankan secret di server)
        var cred = await client.UpdateCredentialsAsync("https://google-mcp.botsec.dev", issuedKey, "cid.apps.googleusercontent.com", null, ["drive", "gmail"]);
        Assert.True(cred.Success);
        Assert.True(cred.Data!.ReconnectRequired);
        Assert.NotNull(lastPutCredBody);
        Assert.DoesNotContain("client_secret", lastPutCredBody);

        var status = await client.GetStatusAsync("https://google-mcp.botsec.dev", issuedKey);
        Assert.True(status.Success);
        Assert.Equal("user@example.com", status.Data!.Email);
        Assert.True(status.Data.Connected);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1767225600), status.Data.TokenExpiresAtUtc);
        Assert.Equal(2, status.Data.Products.Count);

        var rot = await client.RotateApiKeyAsync("https://google-mcp.botsec.dev", issuedKey);
        Assert.True(rot.Success);
        Assert.Equal(rotatedKey, rot.Data!.ApiKey);
    }

    [Fact]
    public async Task McpRpcClient_ParsesSseStreamableHttpAndExtractsNamespacedTools()
    {
        var sseBody = """
            event: message
            data: {"jsonrpc":"2.0","id":1,"result":{"tools":[{"name":"drive_search_files","description":"Search Drive files","inputSchema":{"type":"object"}},{"name":"gmail_list_messages","description":"List Gmail messages","inputSchema":{"type":"object"}}]}}

            """;

        var handler = new StubHttpHandler((_, _) =>
        {
            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sseBody, Encoding.UTF8, "text/event-stream")
            };
            return Task.FromResult(resp);
        });

        using var http = new HttpClient(handler);
        var mcp = new McpRpcClient(http, _log);
        var result = await mcp.ListToolsAsync("https://google-mcp.botsec.dev/mcp", "gmcp_" + new string('D', 43));

        Assert.True(result.Success);
        Assert.True(result.WasSseStream);
        Assert.Equal(2, result.Tools.Count);
        Assert.Equal("drive", result.Tools[0].ProductNamespace);
        Assert.Equal("gmail_list_messages", result.Tools[1].Name);
    }

    [Fact]
    public async Task McpRpcClient_DetectsElicitationPayload_AndRejectsInvalidArgumentsJson()
    {
        var handler = new StubHttpHandler((_, _) =>
            Task.FromResult(JsonResp(HttpStatusCode.OK, """{"jsonrpc":"2.0","id":2,"error":{"code":-32001,"message":"Approval required","data":{"elicitation":{"mode":"form"}}}}""")));

        using var http = new HttpClient(handler);
        var mcp = new McpRpcClient(http, _log);

        var badJson = await mcp.CallToolAsync("https://google-mcp.botsec.dev/mcp", "gmcp_key", "gmail_send", "{invalid json");
        Assert.False(badJson.Success);
        Assert.Contains("Invalid JSON", badJson.ErrorMessage);

        var elicitation = await mcp.CallToolAsync("https://google-mcp.botsec.dev/mcp", "gmcp_key", "gmail_send", "{}");
        Assert.False(elicitation.Success);
        Assert.True(elicitation.HasElicitationPayload);
    }

    [Fact]
    public void ClientConfigGenerator_MasksAndRevealsApiKeyProperly()
    {
        var key = "gmcp_1234567890abcdefghijklmnopqrstuvwxyzABC";
        var masked = ClientConfigGenerator.BuildStandardMcpServersJson("https://google-mcp.botsec.dev/mcp", key, revealSecret: false);
        var revealed = ClientConfigGenerator.BuildStandardMcpServersJson("https://google-mcp.botsec.dev/mcp", key, revealSecret: true);
        var vscode = ClientConfigGenerator.BuildVsCodeMcpJson("https://google-mcp.botsec.dev/mcp", key, revealSecret: true);

        Assert.DoesNotContain(key, masked);
        Assert.Contains("gmcp_1...zABC", masked);
        Assert.Contains(key, revealed);
        Assert.Contains("\"type\": \"http\"", vscode);
    }

    private static HttpResponseMessage JsonResp(HttpStatusCode status, string json)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class StubHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;
        public StubHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) => _handler = handler;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _handler(request, cancellationToken);
    }
}

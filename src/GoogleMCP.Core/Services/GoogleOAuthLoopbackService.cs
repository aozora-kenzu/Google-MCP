using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using GoogleMCP.Core.Models;
using GoogleMCP.Core.Storage;

namespace GoogleMCP.Core.Services;

// OAuth 2.0 Authorization Code + PKCE (S256) dengan loopback TcpListener murni (zero UAC / zero URL ACL)
public sealed class GoogleOAuthLoopbackService
{
    public const string GoogleAuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    public const string GoogleTokenEndpoint = "https://oauth2.googleapis.com/token";

    private readonly HttpClient _http;
    private readonly AppLogService _log;

    public GoogleOAuthLoopbackService(HttpClient http, AppLogService log)
    {
        _http = http;
        _log = log;
    }

    public static (string Verifier, string Challenge) GeneratePkcePair()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        var verifier = Base64UrlEncode(bytes);
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        var challenge = Base64UrlEncode(hash);
        return (verifier, challenge);
    }

    public static string GenerateState()
        => Base64UrlEncode(RandomNumberGenerator.GetBytes(24));

    public static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string BuildRedirectUri(int port, string? path = AppSettings.DefaultLoopbackPath)
    {
        var safePort = port is >= 1024 and <= 65535 ? port : AppSettings.DefaultLoopbackPort;
        var safePath = NormalizePath(path);
        return $"http://127.0.0.1:{safePort}{safePath}";
    }

    public static string BuildAuthorizationUrl(
        string clientId,
        string redirectUri,
        IEnumerable<string> scopes,
        string codeChallenge,
        string state)
    {
        var scopeString = string.Join(' ', scopes.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));
        var sb = new StringBuilder();
        sb.Append(GoogleAuthorizationEndpoint);
        sb.Append("?response_type=code");
        sb.Append("&access_type=offline");
        sb.Append("&prompt=consent");
        sb.Append("&include_granted_scopes=true");
        sb.Append("&client_id=").Append(Uri.EscapeDataString(clientId.Trim()));
        sb.Append("&redirect_uri=").Append(Uri.EscapeDataString(redirectUri.Trim()));
        sb.Append("&scope=").Append(Uri.EscapeDataString(scopeString));
        sb.Append("&code_challenge=").Append(Uri.EscapeDataString(codeChallenge));
        sb.Append("&code_challenge_method=S256");
        sb.Append("&state=").Append(Uri.EscapeDataString(state));
        return sb.ToString();
    }

    public static bool FixedTimeEquals(string? left, string? right)
    {
        if (left is null || right is null) return false;
        var a = Encoding.UTF8.GetBytes(left);
        var b = Encoding.UTF8.GetBytes(right);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    internal static (string Path, Dictionary<string, string> Query) ParseHttpRequestTarget(string requestLine)
    {
        var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(requestLine))
        {
            return ("/", query);
        }

        var parts = requestLine.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return ("/", query);
        }

        var target = parts[1];
        var qIdx = target.IndexOf('?');
        var pathPart = qIdx >= 0 ? target[..qIdx] : target;
        var queryPart = qIdx >= 0 ? target[(qIdx + 1)..] : string.Empty;

        if (!string.IsNullOrEmpty(queryPart))
        {
            foreach (var pair in queryPart.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var eqIdx = pair.IndexOf('=');
                if (eqIdx < 0)
                {
                    query[Uri.UnescapeDataString(pair.Replace('+', ' '))] = string.Empty;
                }
                else
                {
                    var key = Uri.UnescapeDataString(pair[..eqIdx].Replace('+', ' '));
                    var val = Uri.UnescapeDataString(pair[(eqIdx + 1)..].Replace('+', ' '));
                    query[key] = val;
                }
            }
        }

        return (NormalizePath(pathPart), query);
    }

    public async Task<OAuthTokenExchangeResult> AuthorizeInteractiveAsync(
        string clientId,
        string clientSecret,
        IReadOnlyList<string> scopes,
        int loopbackPort,
        string loopbackPath,
        Action<string>? onBrowserUrlReady = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return Fail("Google OAuth Client ID is required.");
        }

        if (string.IsNullOrWhiteSpace(clientSecret))
        {
            return Fail("Google OAuth Client Secret is required locally to exchange the authorization code with Google.");
        }

        if (scopes.Count == 0)
        {
            return Fail("Select at least one Google Workspace product before connecting.");
        }

        var safePort = loopbackPort is >= 1024 and <= 65535 ? loopbackPort : AppSettings.DefaultLoopbackPort;
        var expectedPath = NormalizePath(loopbackPath);
        var redirectUri = BuildRedirectUri(safePort, expectedPath);
        var (verifier, challenge) = GeneratePkcePair();
        var state = GenerateState();
        var authUrl = BuildAuthorizationUrl(clientId, redirectUri, scopes, challenge, state);

        TcpListener listener;
        try
        {
            listener = new TcpListener(IPAddress.Loopback, safePort);
            listener.Start();
        }
        catch (SocketException ex)
        {
            _log.Error("OAuth", $"Failed to bind loopback port {safePort}", ex);
            return Fail($"Cannot bind local loopback port {safePort}: {ex.Message}. Change the Loopback Port in Settings or close the app using port {safePort}.");
        }

        _log.Info("OAuth", $"Loopback listener started at {redirectUri} (PKCE S256, {scopes.Count} scopes)");

        try
        {
            onBrowserUrlReady?.Invoke(authUrl);
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = authUrl,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                _log.Error("OAuth", "Failed to open system browser", ex);
                return Fail($"Failed to launch browser: {ex.Message}");
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromMinutes(4));

            var callbackResult = await WaitForCallbackAsync(listener, expectedPath, state, timeoutCts.Token).ConfigureAwait(false);
            if (!callbackResult.Success)
            {
                return Fail(callbackResult.ErrorMessage);
            }

            _log.Info("OAuth", "Authorization code received on loopback callback; exchanging token with Google...");
            return await ExchangeCodeForTokensAsync(
                clientId.Trim(),
                clientSecret.Trim(),
                redirectUri,
                callbackResult.Code,
                verifier,
                scopes,
                ct).ConfigureAwait(false);
        }
        finally
        {
            try { listener.Stop(); } catch { }
        }
    }

    internal async Task<OAuthTokenExchangeResult> ExchangeCodeForTokensAsync(
        string clientId,
        string clientSecret,
        string redirectUri,
        string code,
        string codeVerifier,
        IReadOnlyList<string> requestedScopes,
        CancellationToken ct = default)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
            ["client_id"] = clientId,
            ["client_secret"] = clientSecret,
            ["code_verifier"] = codeVerifier
        };

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, GoogleTokenEndpoint)
            {
                Content = new FormUrlEncodedContent(form)
            };

            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

            if (!resp.IsSuccessStatusCode)
            {
                var detail = ExtractGoogleError(body);
                _log.Warn("OAuth", $"Google token exchange failed (HTTP {(int)resp.StatusCode}): {detail}");
                return Fail($"Google token exchange failed (HTTP {(int)resp.StatusCode}): {detail}");
            }

            var root = JsonNode.Parse(body);
            var accessToken = root?["access_token"]?.GetValue<string>() ?? string.Empty;
            var refreshToken = root?["refresh_token"]?.GetValue<string>() ?? string.Empty;
            var expiresIn = root?["expires_in"]?.GetValue<int>() ?? 3600;
            var scopeRaw = root?["scope"]?.GetValue<string>() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                _log.Warn("OAuth", "Google token response did not include refresh_token.");
                return Fail("Google did not return a refresh_token. Revoke previous app access in your Google Account permissions or re-consent, then try Connect Google again.");
            }

            var expiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expiresIn));
            var grantedScopes = string.IsNullOrWhiteSpace(scopeRaw)
                ? [.. requestedScopes]
                : scopeRaw.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            _log.Info("OAuth", $"Token exchange succeeded ({grantedScopes.Count} scopes, expires {expiresAtUtc:yyyy-MM-dd HH:mm:ss} UTC)");
            return new OAuthTokenExchangeResult
            {
                Success = true,
                AccessToken = accessToken,
                RefreshToken = refreshToken,
                ExpiresAtEpochSeconds = expiresAtUtc.ToUnixTimeSeconds(),
                ExpiresAtUtc = expiresAtUtc,
                Scopes = grantedScopes
            };
        }
        catch (Exception ex)
        {
            _log.Error("OAuth", "Google token exchange error", ex);
            return Fail($"Token exchange failed: {ex.Message}");
        }
    }

    private static async Task<(bool Success, string Code, string ErrorMessage)> WaitForCallbackAsync(
        TcpListener listener,
        string expectedPath,
        string expectedState,
        CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                using var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                client.ReceiveTimeout = 5000;
                client.SendTimeout = 5000;

                await using var stream = client.GetStream();
                var requestLine = await ReadRequestLineAsync(stream, ct).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(requestLine))
                {
                    continue;
                }

                var (path, query) = ParseHttpRequestTarget(requestLine);

                if (path.Equals("/favicon.ico", StringComparison.OrdinalIgnoreCase))
                {
                    await WriteHttpResponseAsync(stream, 204, "No Content", "text/plain", string.Empty).ConfigureAwait(false);
                    continue;
                }

                if (!string.Equals(path, expectedPath, StringComparison.OrdinalIgnoreCase))
                {
                    await WriteHttpResponseAsync(stream, 404, "Not Found", "text/plain; charset=utf-8", "Not Found").ConfigureAwait(false);
                    continue;
                }

                query.TryGetValue("code", out var code);
                query.TryGetValue("state", out var returnedState);
                query.TryGetValue("error", out var error);
                query.TryGetValue("error_description", out var errorDesc);

                if (!string.IsNullOrWhiteSpace(error))
                {
                    var safeDetail = string.IsNullOrWhiteSpace(errorDesc) ? error : $"{error}: {errorDesc}";
                    await WriteHttpResponseAsync(stream, 400, "Bad Request", "text/html; charset=utf-8", BuildCallbackHtml(false, safeDetail)).ConfigureAwait(false);
                    return (false, string.Empty, $"Google authorization returned an error: {safeDetail}");
                }

                if (string.IsNullOrWhiteSpace(code) || !FixedTimeEquals(returnedState, expectedState))
                {
                    await WriteHttpResponseAsync(stream, 400, "Bad Request", "text/html; charset=utf-8", BuildCallbackHtml(false, "Invalid OAuth state or missing authorization code.")).ConfigureAwait(false);
                    return (false, string.Empty, "OAuth callback validation failed (state mismatch or missing authorization code).");
                }

                await WriteHttpResponseAsync(stream, 200, "OK", "text/html; charset=utf-8", BuildCallbackHtml(true, "Google authorization succeeded. You can close this tab and return to GoogleMCP.")).ConfigureAwait(false);
                return (true, code, string.Empty);
            }
        }
        catch (OperationCanceledException)
        {
            return (false, string.Empty, "Google OAuth login timed out or was cancelled.");
        }
        catch (ObjectDisposedException)
        {
            return (false, string.Empty, "Google OAuth listener was closed.");
        }
        catch (Exception ex)
        {
            return (false, string.Empty, $"Loopback callback error: {ex.Message}");
        }

        return (false, string.Empty, "Google OAuth login was cancelled.");
    }

    private static async Task<string> ReadRequestLineAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[8192];
        var total = 0;

        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct).ConfigureAwait(false);
            if (read == 0) break;
            total += read;

            var text = Encoding.ASCII.GetString(buffer, 0, total);
            var headerEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            var lineEnd = text.IndexOf("\r\n", StringComparison.Ordinal);
            if (headerEnd >= 0 || lineEnd >= 0)
            {
                return lineEnd >= 0 ? text[..lineEnd] : text;
            }
        }

        return total > 0 ? Encoding.ASCII.GetString(buffer, 0, total).Split('\r', '\n')[0] : string.Empty;
    }

    private static async Task WriteHttpResponseAsync(
        NetworkStream stream,
        int statusCode,
        string reasonPhrase,
        string contentType,
        string body)
    {
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var header = new StringBuilder();
        header.Append($"HTTP/1.1 {statusCode} {reasonPhrase}\r\n");
        header.Append($"Content-Type: {contentType}\r\n");
        header.Append($"Content-Length: {bodyBytes.Length}\r\n");
        header.Append("Cache-Control: no-store\r\n");
        header.Append("Connection: close\r\n\r\n");

        var headerBytes = Encoding.ASCII.GetBytes(header.ToString());
        await stream.WriteAsync(headerBytes, CancellationToken.None).ConfigureAwait(false);
        if (bodyBytes.Length > 0)
        {
            await stream.WriteAsync(bodyBytes, CancellationToken.None).ConfigureAwait(false);
        }
        await stream.FlushAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private static string BuildCallbackHtml(bool ok, string message)
    {
        var accent = ok ? "#3fb950" : "#f85149";
        var title = ok ? "GoogleMCP Connected" : "GoogleMCP Authorization Failed";
        var encoded = WebUtility.HtmlEncode(message);
        return $$"""
        <!doctype html>
        <html lang="en">
        <head>
          <meta charset="utf-8" />
          <title>{{title}}</title>
          <style>
            body { margin:0; font-family:ui-monospace,Consolas,monospace; background:#0d1117; color:#e6edf3; display:flex; align-items:center; justify-content:center; min-height:100vh; }
            .card { background:#161b22; border:1px solid #30363d; border-radius:10px; padding:28px 32px; max-width:520px; box-shadow:0 12px 32px rgba(0,0,0,0.45); }
            h1 { margin:0 0 10px 0; font-size:18px; color:{{accent}}; }
            p { margin:0; font-size:13px; line-height:1.6; color:#8b949e; }
          </style>
        </head>
        <body>
          <div class="card">
            <h1>{{title}}</h1>
            <p>{{encoded}}</p>
          </div>
        </body>
        </html>
        """;
    }

    private static string NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return AppSettings.DefaultLoopbackPath;
        var trimmed = path.Trim();
        if (!trimmed.StartsWith('/')) trimmed = "/" + trimmed;
        return trimmed.Length > 1 ? trimmed.TrimEnd('/') : trimmed;
    }

    private static string ExtractGoogleError(string body)
    {
        try
        {
            var node = JsonNode.Parse(body);
            var err = node?["error"]?.GetValue<string>();
            var desc = node?["error_description"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(err) && !string.IsNullOrWhiteSpace(desc))
            {
                return $"{err} ({desc})";
            }
            if (!string.IsNullOrWhiteSpace(err)) return err;
        }
        catch { }
        return body.Length > 220 ? body[..220] + "..." : body;
    }

    private static OAuthTokenExchangeResult Fail(string error) => new()
    {
        Success = false,
        ErrorMessage = error
    };
}

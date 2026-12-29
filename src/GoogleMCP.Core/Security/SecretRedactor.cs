using System.Text.Json;
using System.Text.RegularExpressions;

namespace GoogleMCP.Core.Security;

// Redaksi otomatis API key GoogleMCP (gmcp_*), token OAuth Google, client_secret, password, dan Bearer header
public sealed partial class SecretRedactor
{
    public const string Replacement = "[REDACTED]";
    private readonly Lock _lock = new();
    private readonly HashSet<string> _registeredSecrets = new(StringComparer.Ordinal);

    private static readonly Regex[] SecretPatterns =
    [
        GoogleMcpApiKeyRegex(),
        GoogleOAuthAccessTokenRegex(),
        GoogleOAuthRefreshTokenRegex(),
        GoogleClientSecretRegex(),
        JwtRegex(),
        BearerHeaderRegex(),
        BareBearerRegex(),
        SecretJsonOrQueryParamRegex()
    ];

    public static bool IsValidApiKeyFormat(string? apiKey)
        => !string.IsNullOrWhiteSpace(apiKey) && StrictGoogleMcpApiKeyRegex().IsMatch(apiKey.Trim());

    public void RegisterSecret(string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret) || secret.Trim().Length < 8)
        {
            return;
        }

        lock (_lock)
        {
            AddSecretVariants(_registeredSecrets, secret);
        }
    }

    public void ReplaceRegistered(IEnumerable<string> secrets)
    {
        var next = new HashSet<string>(StringComparer.Ordinal);
        if (secrets is not null)
        {
            foreach (var secret in secrets)
            {
                AddSecretVariants(next, secret);
            }
        }

        lock (_lock)
        {
            _registeredSecrets.Clear();
            foreach (var item in next)
            {
                _registeredSecrets.Add(item);
            }
        }
    }

    public void ClearRegistered()
    {
        lock (_lock)
        {
            _registeredSecrets.Clear();
        }
    }

    public string Redact(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var result = input;

        string[] snapshot;
        lock (_lock)
        {
            snapshot = _registeredSecrets.Count == 0
                ? []
                : [.. _registeredSecrets.OrderByDescending(s => s.Length)];
        }

        foreach (var secret in snapshot)
        {
            if (result.Contains(secret, StringComparison.Ordinal))
            {
                result = result.Replace(secret, Replacement, StringComparison.Ordinal);
            }
        }

        foreach (var regex in SecretPatterns)
        {
            result = regex.Replace(result, static match =>
            {
                var secretGroup = match.Groups["secret"];
                if (secretGroup.Success)
                {
                    var relIndex = secretGroup.Index - match.Index;
                    return string.Concat(
                        match.Value.AsSpan(0, relIndex),
                        Replacement,
                        match.Value.AsSpan(relIndex + secretGroup.Length));
                }

                return Replacement;
            });
        }

        return result;
    }

    private static void AddSecretVariants(HashSet<string> target, string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret)) return;
        var trimmed = secret.Trim();
        if (trimmed.Length < 8) return;

        target.Add(trimmed);

        var urlEncoded = Uri.EscapeDataString(trimmed);
        if (urlEncoded.Length >= 8 && !string.Equals(urlEncoded, trimmed, StringComparison.Ordinal))
        {
            target.Add(urlEncoded);
        }

        var jsonEncoded = JsonEncodedText.Encode(trimmed).ToString();
        if (jsonEncoded.Length >= 8 && !string.Equals(jsonEncoded, trimmed, StringComparison.Ordinal))
        {
            target.Add(jsonEncoded);
        }
    }

    // Format resmi API key server: gmcp_ + tepat 43 karakter base64url (total 48 karakter)
    [GeneratedRegex(@"^gmcp_[A-Za-z0-9_-]{43}$", RegexOptions.CultureInvariant)]
    private static partial Regex StrictGoogleMcpApiKeyRegex();

    [GeneratedRegex(@"(?<![A-Za-z0-9_-])gmcp_[A-Za-z0-9_-]{32,64}(?![A-Za-z0-9_-])", RegexOptions.CultureInvariant)]
    private static partial Regex GoogleMcpApiKeyRegex();

    [GeneratedRegex(@"(?<![A-Za-z0-9\-_])ya29\.[A-Za-z0-9\-_.]{20,}", RegexOptions.CultureInvariant)]
    private static partial Regex GoogleOAuthAccessTokenRegex();

    [GeneratedRegex(@"(?<![A-Za-z0-9\-_])1//[A-Za-z0-9\-_.]{20,}", RegexOptions.CultureInvariant)]
    private static partial Regex GoogleOAuthRefreshTokenRegex();

    [GeneratedRegex(@"(?<![A-Za-z0-9\-_])GOCSPX-[A-Za-z0-9\-_]{16,}", RegexOptions.CultureInvariant)]
    private static partial Regex GoogleClientSecretRegex();

    [GeneratedRegex(@"(?<![A-Za-z0-9\-_])eyJ[A-Za-z0-9\-_]{10,}\.eyJ[A-Za-z0-9\-_]{10,}\.[A-Za-z0-9\-_]{10,}", RegexOptions.CultureInvariant)]
    private static partial Regex JwtRegex();

    [GeneratedRegex(@"(?i)(Authorization\s*:\s*Bearer\s+)(?<secret>[^\s""',;}\[\]\r\n]{12,})")]
    private static partial Regex BearerHeaderRegex();

    [GeneratedRegex(@"(?i)(\bBearer\s+)(?<secret>[^\s""',;}\[\]\r\n]{12,})")]
    private static partial Regex BareBearerRegex();

    [GeneratedRegex(@"(?i)([""']?(?:access_token|refresh_token|client_secret|api_key|password|code_verifier)[""']?\s*[:=]\s*[""']?)(?<secret>[^\s""'&,;}\[\]\r\n]{6,})")]
    private static partial Regex SecretJsonOrQueryParamRegex();
}

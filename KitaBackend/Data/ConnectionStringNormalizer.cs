using Npgsql;

namespace KitaBackend.Data;

/// <summary>
/// Accepts either an Npgsql keyword connection string (<c>Host=...;...</c>) or a
/// <c>postgresql://</c> URI — the format Supabase and most managed Postgres hosts show —
/// and returns the keyword form Npgsql requires. Managed hosts need TLS, so a URI without
/// an explicit <c>sslmode</c> is upgraded to <c>SSL Mode=Require</c>. Keyword strings are
/// returned unchanged, so advanced settings (e.g. a custom <c>SSL Mode</c>) still work.
/// </summary>
public static class ConnectionStringNormalizer
{
    public static string Normalize(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return connectionString;
        }

        var candidate = connectionString.Trim();

        // Only translate URIs; a keyword string (Host=...) passes through untouched.
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
            (!uri.Scheme.Equals("postgres", StringComparison.OrdinalIgnoreCase) &&
             !uri.Scheme.Equals("postgresql", StringComparison.OrdinalIgnoreCase)))
        {
            return candidate;
        }

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            // Uri.Port is -1 for the postgres scheme when no port is given.
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
        };

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            // user[:password]; the password is percent-encoded by the provider.
            var parts = uri.UserInfo.Split(':', 2);
            builder.Username = Uri.UnescapeDataString(parts[0]);
            if (parts.Length > 1)
            {
                builder.Password = Uri.UnescapeDataString(parts[1]);
            }
        }

        builder.SslMode = ResolveSslMode(uri.Query);
        return builder.ConnectionString;
    }

    private static SslMode ResolveSslMode(string query)
    {
        var sslMode = GetQueryValue(query, "sslmode");
        return sslMode?.Trim().ToLowerInvariant() switch
        {
            "disable" => SslMode.Disable,
            "allow" => SslMode.Allow,
            "prefer" => SslMode.Prefer,
            "verify-ca" => SslMode.VerifyCA,
            "verify-full" => SslMode.VerifyFull,
            // Supabase and other managed Postgres require TLS by default.
            _ => SslMode.Require,
        };
    }

    private static string? GetQueryValue(string query, string key)
    {
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            var name = separator < 0 ? pair : pair[..separator];
            var value = separator < 0 ? string.Empty : pair[(separator + 1)..];
            if (name.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(value.Replace('+', ' '));
            }
        }

        return null;
    }
}
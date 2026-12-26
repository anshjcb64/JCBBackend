using AshPro.Api.Options;
using Npgsql;

namespace AshPro.Api.Infrastructure
{
    /// <summary>
    /// Builds the Npgsql connection string from configuration. Accepts either the Npgsql
    /// "Host=...;Username=..." form or the "postgresql://user:pass@host:port/db" URI that Supabase
    /// shows by default. A separately supplied password (Database__Password) wins over any password
    /// in the string. Error messages never echo the configured value, because it may contain a password.
    /// </summary>
    public static class DatabaseConnection
    {
        public static string Build(string configured, string? password, bool requirePassword)
        {
            var builder = Parse(configured.Trim());

            if (!string.IsNullOrEmpty(password))
            {
                builder.Password = password;
            }
            if (requirePassword && (string.IsNullOrEmpty(builder.Password) || builder.Password.StartsWith('[')))
            {
                throw new InvalidOperationException(
                    $"The database password is missing. Set the {DatabaseOptions.PasswordEnvironmentVariable} environment variable.");
            }
            if (string.IsNullOrEmpty(builder.SearchPath))
            {
                builder.SearchPath = DatabaseOptions.SearchPath; // the schema lives in "ashpro", extensions in "extensions"
            }
            return builder.ConnectionString;
        }

        private static NpgsqlConnectionStringBuilder Parse(string value)
        {
            try
            {
                return value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
                    || value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)
                    ? FromUri(value)
                    : new NpgsqlConnectionStringBuilder(value);
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException)
            {
                throw new InvalidOperationException(
                    "ConnectionStrings:Supabase is not a valid connection string. Use 'Host=...;Port=5432;Database=postgres;Username=...;SSL Mode=Require' " +
                    "or the 'postgresql://user@host:5432/postgres' URI. If the ConnectionStrings__Supabase environment variable is set, it overrides appsettings.Production.json.",
                    ex);
            }
        }

        /// <summary>
        /// Parses postgresql://user:password@host:port/database?sslmode=... by hand instead of System.Uri,
        /// because pasted passwords often contain unencoded '@', ':', '/', '#' or '?' that System.Uri rejects.
        /// The host part is everything after the LAST '@'; the password is everything after the first ':' of
        /// the user part. Percent-encoded passwords are decoded as well.
        /// </summary>
        private static NpgsqlConnectionStringBuilder FromUri(string value)
        {
            var rest = value[(value.IndexOf("://", StringComparison.Ordinal) + 3)..];
            var at = rest.LastIndexOf('@');
            if (at <= 0)
            {
                throw new FormatException("The URI has no user part (user@host).");
            }
            var userInfo = rest[..at];
            var location = rest[(at + 1)..];

            var query = string.Empty;
            var queryStart = location.IndexOf('?');
            if (queryStart >= 0)
            {
                query = location[(queryStart + 1)..];
                location = location[..queryStart];
            }
            var database = string.Empty;
            var slash = location.IndexOf('/');
            if (slash >= 0)
            {
                database = Uri.UnescapeDataString(location[(slash + 1)..]);
                location = location[..slash];
            }
            var host = location;
            var port = 5432;
            var colon = location.LastIndexOf(':');
            if (colon >= 0 && !location.EndsWith(']'))
            {
                host = location[..colon];
                if (!int.TryParse(location[(colon + 1)..], out port) || port is <= 0 or > 65535)
                {
                    throw new FormatException("The URI port is not a number.");
                }
            }
            if (string.IsNullOrWhiteSpace(host))
            {
                throw new FormatException("The URI has no host.");
            }

            var separator = userInfo.IndexOf(':');
            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = host.Trim('[', ']'),
                Port = port,
                Database = database.Length > 0 ? database : "postgres",
                Username = Uri.UnescapeDataString(separator >= 0 ? userInfo[..separator] : userInfo),
            };
            if (separator >= 0)
            {
                builder.Password = Uri.UnescapeDataString(userInfo[(separator + 1)..]);
            }

            var sslMode = QueryValue(query, "sslmode");
            builder.SslMode = sslMode is not null && Enum.TryParse<SslMode>(sslMode.Replace("-", ""), true, out var mode)
                ? mode
                : IsLocal(builder.Host) ? SslMode.Prefer : SslMode.Require;
            return builder;
        }

        private static string? QueryValue(string query, string key) =>
            query.Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(pair => pair.Split('=', 2))
                .Where(pair => pair.Length == 2 && pair[0].Equals(key, StringComparison.OrdinalIgnoreCase))
                .Select(pair => Uri.UnescapeDataString(pair[1]))
                .FirstOrDefault();

        private static bool IsLocal(string? host) =>
            host is "localhost" or "127.0.0.1" or "::1";
    }
}

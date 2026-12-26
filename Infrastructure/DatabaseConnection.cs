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
            catch (Exception ex) when (ex is ArgumentException or UriFormatException or FormatException)
            {
                throw new InvalidOperationException(
                    "ConnectionStrings:Supabase is not a valid connection string. Use 'Host=...;Port=5432;Database=postgres;Username=...;SSL Mode=Require' " +
                    "or the 'postgresql://user@host:5432/postgres' URI. If the ConnectionStrings__Supabase environment variable is set, it overrides appsettings.Production.json.",
                    ex);
            }
        }

        private static NpgsqlConnectionStringBuilder FromUri(string value)
        {
            var uri = new Uri(value);
            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = uri.Host,
                Port = uri.IsDefaultPort || uri.Port <= 0 ? 5432 : uri.Port,
                Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')) is { Length: > 0 } db ? db : "postgres",
            };

            var userInfo = uri.UserInfo.Split(':', 2);
            builder.Username = Uri.UnescapeDataString(userInfo[0]);
            if (userInfo.Length == 2)
            {
                builder.Password = Uri.UnescapeDataString(userInfo[1]);
            }

            var sslMode = QueryValue(uri, "sslmode");
            builder.SslMode = sslMode is not null && Enum.TryParse<SslMode>(sslMode.Replace("-", ""), true, out var mode)
                ? mode
                : IsLocal(builder.Host) ? SslMode.Prefer : SslMode.Require;
            return builder;
        }

        private static string? QueryValue(Uri uri, string key) =>
            uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(pair => pair.Split('=', 2))
                .Where(pair => pair.Length == 2 && pair[0].Equals(key, StringComparison.OrdinalIgnoreCase))
                .Select(pair => Uri.UnescapeDataString(pair[1]))
                .FirstOrDefault();

        private static bool IsLocal(string? host) =>
            host is "localhost" or "127.0.0.1" or "::1";
    }
}

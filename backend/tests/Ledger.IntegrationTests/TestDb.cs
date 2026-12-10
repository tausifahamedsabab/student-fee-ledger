using System.Runtime.CompilerServices;
using Npgsql;

namespace Ledger.IntegrationTests;

/// <summary>
/// Per-run disposable test database (F1 follow-up): the first access
/// creates a uniquely named database from the server/credentials in
/// `LEDGER_TEST_CONNECTION_STRING` (its Database value is only used as a
/// name prefix — it does not need to exist), and the database is dropped
/// when the test process exits. Test data from earlier runs therefore can
/// never leak into (or exhaust) a later run — in particular the 3-digit
/// branch-code space. When the variable is unset, returns null and the
/// suites no-op exactly as before. Only ever drops the database it created
/// for this run; application databases are never touched.
/// </summary>
internal static class TestDb
{
    private static readonly Lazy<string?> Connection = new(CreateConnectionString);
    private static string? _createdDatabase;
    private static string? _adminConnectionString;

    public static string? ConnectionString => Connection.Value;

    internal static void RegisterCleanup()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Cleanup();
    }

    private static string? CreateConnectionString()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("LEDGER_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(baseConnectionString))
        {
            return null;
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(baseConnectionString);
            var prefix = Sanitize(builder.Database ?? "student_fee_ledger_test");
            if (prefix.Length > 40)
            {
                prefix = prefix[..40];
            }

            var databaseName = $"{prefix}_r{Guid.NewGuid():N}"[..60].Replace('-', '_');
            // Guid "N" format is already hex; keep the name identifier-safe.
            databaseName = Sanitize(databaseName);

            var adminBuilder = new NpgsqlConnectionStringBuilder(baseConnectionString) { Database = "postgres" };
            _adminConnectionString = adminBuilder.ConnectionString;
            using (var connection = new NpgsqlConnection(_adminConnectionString))
            {
                connection.Open();
                using var command = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", connection);
                command.ExecuteNonQuery();
            }

            _createdDatabase = databaseName;
            builder.Database = databaseName;
            return builder.ConnectionString;
        }
        catch (Exception)
        {
            // Fall back to the configured database as-is (previous behavior).
            _createdDatabase = null;
            return baseConnectionString;
        }
    }

    private static string Sanitize(string value)
        => new(value.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_').ToArray());

    private static void Cleanup()
    {
        if (_createdDatabase is null || _adminConnectionString is null)
        {
            return;
        }

        try
        {
            using var connection = new NpgsqlConnection(_adminConnectionString);
            connection.Open();
            using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_createdDatabase}\" WITH (FORCE)", connection);
            command.ExecuteNonQuery();
        }
        catch
        {
            // Best effort: a leaked test-owned database is harmless and
            // identifiable by its `_r<guid>` suffix.
        }
    }
}

internal static partial class TestDatabaseInitializer
{
    [ModuleInitializer]
    internal static void RegisterCleanup() => TestDb.RegisterCleanup();
}
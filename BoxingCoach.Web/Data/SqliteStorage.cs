using Microsoft.Data.Sqlite;

namespace BoxingCoach.Web.Data;

/// <summary>Validates the SQLite location and prepares its parent directory.</summary>
public static class SqliteStorage
{
    public static string Prepare(string connectionString, string? databasePath, bool isRailway, string? volumeMountPath)
    {
        var connection = new SqliteConnectionStringBuilder(connectionString);
        if (databasePath is not null)
        {
            if (string.IsNullOrWhiteSpace(databasePath) || !Path.IsPathFullyQualified(databasePath) ||
                connection.Mode == SqliteOpenMode.Memory)
            {
                throw new InvalidOperationException("SQLITE_DB_PATH must be an absolute file path and cannot use SQLite memory mode.");
            }
            connection.DataSource = databasePath;
        }

        if (isRailway)
        {
            // Never silently create a fresh database on the container filesystem.
            if (volumeMountPath != "/data" || databasePath != "/data/app.db" ||
                connection.Mode == SqliteOpenMode.Memory || !Directory.Exists("/data"))
            {
                throw new InvalidOperationException(
                    "Railway requires a volume mounted at /data and SQLITE_DB_PATH=/data/app.db.");
            }
        }

        if (connection.Mode == SqliteOpenMode.Memory || connection.DataSource == ":memory:")
        {
            return connection.ToString();
        }

        if (string.IsNullOrWhiteSpace(connection.DataSource))
        {
            throw new InvalidOperationException("The SQLite connection string must specify a database file.");
        }

        var parent = Path.GetDirectoryName(Path.GetFullPath(connection.DataSource))
            ?? throw new InvalidOperationException("The SQLite database path has no parent directory.");
        Directory.CreateDirectory(parent);
        return connection.ToString();
    }
}

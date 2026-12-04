using BoxingCoach.Web.Data;
using BoxingCoach.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Moq;

namespace BoxingCoach.Web.Tests;

[TestClass]
public class SqliteStorageTests
{
    [TestMethod]
    public async Task Prepare_CreatesConfiguredDirectoryAndPreservesExistingData()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"cornerwork-storage-{Guid.NewGuid():N}");
        var database = Path.Combine(directory, "nested", "app.db");
        const string originalConnection = "Data Source=existing.db;Cache=Shared;Pooling=False";
        try
        {
            var connectionString = SqliteStorage.Prepare(originalConnection, database, false, null);
            Assert.AreEqual(SqliteCacheMode.Shared, new SqliteConnectionStringBuilder(connectionString).Cache);
            await using (var connection = new SqliteConnection(connectionString))
            {
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText = "CREATE TABLE records (value TEXT NOT NULL); INSERT INTO records VALUES ('preserved');";
                await command.ExecuteNonQueryAsync();
            }

            connectionString = SqliteStorage.Prepare(originalConnection, database, false, null);
            await using var reopened = new SqliteConnection(connectionString);
            await reopened.OpenAsync();
            await using var query = reopened.CreateCommand();
            query.CommandText = "SELECT value FROM records";
            Assert.AreEqual("preserved", await query.ExecuteScalarAsync());

            var backupDirectory = Path.Combine(directory, "backups");
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = connectionString,
                    ["DatabaseBackups:Directory"] = backupDirectory
                }).Build();
            var environment = new Mock<IWebHostEnvironment>();
            environment.SetupGet(host => host.ContentRootPath).Returns(directory);
            using var backupService = new DatabaseBackupService(configuration, environment.Object);
            var backup = await backupService.CreateBackupAsync();
            await using var backupConnection = new SqliteConnection(
                new SqliteConnectionStringBuilder { DataSource = Path.Combine(backupDirectory, backup.FileName), Pooling = false }.ToString());
            await backupConnection.OpenAsync();
            await using var backupQuery = backupConnection.CreateCommand();
            backupQuery.CommandText = "SELECT value FROM records";
            Assert.AreEqual("preserved", await backupQuery.ExecuteScalarAsync());
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [TestMethod]
    public void Prepare_RailwayRejectsMissingVolumeOrIncorrectDatabase()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            SqliteStorage.Prepare("Data Source=boxing-coach.db", null, true, null));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            SqliteStorage.Prepare("Data Source=boxing-coach.db", null, true, "/data"));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            SqliteStorage.Prepare("Data Source=:memory:", null, true, "/data"));
    }

    [TestMethod]
    public void Prepare_PreservesLocalDefaultAndRejectsInvalidOverride()
    {
        var result = SqliteStorage.Prepare("Data Source=boxing-coach.db;Cache=Shared", null, false, null);
        Assert.AreEqual("boxing-coach.db", new SqliteConnectionStringBuilder(result).DataSource);
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            SqliteStorage.Prepare(result, "relative.db", false, null));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            SqliteStorage.Prepare(result, "", false, null));
    }
}

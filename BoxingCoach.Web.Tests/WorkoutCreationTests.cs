using System.ComponentModel.DataAnnotations;
using BoxingCoach.Web.Data;
using BoxingCoach.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BoxingCoach.Web.Tests;

[TestClass]
public class WorkoutCreationTests
{
    [TestMethod]
    public async Task CreateAsync_SavesSharedExercisesInOrderAndCanBeLogged()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using (var db = new ApplicationDbContext(options)) await db.Database.EnsureCreatedAsync();
        var service = new CommunityWorkoutService(new TestFactory(options));
        var plan = ValidPlan();
        plan.BoxerStyle = "Muhammad Ali";
        plan.Exercises.Add(new WorkoutExercise { Name = " Bag ", Rounds = 2, SecondsPerRound = 90 });

        await service.CreateAsync(plan);

        await using var verify = new ApplicationDbContext(options);
        var saved = await verify.WorkoutPlans.Include(item => item.Exercises).SingleAsync();
        Assert.IsTrue(saved.IsCommunityCreated);
        Assert.IsNull(saved.BoxerStyle);
        Assert.AreEqual("My workout", saved.Name);
        CollectionAssert.AreEqual(new[] { "Jab", "Bag" },
            saved.Exercises.OrderBy(item => item.Sequence).Select(item => item.Name).ToArray());
        verify.WorkoutSessions.Add(new WorkoutSession
        {
            UserId = "another-user", WorkoutPlanId = saved.Id, DurationMinutes = 30,
            Effort = 5, Rating = 3, CompletedAtUtc = DateTime.UtcNow
        });
        await verify.SaveChangesAsync();
        Assert.AreEqual(saved.Id, (await verify.WorkoutSessions.SingleAsync()).WorkoutPlanId);
        var recommendations = await new CoachRecommendationService(new TestFactory(options))
            .GetRecommendationsAsync(new AthleteProfile());
        Assert.IsEmpty(recommendations);
    }

    [TestMethod]
    public async Task CreateAsync_RejectsInvalidOrExcessiveExercises()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using (var db = new ApplicationDbContext(options)) await db.Database.EnsureCreatedAsync();
        var service = new CommunityWorkoutService(new TestFactory(options));

        var invalid = ValidPlan();
        invalid.Exercises.First().SecondsPerRound = 0;
        await Assert.ThrowsExactlyAsync<ValidationException>(() => service.CreateAsync(invalid));
        invalid = ValidPlan();
        invalid.Exercises.Clear();
        await Assert.ThrowsExactlyAsync<ValidationException>(() => service.CreateAsync(invalid));
        invalid = ValidPlan();
        for (var i = 0; i < 12; i++)
            invalid.Exercises.Add(new WorkoutExercise { Name = "Drill", Rounds = 1, SecondsPerRound = 30 });
        await Assert.ThrowsExactlyAsync<ValidationException>(() => service.CreateAsync(invalid));
        invalid = ValidPlan();
        invalid.Focus = "Unknown";
        await Assert.ThrowsExactlyAsync<ValidationException>(() => service.CreateAsync(invalid));
        await using var verify = new ApplicationDbContext(options);
        Assert.AreEqual(0, await verify.WorkoutPlans.CountAsync());
    }

    [TestMethod]
    public async Task MigrationAndSeeding_PreserveExistingPlanAndHistory_AndAreIdempotent()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            // The test project resolves EF Core 10.0.14 with the app's 10.0.9 SQLite provider.
            .ConfigureWarnings(warnings => warnings.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;
        await using var db = new ApplicationDbContext(options);
        await db.GetService<IMigrator>().MigrateAsync("20260910200131_AddBoxingTraining");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO WorkoutPlans (Id, Name, Focus, Description, DurationMinutes, Difficulty)
            VALUES (42, 'Existing plan', 'Technique', '', 30, 2);
            INSERT INTO WorkoutSessions (UserId, WorkoutPlanId, CompletedAtUtc, DurationMinutes, Effort, Rating, Notes)
            VALUES ('existing-user', 42, '2026-01-01', 30, 5, 3, '');
            """);

        await db.Database.MigrateAsync();
        await SeedData.SeedBoxerStylesAsync(db);
        await SeedData.SeedBoxerStylesAsync(db);
        db.ChangeTracker.Clear();

        Assert.AreEqual("Existing plan", (await db.WorkoutPlans.SingleAsync(plan => plan.Id == 42)).Name);
        var oldSession = await db.WorkoutSessions.SingleAsync();
        Assert.AreEqual(42, oldSession.WorkoutPlanId);
        Assert.AreEqual(5, oldSession.Effort);
        Assert.AreEqual(3, oldSession.Rating);
        Assert.IsNull(oldSession.CompletedRounds);
        var inspired = await db.WorkoutPlans.Where(plan => plan.BoxerStyle != null).Include(plan => plan.Exercises).ToListAsync();
        Assert.HasCount(6, inspired);
        Assert.AreEqual(6, inspired.Select(plan => plan.BoxerStyle).Distinct().Count());
        Assert.IsTrue(inspired.All(plan => plan.Exercises.Count > 0));
    }

    private static WorkoutPlan ValidPlan() => new()
    {
        Name = " My workout ", Focus = "Technique", DurationMinutes = 30, Difficulty = 2,
        Exercises = [new WorkoutExercise { Name = "Jab", Rounds = 3, SecondsPerRound = 120 }]
    };

    private sealed class TestFactory(DbContextOptions<ApplicationDbContext> options)
        : IDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext() => new(options);
    }
}

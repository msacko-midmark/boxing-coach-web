using BoxingCoach.Web.Data;
using BoxingCoach.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BoxingCoach.Web.Tests;

[TestClass]
public class WeeklyPlanTests
{
    [TestMethod]
    public async Task Schedule_PersistsMovesSkipsAndSeparatesUsersAndWeeks()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using (var db = new ApplicationDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();
            db.AthleteProfiles.Add(new AthleteProfile { UserId = "one", TrainingDaysPerWeek = 3 });
            db.WorkoutPlans.AddRange(new[] { "Technique", "Conditioning", "Recovery" }
                .Select(focus => new WorkoutPlan { Name = focus, Focus = focus, Difficulty = 1, DurationMinutes = 45 }));
            await db.SaveChangesAsync();
        }
        var service = new WeeklyPlanService(new TestFactory(options));
        var week = new DateOnly(2026, 12, 7);
        var plan = await service.GetOrCreateAsync("one", week);
        Assert.HasCount(3, plan);
        CollectionAssert.AreEqual(new[] { "Technique", "Conditioning", "Recovery" },
            plan.Select(item => item.WorkoutPlan.Focus).ToArray());
        var first = plan[0];
        var second = plan[1];
        await service.MoveAsync("one", week, first.Id, second.DayOffset);
        await service.SetSkippedAsync("one", week, first.Id, true);
        var saved = await service.GetOrCreateAsync("one", week);
        Assert.AreEqual(second.DayOffset, saved.Single(item => item.Id == first.Id).DayOffset);
        Assert.AreEqual(first.DayOffset, saved.Single(item => item.Id == second.Id).DayOffset);
        Assert.IsTrue(saved.Single(item => item.Id == first.Id).Skipped);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.SetSkippedAsync("other", week, first.Id, false));
        Assert.HasCount(3, await service.GetOrCreateAsync("other", week));
        Assert.IsFalse((await service.GetOrCreateAsync("one", week.AddDays(7))).Any(item => item.Skipped));
    }

    [TestMethod]
    public async Task MissingFocus_DoesNotMislabelAnotherWorkout()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using (var db = new ApplicationDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();
            db.WorkoutPlans.Add(new WorkoutPlan { Name = "Only technique", Focus = "Technique", Difficulty = 1, DurationMinutes = 45 });
            await db.SaveChangesAsync();
        }
        var result = await new WeeklyPlanService(new TestFactory(options)).GetOrCreateAsync("one", new DateOnly(2026, 12, 7));
        Assert.HasCount(1, result);
        Assert.AreEqual("Technique", result[0].WorkoutPlan.Focus);
    }

    private sealed class TestFactory(DbContextOptions<ApplicationDbContext> options) : IDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext() => new(options);
    }
}

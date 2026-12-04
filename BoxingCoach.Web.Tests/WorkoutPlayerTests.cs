using System.Security.Claims;
using BoxingCoach.Web.Components.Pages;
using BoxingCoach.Web.Data;
using Bunit;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace BoxingCoach.Web.Tests;

[TestClass]
public class WorkoutPlayerTests
{
    [TestMethod]
    public async Task Completion_RetryIsIdempotentAndDoesNotInventFeedback()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using (var db = new ApplicationDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();
            db.WorkoutPlans.Add(new WorkoutPlan
            {
                Id = 1, Name = "Plan", Focus = "Technique", DurationMinutes = 30, Difficulty = 1,
                Exercises = [new WorkoutExercise { Name = "Jab", Rounds = 2, SecondsPerRound = 30 }]
            });
            await db.SaveChangesAsync();
        }
        var user = new ApplicationUser { Id = "user" };
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id)], "test"));
        var auth = new Mock<AuthenticationStateProvider>();
        auth.Setup(item => item.GetAuthenticationStateAsync()).ReturnsAsync(new AuthenticationState(principal));
        var users = new Mock<UserManager<ApplicationUser>>(Mock.Of<IUserStore<ApplicationUser>>(), null!, null!, null!, null!, null!, null!, null!, null!);
        users.Setup(item => item.GetUserAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync(user);
        using var context = new BunitContext();
        context.Services.AddSingleton<IDbContextFactory<ApplicationDbContext>>(new TestFactory(options));
        context.Services.AddSingleton(auth.Object);
        context.Services.AddSingleton(users.Object);
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var component = context.Render<WorkoutPlayer>(parameters => parameters.Add(item => item.PlanId, 1));
        var id = Guid.NewGuid().ToString();

        await component.Instance.SaveCompletedAsync(id, 1, 31);
        await component.Instance.SaveCompletedAsync(id, 1, 31);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => component.Instance.SaveCompletedAsync(Guid.NewGuid().ToString(), 3, 30));

        await using var verify = new ApplicationDbContext(options);
        var session = await verify.WorkoutSessions.SingleAsync();
        Assert.AreEqual(1, session.DurationMinutes);
        Assert.AreEqual(1, session.CompletedRounds);
        Assert.IsNull(session.Effort);
        Assert.IsNull(session.Rating);
    }

    private sealed class TestFactory(DbContextOptions<ApplicationDbContext> options) : IDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext() => new(options);
    }
}

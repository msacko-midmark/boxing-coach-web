using BoxingCoach.Web.Components.Pages;
using BoxingCoach.Web.Data;
using BoxingCoach.Web.Services;
using Bunit;
using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace BoxingCoach.Web.Tests;

[TestClass]
public class CreateWorkoutComponentTests
{
    [TestMethod]
    public async Task CreateForm_AddsExercisesAndSavesSharedWorkout()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using (var db = new ApplicationDbContext(options)) await db.Database.EnsureCreatedAsync();
        using var context = new BunitContext();
        context.Services.AddSingleton<IDbContextFactory<ApplicationDbContext>>(new TestFactory(options));
        context.Services.AddScoped<CommunityWorkoutService>();
        var component = context.Render<CreateWorkout>();

        component.Find("#name").Change("Shared workout");
        component.Find("fieldset input").Change("First drill");
        component.FindAll("button").Single(button => button.TextContent.Contains("Add exercise")).Click();
        component.FindAll("fieldset")[1].QuerySelector("input")!.Change("Second drill");
        component.Find("form").Submit();

        await using var verify = new ApplicationDbContext(options);
        var plan = await verify.WorkoutPlans.Include(item => item.Exercises).SingleAsync();
        Assert.IsTrue(plan.IsCommunityCreated);
        CollectionAssert.AreEqual(new[] { "First drill", "Second drill" },
            plan.Exercises.OrderBy(item => item.Sequence).Select(item => item.Name).ToArray());
    }

    [TestMethod]
    public async Task WorkoutList_FiltersByBoxerStyleAndFocus()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using (var db = new ApplicationDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();
            await SeedData.SeedBoxerStylesAsync(db);
        }
        var factory = new TestFactory(options);
        var user = new ApplicationUser { Id = "user" };
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id)], "test"));
        var auth = new Mock<AuthenticationStateProvider>();
        auth.Setup(item => item.GetAuthenticationStateAsync()).ReturnsAsync(new AuthenticationState(principal));
        var store = new Mock<IUserStore<ApplicationUser>>();
        var users = new Mock<UserManager<ApplicationUser>>(store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
        users.Setup(item => item.GetUserAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync(user);
        using var context = new BunitContext();
        context.Services.AddSingleton<IDbContextFactory<ApplicationDbContext>>(factory);
        context.Services.AddSingleton(auth.Object);
        context.Services.AddSingleton(users.Object);
        context.Services.AddScoped<CoachRecommendationService>();

        var component = context.Render<Workouts>();
        component.Find("#boxer-style").Change("Mike Tyson");
        StringAssert.Contains(component.Markup, "Compact Pressure");
        Assert.IsEmpty(component.FindAll("article").Where(article => article.TextContent.Contains("Float and Jab")));
        component.FindAll("button").Single(button => button.TextContent == "Technique").Click();
        StringAssert.Contains(component.Markup, "No workouts match these filters.");
    }

    private sealed class TestFactory(DbContextOptions<ApplicationDbContext> options)
        : IDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext() => new(options);
    }
}

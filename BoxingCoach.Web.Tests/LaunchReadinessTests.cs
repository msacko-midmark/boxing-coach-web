using System.Security.Claims;
using BoxingCoach.Web.Data;
using BoxingCoach.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace BoxingCoach.Web.Tests;

[TestClass]
public class LaunchReadinessTests
{
    [TestMethod]
    public async Task ExportAndDelete_OnlyIncludeAndRemoveTheSpecifiedUsersData()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var provider = CreateProvider(connection);
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var first = new ApplicationUser { Id = "first", UserName = "first" };
        var second = new ApplicationUser { Id = "second", UserName = "second" };
        Assert.IsTrue((await users.CreateAsync(first)).Succeeded);
        Assert.IsTrue((await users.CreateAsync(second)).Succeeded);
        var plan = new WorkoutPlan { Name = "Session", Focus = "Technique", DurationMinutes = 30, Difficulty = 1 };
        db.WorkoutPlans.Add(plan);
        db.AthleteProfiles.AddRange(new AthleteProfile { UserId = first.Id }, new AthleteProfile { UserId = second.Id });
        db.WorkoutSessions.AddRange(
            new WorkoutSession { UserId = first.Id, WorkoutPlan = plan, Notes = "first notes", DurationMinutes = 25 },
            new WorkoutSession { UserId = second.Id, WorkoutPlan = plan, Notes = "second notes", DurationMinutes = 30 });
        db.WeeklyWorkouts.AddRange(
            new WeeklyWorkout { UserId = first.Id, WorkoutPlan = plan, WeekStart = new DateOnly(2026, 12, 7), DayOffset = 0 },
            new WeeklyWorkout { UserId = second.Id, WorkoutPlan = plan, WeekStart = new DateOnly(2026, 12, 7), DayOffset = 0 });
        await db.SaveChangesAsync();

        var service = scope.ServiceProvider.GetRequiredService<PersonalDataService>();
        var export = await service.ExportAsync(first.Id);
        Assert.IsNotNull(export.Profile);
        Assert.HasCount(1, export.Sessions);
        Assert.HasCount(1, export.WeeklyWorkouts);
        Assert.AreEqual("first notes", export.Sessions[0].Notes);
        Assert.IsTrue((await service.DeleteAsync(first)).Succeeded);

        await using var verification = provider.GetRequiredService<IDbContextFactory<ApplicationDbContext>>().CreateDbContext();
        Assert.IsFalse(await verification.Users.AnyAsync(user => user.Id == first.Id));
        Assert.IsFalse(await verification.AthleteProfiles.AnyAsync(profile => profile.UserId == first.Id));
        Assert.IsFalse(await verification.WorkoutSessions.AnyAsync(session => session.UserId == first.Id));
        Assert.IsFalse(await verification.WeeklyWorkouts.AnyAsync(item => item.UserId == first.Id));
        Assert.IsTrue(await verification.Users.AnyAsync(user => user.Id == second.Id));
        Assert.IsTrue(await verification.AthleteProfiles.AnyAsync(profile => profile.UserId == second.Id));
        Assert.IsTrue(await verification.WorkoutSessions.AnyAsync(session => session.UserId == second.Id));
        Assert.IsTrue(await verification.WeeklyWorkouts.AnyAsync(item => item.UserId == second.Id));
    }

    [TestMethod]
    public async Task Delete_WhenIdentityDeletionFails_RollsBackTrainingData()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var provider = CreateProvider(connection);
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();
        db.AthleteProfiles.Add(new AthleteProfile { UserId = "first" });
        await db.SaveChangesAsync();
        var manager = new Mock<UserManager<ApplicationUser>>(
            Mock.Of<IUserStore<ApplicationUser>>(), Options.Create(new IdentityOptions()),
            new PasswordHasher<ApplicationUser>(), Array.Empty<IUserValidator<ApplicationUser>>(),
            Array.Empty<IPasswordValidator<ApplicationUser>>(), new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(), provider, NullLogger<UserManager<ApplicationUser>>.Instance);
        manager.Setup(item => item.DeleteAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(IdentityResult.Failed(new IdentityError { Description = "Delete failed" }));

        var result = await new PersonalDataService(db, manager.Object).DeleteAsync(new ApplicationUser { Id = "first" });

        Assert.IsFalse(result.Succeeded);
        await using var verification = provider.GetRequiredService<IDbContextFactory<ApplicationDbContext>>().CreateDbContext();
        Assert.IsTrue(await verification.AthleteProfiles.AnyAsync(profile => profile.UserId == "first"));
    }

    [TestMethod]
    public async Task AdministratorPolicy_RequiresMfaConfiguredIdAndCurrentMembership()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var provider = CreateProvider(connection);
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var admin = new ApplicationUser { Id = "admin", UserName = "admin", EmailConfirmed = true, TwoFactorEnabled = true };
        Assert.IsTrue((await users.CreateAsync(admin)).Succeeded);
        Assert.IsTrue((await roles.CreateAsync(new IdentityRole("Administrator"))).Succeeded);
        Assert.IsTrue((await users.AddToRoleAsync(admin, "Administrator")).Succeeded);
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, admin.Id),
            new Claim(ClaimTypes.Role, "Administrator"),
            new Claim("amr", "mfa")
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        Assert.IsTrue((await authorization.AuthorizeAsync(principal, "AdministratorMfa")).Succeeded);

        var noMfa = new ClaimsPrincipal(new ClaimsIdentity(claims.Where(claim => claim.Type != "amr"), "test"));
        Assert.IsFalse((await authorization.AuthorizeAsync(noMfa, "AdministratorMfa")).Succeeded);
        Assert.IsTrue((await users.RemoveFromRoleAsync(admin, "Administrator")).Succeeded);
        Assert.IsFalse((await authorization.AuthorizeAsync(principal, "AdministratorMfa")).Succeeded);
    }

    [TestMethod]
    public async Task AdministratorReconciliation_RevokesLegacyGrantsAndGrantsOnlyConfiguredConfirmedUser()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var provider = CreateProvider(connection);
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.MigrateAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var admin = new ApplicationUser { Id = "admin", UserName = "admin", EmailConfirmed = true };
        var legacy = new ApplicationUser { Id = "legacy", UserName = "legacy", EmailConfirmed = false };
        Assert.IsTrue((await users.CreateAsync(admin)).Succeeded);
        Assert.IsTrue((await users.CreateAsync(legacy)).Succeeded);
        Assert.IsTrue((await roles.CreateAsync(new IdentityRole("Administrator"))).Succeeded);
        Assert.IsTrue((await users.AddToRoleAsync(legacy, "Administrator")).Succeeded);

        await SeedData.InitializeAsync(provider);

        await using var verificationScope = provider.CreateAsyncScope();
        var verificationUsers = verificationScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.IsTrue(await verificationUsers.IsInRoleAsync(admin, "Administrator"));
        Assert.IsFalse(await verificationUsers.IsInRoleAsync(legacy, "Administrator"));
    }

    private static ServiceProvider CreateProvider(SqliteConnection connection)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Admin:UserIds:0"] = "admin" })
            .Build());
        services.AddDbContextFactory<ApplicationDbContext>(options => options.UseSqlite(connection));
        services.AddIdentityCore<ApplicationUser>(options => options.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();
        services.AddScoped<PersonalDataService>();
        services.AddScoped<IAuthorizationHandler, AdministratorAuthorizationHandler>();
        services.AddAuthorization(options => options.AddPolicy("AdministratorMfa", policy => policy
            .RequireAuthenticatedUser()
            .RequireRole("Administrator")
            .RequireClaim("amr", "mfa")
            .AddRequirements(new AdministratorRequirement())));
        return services.BuildServiceProvider();
    }
}

using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Bunit;
using Microsoft.AspNetCore.Components.Authorization;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.InMemory; // for UseInMemoryDatabase extension
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting; // MSTest
using Moq;
using BoxingCoach.Web.Components.Pages;
using BoxingCoach.Web.Data;

namespace BoxingCoach.Web.Tests
{
#pragma warning disable CS0619 // Suppress obsolete RenderComponent warnings
    [TestClass]
    public class ProfileComponentTests
    {
        private Bunit.TestContext _bunitContext;
        private Mock<UserManager<ApplicationUser>> _userManagerMock;
        private Mock<AuthenticationStateProvider> _authProviderMock;
        private Mock<IDbContextFactory<ApplicationDbContext>> _dbFactoryMock;
        private ApplicationDbContext _verificationContext;
        private ApplicationUser _testUser;

        [TestInitialize]
        public void Setup()
        {
            // In‑memory EF Core DB shared by verification and factory
            var dbName = Guid.NewGuid().ToString();
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(dbName)
                .Options;
            // Verification context used in assertions
            _verificationContext = new ApplicationDbContext(options);

            // Test user
            _testUser = new ApplicationUser { Id = Guid.NewGuid().ToString(), UserName = "test@example.com", Email = "test@example.com" };

            // Mock UserManager – only required for ctor, no method calls in SaveAsync
            var store = new Mock<IUserStore<ApplicationUser>>();
            _userManagerMock = new Mock<UserManager<ApplicationUser>>(store.Object, null, null, null, null, null, null, null, null);

            // Mock AuthenticationStateProvider to return a ClaimsPrincipal for the test user
            var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, _testUser.Id) }, "TestAuth");
            var principal = new ClaimsPrincipal(identity);
            var authState = new AuthenticationState(principal);
            _authProviderMock = new Mock<AuthenticationStateProvider>();
            _authProviderMock.Setup(p => p.GetAuthenticationStateAsync()).ReturnsAsync(authState);

            // Mock DbContextFactory to return a fresh context each call (same in‑memory DB)
            _dbFactoryMock = new Mock<IDbContextFactory<ApplicationDbContext>>();
            _dbFactoryMock.Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new ApplicationDbContext(options));

            // bUnit test context with DI registration
            _bunitContext = new Bunit.TestContext();
            _bunitContext.Services.AddSingleton(_userManagerMock.Object);
            _bunitContext.Services.AddSingleton(_authProviderMock.Object);
            _bunitContext.Services.AddSingleton(_dbFactoryMock.Object);
        }

        [TestCleanup]
        public void TearDown() => _bunitContext?.Dispose();

        private static bool GetPrivateSavedFlag(Profile component)
        {
            var field = typeof(Profile).GetField("saved", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            return (bool)field!.GetValue(component)!;
        }

        [TestMethod]
        public async Task SaveAsync_Inserts_New_Profile()
        {
            // No existing profile for the user
                var component = _bunitContext.Render<Profile>();

            // Populate bound model via reflection (private field)
            var profileField = typeof(Profile).GetField("profile", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            profileField!.SetValue(component.Instance, new AthleteProfile
            {
                PrimaryGoal = "Power",
                ExperienceLevel = 3,
                TrainingDaysPerWeek = 4,
                PreferredMinutes = 45
            });

            // Set private userId field (required for SaveAsync)
            var userIdField = typeof(Profile).GetField("userId", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            userIdField!.SetValue(component.Instance, _testUser.Id);
            // Invoke private SaveAsync via reflection
            var saveMethod = typeof(Profile).GetMethod("SaveAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var task = (System.Threading.Tasks.Task)saveMethod!.Invoke(component.Instance, null)!;
            await task;

            // Verify a single row exists and matches data
            // Verify using verification context
            // Use a fresh context to verify persisted changes
            var verifyContext = await _dbFactoryMock.Object.CreateDbContextAsync();
            Assert.AreEqual(1, await verifyContext.AthleteProfiles.CountAsync());
            var stored = await verifyContext.AthleteProfiles.SingleAsync();
            Assert.AreEqual(_testUser.Id, stored.UserId);
            Assert.AreEqual("Power", stored.PrimaryGoal);
            Assert.AreEqual(3, stored.ExperienceLevel);
            Assert.AreEqual(4, stored.TrainingDaysPerWeek);
            Assert.AreEqual(45, stored.PreferredMinutes);

            Assert.IsTrue(GetPrivateSavedFlag(component.Instance));
        }

        [TestMethod]
        public async Task SaveAsync_Updates_Existing_Profile()
        {
            // Seed an existing profile for the user
            var existing = new AthleteProfile
            {
                UserId = _testUser.Id,
                PrimaryGoal = "Technique",
                ExperienceLevel = 1,
                TrainingDaysPerWeek = 2,
                PreferredMinutes = 30
            };
            _verificationContext.AthleteProfiles.Add(existing);
            await _verificationContext.SaveChangesAsync();

                var component = _bunitContext.Render<Profile>();

            // Change bound model via reflection
            var profileField = typeof(Profile).GetField("profile", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            profileField!.SetValue(component.Instance, new AthleteProfile
            {
                PrimaryGoal = "Conditioning",
                ExperienceLevel = 4,
                TrainingDaysPerWeek = 5,
                PreferredMinutes = 60
            });

            // Set private userId field (required for SaveAsync)
            var userIdField = typeof(Profile).GetField("userId", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            userIdField!.SetValue(component.Instance, _testUser.Id);
            // Invoke SaveAsync via reflection
            var saveMethod = typeof(Profile).GetMethod("SaveAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var task = (System.Threading.Tasks.Task)saveMethod!.Invoke(component.Instance, null)!;
            await task;

            // Still only one record, but fields updated
            // Verify using verification context
            // Use a fresh context to verify persisted changes
            var verifyContext = await _dbFactoryMock.Object.CreateDbContextAsync();
            Assert.AreEqual(1, await verifyContext.AthleteProfiles.CountAsync());
            var stored = await verifyContext.AthleteProfiles.SingleAsync();
            Assert.AreEqual(_testUser.Id, stored.UserId);
            Assert.AreEqual("Conditioning", stored.PrimaryGoal);
            Assert.AreEqual(4, stored.ExperienceLevel);
            Assert.AreEqual(5, stored.TrainingDaysPerWeek);
            Assert.AreEqual(60, stored.PreferredMinutes);

            Assert.IsTrue(GetPrivateSavedFlag(component.Instance));
        }
    }
}

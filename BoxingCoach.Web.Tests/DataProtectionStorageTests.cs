using BoxingCoach.Web.Data;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace BoxingCoach.Web.Tests;

[TestClass]
public class DataProtectionStorageTests
{
    [TestMethod]
    public async Task AntiforgeryTokens_SurviveServiceRestartWithPersistentKeys()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"cornerwork-keys-{Guid.NewGuid():N}");
        try
        {
            string cookie;
            string requestToken;
            using (var original = CreateProvider(directory))
            {
                (cookie, requestToken) = CreateTokens(original);
            }

            Assert.IsTrue(Directory.EnumerateFiles(directory, "key-*.xml").Any());
            if (!OperatingSystem.IsWindows())
            {
                Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                    File.GetUnixFileMode(directory));
            }

            using var restarted = CreateProvider(directory);
            await restarted.GetRequiredService<IAntiforgery>()
                .ValidateRequestAsync(CreatePost(restarted, cookie, requestToken));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task AntiforgeryTokens_RejectLostKeysAndMissingRequestToken()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"cornerwork-keys-{Guid.NewGuid():N}");
        try
        {
            using var original = CreateProvider(Path.Combine(directory, "original"));
            var (cookie, requestToken) = CreateTokens(original);
            using var replaced = CreateProvider(Path.Combine(directory, "replaced"));

            await Assert.ThrowsExactlyAsync<AntiforgeryValidationException>(() =>
                replaced.GetRequiredService<IAntiforgery>()
                    .ValidateRequestAsync(CreatePost(replaced, cookie, requestToken)));
            await Assert.ThrowsExactlyAsync<AntiforgeryValidationException>(() =>
                original.GetRequiredService<IAntiforgery>()
                    .ValidateRequestAsync(CreatePost(original, cookie, string.Empty)));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static ServiceProvider CreateProvider(string directory)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        DataProtectionStorage.Configure(services, directory);
        services.AddAntiforgery(options => options.Cookie.Name = "Cornerwork.Tests.Antiforgery");
        return services.BuildServiceProvider();
    }

    private static (string Cookie, string RequestToken) CreateTokens(ServiceProvider provider)
    {
        var context = new DefaultHttpContext { RequestServices = provider };
        var tokens = provider.GetRequiredService<IAntiforgery>().GetAndStoreTokens(context);
        Assert.IsNotNull(tokens.RequestToken);
        return (context.Response.Headers.SetCookie.ToString().Split(';')[0], tokens.RequestToken);
    }

    private static HttpContext CreatePost(ServiceProvider provider, string cookie, string requestToken)
    {
        var context = new DefaultHttpContext { RequestServices = provider };
        context.Request.Method = HttpMethods.Post;
        context.Request.Headers.Cookie = cookie;
        context.Request.Headers["RequestVerificationToken"] = requestToken;
        return context;
    }
}

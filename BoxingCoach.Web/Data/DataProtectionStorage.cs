using Microsoft.AspNetCore.DataProtection;

namespace BoxingCoach.Web.Data;

public static class DataProtectionStorage
{
    public static void Configure(IServiceCollection services, string directoryPath)
    {
        var directory = OperatingSystem.IsWindows()
            ? Directory.CreateDirectory(directoryPath)
            : Directory.CreateDirectory(directoryPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        services.AddDataProtection()
            .SetApplicationName("Cornerwork")
            .PersistKeysToFileSystem(directory);
    }
}

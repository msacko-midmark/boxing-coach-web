using System.Security.Claims;
using BoxingCoach.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace BoxingCoach.Web.Services;

/// <summary>Requires an administrator to remain explicitly configured and eligible.</summary>
public sealed class AdministratorRequirement : IAuthorizationRequirement;

/// <summary>Checks current database membership rather than relying solely on a stale cookie.</summary>
public sealed class AdministratorAuthorizationHandler(
    IDbContextFactory<ApplicationDbContext> contextFactory,
    IConfiguration configuration) : AuthorizationHandler<AdministratorRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdministratorRequirement requirement)
    {
        var id = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var configuredIds = configuration.GetSection("Admin:UserIds").Get<string[]>() ?? [];
        if (id is null || !configuredIds.Any(value => string.Equals(value.Trim(), id, StringComparison.Ordinal)))
        {
            return;
        }

        await using var dbContext = await contextFactory.CreateDbContextAsync();
        var eligible = await (from user in dbContext.Users
                              join membership in dbContext.UserRoles on user.Id equals membership.UserId
                              join role in dbContext.Roles on membership.RoleId equals role.Id
                              where user.Id == id && user.EmailConfirmed && user.TwoFactorEnabled &&
                                    role.NormalizedName == "ADMINISTRATOR"
                              select user.Id).AnyAsync();
        if (eligible)
        {
            context.Succeed(requirement);
        }
    }
}

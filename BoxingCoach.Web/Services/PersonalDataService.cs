using BoxingCoach.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BoxingCoach.Web.Services;

/// <summary>Exports and removes the training data owned by an Identity user.</summary>
public sealed class PersonalDataService(ApplicationDbContext dbContext, UserManager<ApplicationUser> userManager)
{
    /// <summary>Returns only the specified athlete's profile and workout records.</summary>
    public async Task<TrainingDataExport> ExportAsync(string userId)
    {
        var profile = await dbContext.AthleteProfiles.AsNoTracking()
            .Where(item => item.UserId == userId)
            .Select(item => new ProfileExport(item.ExperienceLevel, item.TrainingDaysPerWeek, item.PreferredMinutes, item.PrimaryGoal))
            .SingleOrDefaultAsync();
        var sessions = await dbContext.WorkoutSessions.AsNoTracking()
            .Where(item => item.UserId == userId)
            .OrderBy(item => item.CompletedAtUtc)
            .Select(item => new SessionExport(item.WorkoutPlan.Name, item.CompletedAtUtc, item.DurationMinutes, item.Effort, item.Rating, item.Notes, item.CompletedRounds))
            .ToListAsync();
        var weekly = await dbContext.WeeklyWorkouts.AsNoTracking()
            .Where(item => item.UserId == userId)
            .OrderBy(item => item.WeekStart).ThenBy(item => item.DayOffset)
            .Select(item => new WeeklyWorkoutExport(item.WeekStart, item.DayOffset, item.WorkoutPlan.Name, item.Skipped))
            .ToListAsync();
        return new TrainingDataExport(profile, sessions, weekly);
    }

    /// <summary>Deletes account and training records together, rolling back if Identity deletion fails.</summary>
    public async Task<IdentityResult> DeleteAsync(ApplicationUser user)
    {
        // Identity and this service share the scoped context, so all deletes use one transaction.
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        await dbContext.WorkoutSessions.Where(item => item.UserId == user.Id).ExecuteDeleteAsync();
        await dbContext.WeeklyWorkouts.Where(item => item.UserId == user.Id).ExecuteDeleteAsync();
        await dbContext.AthleteProfiles.Where(item => item.UserId == user.Id).ExecuteDeleteAsync();
        var result = await userManager.DeleteAsync(user);
        if (!result.Succeeded)
        {
            await transaction.RollbackAsync();
            return result;
        }

        await transaction.CommitAsync();
        return result;
    }
}

public sealed record TrainingDataExport(ProfileExport? Profile, IReadOnlyList<SessionExport> Sessions, IReadOnlyList<WeeklyWorkoutExport> WeeklyWorkouts);
public sealed record ProfileExport(int ExperienceLevel, int TrainingDaysPerWeek, int PreferredMinutes, string PrimaryGoal);
public sealed record SessionExport(string WorkoutName, DateTime CompletedAtUtc, int DurationMinutes, int? Effort, int? Rating, string Notes, int? CompletedRounds);
public sealed record WeeklyWorkoutExport(DateOnly WeekStart, int DayOffset, string WorkoutName, bool Skipped);

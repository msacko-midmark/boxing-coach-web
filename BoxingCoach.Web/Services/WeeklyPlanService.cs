using BoxingCoach.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BoxingCoach.Web.Services;

public sealed class WeeklyPlanService(IDbContextFactory<ApplicationDbContext> factory)
{
    public static DateOnly CurrentWeek(DateTime utcNow)
    {
        var date = DateOnly.FromDateTime(utcNow);
        return date.AddDays(-((int)date.DayOfWeek + 6) % 7);
    }

    public async Task<List<WeeklyWorkout>> GetOrCreateAsync(string userId, DateOnly week)
    {
        await using var db = await factory.CreateDbContextAsync();
        var existing = await LoadAsync(db, userId, week);
        if (existing.Count > 0) return existing;

        var profile = await db.AthleteProfiles.SingleOrDefaultAsync(item => item.UserId == userId) ?? new AthleteProfile();
        var candidates = await db.WorkoutPlans.Where(plan => !plan.IsCommunityCreated)
            .OrderBy(plan => plan.Id).ToListAsync();
        if (candidates.Count == 0) return [];

        string[] focusCycle = ["Technique", "Conditioning", "Recovery"];
        for (var index = 0; index < Math.Clamp(profile.TrainingDaysPerWeek, 1, 7); index++)
        {
            var focus = focusCycle[index % focusCycle.Length];
            var plan = candidates.Where(item => item.Focus == focus)
                .OrderBy(item => Math.Abs(item.Difficulty - profile.ExperienceLevel))
                .ThenBy(item => Math.Abs(item.DurationMinutes - profile.PreferredMinutes))
                .FirstOrDefault();
            if (plan is null) continue;
            db.WeeklyWorkouts.Add(new WeeklyWorkout
            {
                UserId = userId, WeekStart = week,
                DayOffset = index * 7 / Math.Clamp(profile.TrainingDaysPerWeek, 1, 7),
                WorkoutPlanId = plan.Id
            });
        }
        await db.SaveChangesAsync();
        return await LoadAsync(db, userId, week);
    }

    public async Task SetSkippedAsync(string userId, DateOnly week, int id, bool skipped)
    {
        await using var db = await factory.CreateDbContextAsync();
        var item = await db.WeeklyWorkouts.SingleAsync(item => item.Id == id && item.UserId == userId && item.WeekStart == week);
        item.Skipped = skipped;
        await db.SaveChangesAsync();
    }

    public async Task MoveAsync(string userId, DateOnly week, int id, int targetDay)
    {
        if (targetDay is < 0 or > 6) throw new ArgumentOutOfRangeException(nameof(targetDay));
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var item = await db.WeeklyWorkouts.SingleAsync(item => item.Id == id && item.UserId == userId && item.WeekStart == week);
        var other = await db.WeeklyWorkouts.SingleOrDefaultAsync(item => item.UserId == userId && item.WeekStart == week && item.DayOffset == targetDay);
        if (other is not null && other.Id != item.Id)
        {
            var originalDay = item.DayOffset;
            item.DayOffset = 7;
            await db.SaveChangesAsync();
            other.DayOffset = originalDay;
            await db.SaveChangesAsync();
        }
        item.DayOffset = targetDay;
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static Task<List<WeeklyWorkout>> LoadAsync(ApplicationDbContext db, string userId, DateOnly week) =>
        db.WeeklyWorkouts.AsNoTracking().Include(item => item.WorkoutPlan)
            .Where(item => item.UserId == userId && item.WeekStart == week)
            .OrderBy(item => item.DayOffset).ToListAsync();
}

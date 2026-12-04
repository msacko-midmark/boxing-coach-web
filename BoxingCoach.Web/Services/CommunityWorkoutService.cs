using System.ComponentModel.DataAnnotations;
using BoxingCoach.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace BoxingCoach.Web.Services;

public sealed class CommunityWorkoutService(IDbContextFactory<ApplicationDbContext> contextFactory)
{
    public static readonly string[] Focuses = ["Technique", "Conditioning", "Defense", "Power", "Recovery"];
    public const int MaximumExercises = 12;

    public async Task CreateAsync(WorkoutPlan input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var exercises = input.Exercises.ToList();
        if (!Validator.TryValidateObject(input, new ValidationContext(input), null, true) ||
            !Focuses.Contains(input.Focus, StringComparer.Ordinal) ||
            exercises.Count is < 1 or > MaximumExercises ||
            exercises.Any(exercise => !Validator.TryValidateObject(exercise, new ValidationContext(exercise), null, true)))
        {
            throw new ValidationException("Enter a valid workout with 1 to 12 complete exercises.");
        }

        var plan = new WorkoutPlan
        {
            Name = input.Name.Trim(),
            Focus = input.Focus,
            Description = input.Description?.Trim() ?? string.Empty,
            DurationMinutes = input.DurationMinutes,
            Difficulty = input.Difficulty,
            IsCommunityCreated = true,
            Exercises = exercises.Select((exercise, index) => new WorkoutExercise
            {
                Name = exercise.Name.Trim(),
                CoachingCue = exercise.CoachingCue?.Trim() ?? string.Empty,
                Rounds = exercise.Rounds,
                SecondsPerRound = exercise.SecondsPerRound,
                Sequence = index + 1
            }).ToList()
        };
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        db.WorkoutPlans.Add(plan);
        await db.SaveChangesAsync(cancellationToken);
    }
}

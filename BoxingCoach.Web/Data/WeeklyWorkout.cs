namespace BoxingCoach.Web.Data;

public sealed class WeeklyWorkout
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public DateOnly WeekStart { get; set; }
    public int DayOffset { get; set; }
    public int WorkoutPlanId { get; set; }
    public WorkoutPlan WorkoutPlan { get; set; } = null!;
    public bool Skipped { get; set; }
}

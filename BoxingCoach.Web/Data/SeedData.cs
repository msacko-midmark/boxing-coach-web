using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BoxingCoach.Web.Data;

/// <summary>
/// Applies database migrations and establishes idempotent baseline data during application startup.
/// </summary>
/// <remarks>
/// This bootstrapper belongs to the composition boundary rather than request handling. It creates
/// its own dependency-injection scope, migrates the schema before querying it, reconciles configured
/// administrator memberships, and inserts the original catalog only when no plans exist.
/// Boxer-inspired plans are added independently without overwriting existing plans.
/// </remarks>
public static class SeedData
{
    /// <summary>
    /// Brings the application database to the current schema and establishes required baseline data.
    /// </summary>
    /// <param name="services">
    /// The root service provider used to create a temporary startup scope for scoped EF Core and
    /// Identity services.
    /// </param>
    /// <returns>A task that completes when migration and seeding have finished.</returns>
    /// <remarks>
    /// Administrator role reconciliation runs on every startup so configuration changes take
    /// effect for existing users. Workout plans use a coarse catalog-level idempotency check:
    /// once any plan exists, the built-in catalog is considered initialized.
    /// </remarks>
    public static async Task InitializeAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await dbContext.Database.MigrateAsync();
        await SeedAdministratorsAsync(scope.ServiceProvider);

        var catalogExists = await dbContext.WorkoutPlans.AnyAsync();
        await SeedBoxerStylesAsync(dbContext);

        if (catalogExists)
        {
            return;
        }

        dbContext.WorkoutPlans.AddRange(
            CreatePlan("Sharp Fundamentals", "Technique", "Build clean mechanics, balance, and a reliable one-two.", 35, 1,
                ("Footwork lines", "Stay over your hips and finish every step in stance.", 3, 120),
                ("Jab-only shadowboxing", "Snap the hand home and keep the rear hand glued to your cheek.", 3, 180),
                ("One-two on the bag", "Turn the rear hip through without reaching.", 4, 180)),
            CreatePlan("Engine Room", "Conditioning", "Fight-paced intervals that train repeatable output under fatigue.", 45, 3,
                ("Jump rope", "Relax the shoulders and breathe through the rhythm.", 3, 180),
                ("Heavy bag power intervals", "Work for 20 seconds, move for 20 seconds, then reset.", 6, 180),
                ("Punch-out finisher", "Straight punches, compact form, steady feet.", 4, 30)),
            CreatePlan("Counterpunch Lab", "Defense", "Read, defend, and answer without surrendering position.", 40, 3,
                ("Slip-line movement", "Move the head just outside the punch, not outside your stance.", 3, 180),
                ("Catch-and-shoot drill", "Catch the jab and return yours before the hand gets home.", 4, 180),
                ("Roll and counter", "Bend at the knees, keep your eyes level, and exit on an angle.", 3, 180)),
            CreatePlan("Heavy Hands", "Power", "Develop force from the floor while preserving shape and recovery.", 50, 4,
                ("Medicine ball rotational throw", "Drive from the floor and finish through the target.", 4, 45),
                ("Heavy bag power combinations", "Every hard shot starts balanced and ends guarded.", 6, 180),
                ("Body-shot rounds", "Change levels with the legs and bring the hand back high.", 3, 180)),
            CreatePlan("Recovery Rounds", "Recovery", "Low-intensity movement for skill retention and active recovery.", 25, 1,
                ("Easy rope", "Keep the pace conversational.", 3, 120),
                ("Flow shadowboxing", "No power. Stay loose and move after every combination.", 4, 120),
                ("Mobility reset", "Open the hips, thoracic spine, and shoulders without forcing range.", 2, 180)));

        await dbContext.SaveChangesAsync();
    }

    public static async Task SeedBoxerStylesAsync(ApplicationDbContext dbContext)
    {
        var existingStyles = await dbContext.WorkoutPlans
            .Where(plan => plan.BoxerStyle != null)
            .Select(plan => plan.BoxerStyle)
            .ToListAsync();

        var inspired = new (string Boxer, WorkoutPlan Plan)[]
        {
            ("Muhammad Ali", CreatePlan("Float and Jab", "Technique", "Practice mobile jabs and controlled exits.", 30, 2,
                ("Footwork and stance", "Step without crossing your feet.", 3, 120),
                ("Moving jab", "Jab while moving, then recover your guard.", 3, 180),
                ("Jab and pivot", "Pivot under control after the jab.", 3, 120))),
            ("Mike Tyson", CreatePlan("Compact Pressure", "Power", "Practice defensive movement and short combinations.", 35, 4,
                ("Slip and step", "Move from the legs without losing balance.", 3, 120),
                ("Body-head combinations", "Keep punches compact and hands high.", 4, 180),
                ("Hook and exit", "Turn the hips and step out under control.", 3, 120))),
            ("Floyd Mayweather Jr.", CreatePlan("Defense and Counters", "Defense", "Practice controlled defense followed by a response.", 30, 3,
                ("Guard and footwork", "Keep your eyes on the target and stay balanced.", 3, 120),
                ("Catch and counter", "Catch lightly and return a straight punch.", 3, 180),
                ("Defend and pivot", "Recover your guard before pivoting.", 3, 120))),
            ("Thomas Hearns", CreatePlan("Long Range Straight Shots", "Technique", "Work on distance, the jab, and straight punches.", 30, 3,
                ("Range-finding jab", "Stay balanced rather than reaching.", 3, 120),
                ("Jab and rear straight", "Turn through the rear hip and recover.", 4, 180),
                ("Step back and jab", "Keep your stance when creating distance.", 3, 120))),
            ("Terence Crawford", CreatePlan("Switch and Counter", "Technique", "Explore stance transitions slowly and counter with control.", 35, 4,
                ("Stance transitions", "Move deliberately and retain your guard.", 3, 120),
                ("Jab from each stance", "Maintain balance before adding speed.", 4, 120),
                ("Defend and respond", "Choose a simple counter after each defense.", 3, 180))),
            ("Vasiliy Lomachenko", CreatePlan("Angles and Footwork", "Technique", "Practice deliberate steps and angles around a target.", 30, 4,
                ("Footwork squares", "Take small steps and stay in stance.", 3, 120),
                ("Jab and angle", "Move your feet before throwing again.", 4, 120),
                ("Pivot and combination", "Reset your balance after each pivot.", 3, 180)))
        };

        foreach (var (boxer, plan) in inspired)
        {
            if (existingStyles.Contains(boxer, StringComparer.Ordinal))
            {
                continue;
            }
            plan.BoxerStyle = boxer;
            dbContext.WorkoutPlans.Add(plan);
        }

        await dbContext.SaveChangesAsync();
    }

    /// <summary>
    /// Reconciles administrators against explicitly configured, confirmed Identity user IDs.
    /// </summary>
    /// <remarks>
    /// Configuration does not create user accounts. This preserves Identity's registration and
    /// credential workflows while allowing deployment configuration to control privileged access.
    /// </remarks>
    private static async Task SeedAdministratorsAsync(IServiceProvider services)
    {
        const string administratorRole = "Administrator";
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(administratorRole))
        {
            var result = await roleManager.CreateAsync(new IdentityRole(administratorRole));
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"Could not create the administrator role: {string.Join(", ", result.Errors.Select(error => error.Description))}");
            }
        }

        var configuration = services.GetRequiredService<IConfiguration>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var configuredIds = (configuration.GetSection("Admin:UserIds").Get<string[]>() ?? [])
            .Select(id => id.Trim())
            .Where(id => id.Length > 0)
            .ToHashSet(StringComparer.Ordinal);

        // Revoke legacy email-based grants as well as IDs removed from configuration.
        foreach (var existing in await userManager.GetUsersInRoleAsync(administratorRole))
        {
            if (!configuredIds.Contains(existing.Id) || !await userManager.IsEmailConfirmedAsync(existing))
            {
                var result = await userManager.RemoveFromRoleAsync(existing, administratorRole);
                if (!result.Succeeded)
                {
                    throw new InvalidOperationException($"Could not revoke administrator access: {string.Join(", ", result.Errors.Select(error => error.Description))}");
                }
                var stampResult = await userManager.UpdateSecurityStampAsync(existing);
                if (!stampResult.Succeeded)
                {
                    throw new InvalidOperationException($"Could not invalidate administrator sessions: {string.Join(", ", stampResult.Errors.Select(error => error.Description))}");
                }
            }
        }

        foreach (var id in configuredIds)
        {
            var user = await userManager.FindByIdAsync(id);
            if (user is null || !await userManager.IsEmailConfirmedAsync(user))
            {
                throw new InvalidOperationException("A configured administrator ID does not identify a confirmed user.");
            }

            if (!await userManager.IsInRoleAsync(user, administratorRole))
            {
                var result = await userManager.AddToRoleAsync(user, administratorRole);
                if (!result.Succeeded)
                {
                    throw new InvalidOperationException($"Could not grant administrator access: {string.Join(", ", result.Errors.Select(error => error.Description))}");
                }
            }
        }
    }

    /// <summary>Constructs a workout-plan aggregate and assigns a stable one-based exercise order.</summary>
    private static WorkoutPlan CreatePlan(
        string name,
        string focus,
        string description,
        int duration,
        int difficulty,
        params (string Name, string Cue, int Rounds, int Seconds)[] exercises)
    {
        return new WorkoutPlan
        {
            Name = name,
            Focus = focus,
            Description = description,
            DurationMinutes = duration,
            Difficulty = difficulty,
            Exercises = exercises.Select((exercise, index) => new WorkoutExercise
            {
                Name = exercise.Name,
                CoachingCue = exercise.Cue,
                Rounds = exercise.Rounds,
                SecondsPerRound = exercise.Seconds,
                Sequence = index + 1
            }).ToList()
        };
    }
}
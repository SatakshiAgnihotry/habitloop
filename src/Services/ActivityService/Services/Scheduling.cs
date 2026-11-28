using HabitLoop.ActivityService.Domain;
using HabitLoop.Shared.Domain;
using HabitLoop.Shared.Events;

namespace HabitLoop.ActivityService.Services;

/// <summary>Schedule rules: validation and "is this habit due on that day?".</summary>
public static class ScheduleRules
{
    /// <summary>
    /// Checks a schedule and returns a cleaned copy: fields that don't apply to the frequency type are set to null,
    /// and duplicate weekdays are removed (Monday-first order).
    /// </summary>
    public static HabitSchedule Normalize(HabitSchedule schedule, string field, List<string> errors)
    {
        switch (schedule.FrequencyType)
        {
            case FrequencyType.Daily:
                return schedule with { DaysOfWeek = null, TimesPerWeek = null };

            case FrequencyType.SpecificDays:
                var days = (schedule.DaysOfWeek ?? []).Distinct().OrderBy(ScheduleCalendar.MondayIndex).ToList();
                if (days.Count == 0)
                    errors.Add($"{field}.daysOfWeek: SpecificDays needs at least one day.");
                return schedule with { DaysOfWeek = days, TimesPerWeek = null };

            case FrequencyType.TimesPerWeek:
                if (schedule.TimesPerWeek is not (>= 1 and <= 7))
                    errors.Add($"{field}.timesPerWeek: must be 1 to 7 for TimesPerWeek.");
                return schedule with { DaysOfWeek = null };

            default:
                errors.Add($"{field}.frequencyType: unknown value.");
                return schedule;
        }
    }

    /// <summary>See <see cref="ScheduleCalendar.IsScheduledOn"/> (shared with Analytics and Recommendation).</summary>
    public static bool IsScheduledOn(HabitSchedule schedule, DateOnly date) => ScheduleCalendar.IsScheduledOn(schedule, date);

    /// <summary>Monday of the week that contains <paramref name="date"/> (weeks run Monday–Sunday).</summary>
    public static DateOnly WeekStart(DateOnly date) => ScheduleCalendar.WeekStart(date);

    public static void ValidateTarget(decimal? value, string? unit, List<string> errors)
    {
        if (value is null && string.IsNullOrWhiteSpace(unit))
            return;
        if (value is null || string.IsNullOrWhiteSpace(unit))
            errors.Add("targetValue: targetValue and targetUnit must be given together.");
        else if (value <= 0)
            errors.Add("targetValue: must be greater than 0.");
        if (unit is not null && !TargetUnits.All.Contains(unit.Trim().ToLowerInvariant()))
            errors.Add($"targetUnit: must be one of {string.Join(", ", TargetUnits.All)}.");
    }
}

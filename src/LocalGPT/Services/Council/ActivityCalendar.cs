using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.Council;

/// <summary>Recurrence uses the original date so a January 31 series recovers in March.</summary>
public sealed class ActivityCalendar(ILogger<ActivityCalendar> diagnosticLogger)
{
    public DateTime ToUtc(DateTime wallTime, string zone)
    {
        try
        {
            var time = DateTime.SpecifyKind(wallTime, DateTimeKind.Unspecified);
            var tz = TimeZoneInfo.FindSystemTimeZoneById(zone);
            if (tz.IsInvalidTime(time)) throw new InvalidOperationException("This time is skipped by daylight saving. Choose another time.");
            return TimeZoneInfo.ConvertTimeToUtc(time, tz);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ActivityCalendar.ToUtc failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public (DateTime Utc, int Position)? Next(CouncilActivityPlan plan, int position, DateTime afterUtc)
    {
        try
        {
            if (plan.Repeat == ActivityRepeat.Once) return null;
            if (plan.Interval <= 0 || plan.AnchorPosition < 0 || position < plan.AnchorPosition) throw new InvalidDataException("Invalid repeat interval.");
            var zone = TimeZoneInfo.FindSystemTimeZoneById(plan.Zone);
            var start = DateTime.SpecifyKind(plan.Start, DateTimeKind.Unspecified);
            var now = TimeZoneInfo.ConvertTimeFromUtc(afterUtc, zone);
            var elapsed = (now - start).TotalDays;
            var periods = plan.Repeat switch
            {
                ActivityRepeat.Hourly => elapsed * 24,
                ActivityRepeat.Weekly => elapsed / 7,
                ActivityRepeat.Monthly => (now.Year - start.Year) * 12 + now.Month - start.Month,
                _ => elapsed
            };
            // Coalesce missed occurrences rather than flooding a returning machine.
            long next = Math.Max(position - plan.AnchorPosition + 1L, (long)(periods / plan.Interval));
            for (; next <= int.MaxValue - plan.AnchorPosition; next++)
            {
                var n = next * plan.Interval;
                DateTime date;
                try
                {
                    date = plan.Repeat switch
                    {
                        ActivityRepeat.Hourly => start.AddHours(n),
                        ActivityRepeat.Monthly when n <= 120000 => start.AddMonths((int)n),
                        ActivityRepeat.Weekly => start.AddDays(n * 7),
                        ActivityRepeat.Weekdays or ActivityRepeat.Daily => start.AddDays(n),
                        _ => throw new ArgumentOutOfRangeException(nameof(plan))
                    };
                }
                catch (ArgumentOutOfRangeException) { return null; }
                if (plan.Until is { } end && date > end) return null;
                if (plan.Repeat == ActivityRepeat.Weekdays && date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
                if (zone.IsInvalidTime(date)) continue;
                var utc = TimeZoneInfo.ConvertTimeToUtc(date, zone);
                if (utc > afterUtc) return (utc, (int)next + plan.AnchorPosition);
            }
            return null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ActivityCalendar.Next failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

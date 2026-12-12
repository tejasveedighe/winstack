using WinStack.Models;

namespace WinStack.Services;

public static class PeriodCalculator
{
    public static DateOnly GetPeriodStart(DateTime utc, TimeZoneInfo timeZone, RollOverPeriod period)
    {
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, timeZone));
        return period switch
        {
            RollOverPeriod.Daily => date,
            RollOverPeriod.Weekly => date.AddDays(-(((int)date.DayOfWeek + 6) % 7)),
            RollOverPeriod.Monthly => new DateOnly(date.Year, date.Month, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(period)),
        };
    }
}

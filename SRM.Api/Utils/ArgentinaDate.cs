namespace SRM.Api.Utils;

public static class ArgentinaDate
{
    private const int CheckInHour = 15;

    private static readonly TimeZoneInfo ArgentinaTimeZone =
        GetArgentinaTimeZone();

    private static TimeZoneInfo GetArgentinaTimeZone()
    {
        foreach (var id in new[] { "America/Argentina/Buenos_Aires", "Argentina Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone(
            "Argentina",
            TimeSpan.FromHours(-3),
            "Argentina",
            "Argentina");
    }

    public static DateOnly Today()
    {
        var argentinaNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ArgentinaTimeZone);
        return DateOnly.FromDateTime(argentinaNow);
    }

    public static bool IsPast(DateOnly date) => date < Today();

    public static bool IsWithin24HoursOfCheckIn(DateOnly checkInDate)
    {
        var localCheckIn = checkInDate.ToDateTime(new TimeOnly(CheckInHour, 0), DateTimeKind.Unspecified);
        var checkInUtc = TimeZoneInfo.ConvertTimeToUtc(localCheckIn, ArgentinaTimeZone);
        var nowUtc = DateTime.UtcNow;
        return nowUtc >= checkInUtc.AddHours(-24) && nowUtc < checkInUtc;
    }

    public static bool IsBeforeCheckInStart(DateOnly checkInDate)
    {
        var localCheckIn = checkInDate.ToDateTime(new TimeOnly(CheckInHour, 0), DateTimeKind.Unspecified);
        var checkInUtc = TimeZoneInfo.ConvertTimeToUtc(localCheckIn, ArgentinaTimeZone);
        var nowUtc = DateTime.UtcNow;
        return nowUtc >= checkInUtc && nowUtc < checkInUtc;
    }

    public static bool IsTodayOrAfter(DateOnly date) => date >= Today();
}

using System.Globalization;

namespace OpsBound.Contracts.Time;

public static class BritishTime
{
    public const string TimeZoneId = "Europe/London";

    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-GB");

    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);

    public static void ApplyCulture()
    {
        CultureInfo.DefaultThreadCurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
    }

    public static DateTimeOffset Now(TimeProvider time)
    {
        return TimeZoneInfo.ConvertTime(time.GetUtcNow(), Zone);
    }

    public static DateOnly Today(TimeProvider time)
    {
        return DateOnly.FromDateTime(Now(time).DateTime);
    }
}

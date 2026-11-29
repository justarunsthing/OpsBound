using System.Globalization;

namespace OpsBound.Contracts.Time;

public static class BritishTime
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-GB");

    public static void ApplyCulture()
    {
        CultureInfo.DefaultThreadCurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
    }

    public static DateTimeOffset Now(TimeProvider time)
    {
        return time.GetUtcNow();
    }

    public static DateOnly Today(TimeProvider time)
    {
        return DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
    }
}

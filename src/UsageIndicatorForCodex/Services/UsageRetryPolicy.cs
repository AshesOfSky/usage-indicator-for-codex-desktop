namespace UsageIndicatorForCodex.Services;

internal static class UsageRetryPolicy
{
    private static readonly TimeSpan[] Delays =
    [
        TimeSpan.FromSeconds(15),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(5)
    ];

    internal static TimeSpan GetDelay(int consecutiveFailures)
    {
        if (consecutiveFailures <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(consecutiveFailures),
                "The failure count must be positive.");
        }

        return Delays[Math.Min(consecutiveFailures, Delays.Length) - 1];
    }
}

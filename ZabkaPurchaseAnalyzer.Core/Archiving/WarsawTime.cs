namespace ZabkaPurchaseAnalyzer.Core.Archiving;

/// <summary>
/// Converts between sale timestamps and the Unix timestamp filenames used by the receipt archive.
/// </summary>
/// <remarks>
/// The Unix timestamp encodes the sale timestamp's Europe/Warsaw wall-clock time, so the resulting
/// filename is deterministic and independent of the machine's local timezone settings.
/// </remarks>
public static class WarsawTime
{
    private static readonly TimeZoneInfo WarsawZone = ResolveWarsawTimeZone();

    /// <summary>
    /// Gets the Europe/Warsaw time zone used for timestamp conversions.
    /// </summary>
    public static TimeZoneInfo TimeZone => WarsawZone;

    /// <summary>
    /// Converts a sale timestamp to the Unix timestamp (seconds since the epoch) that encodes its
    /// Europe/Warsaw wall-clock time.
    /// </summary>
    /// <param name="timestamp">The receipt sale timestamp.</param>
    /// <returns>The Unix timestamp in Polish local time.</returns>
    public static long ToUnixTimestamp(DateTimeOffset timestamp)
    {
        var warsawWallClock = TimeZoneInfo.ConvertTime(timestamp, WarsawZone).DateTime;
        var wallClockAsUtc = DateTime.SpecifyKind(warsawWallClock, DateTimeKind.Utc);
        return new DateTimeOffset(wallClockAsUtc).ToUnixTimeSeconds();
    }

    /// <summary>
    /// Reconstructs a Europe/Warsaw <see cref="DateTimeOffset"/> from a Unix timestamp produced by
    /// <see cref="ToUnixTimestamp"/>.
    /// </summary>
    /// <param name="unixTimestamp">The Unix timestamp in Polish local time.</param>
    /// <returns>The reconstructed sale timestamp expressed in Europe/Warsaw.</returns>
    public static DateTimeOffset FromUnixTimestamp(long unixTimestamp)
    {
        var wallClock = DateTimeOffset.FromUnixTimeSeconds(unixTimestamp).UtcDateTime;
        var unspecifiedWallClock = DateTime.SpecifyKind(wallClock, DateTimeKind.Unspecified);
        var offset = WarsawZone.GetUtcOffset(unspecifiedWallClock);
        return new DateTimeOffset(unspecifiedWallClock, offset);
    }

    private static TimeZoneInfo ResolveWarsawTimeZone()
    {
        foreach (var id in new[] { "Europe/Warsaw", "Central European Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
                // Try the next candidate identifier.
            }
            catch (InvalidTimeZoneException)
            {
                // Try the next candidate identifier.
            }
        }

        throw new InvalidOperationException("The Europe/Warsaw time zone is not available on this system.");
    }
}

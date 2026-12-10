using System.Globalization;
namespace QuestLog.Data;

/// <summary>
/// Money as the game writes it ("c.20,000"), the same on every PC: a German or French number format would write "c.20.000" or a narrow space.
/// </summary>
public static class Money
{
    public static string Format(long cats) => "c." + cats.ToString("N0", CultureInfo.InvariantCulture);
}

/// <summary>
/// World distances for the player. One world unit is about a decimetre (MeitouClient docs/formats/terrain.md: the best fit, from a 6.5-unit arm;
/// marked not verified there), so 10 units are about a metre.
/// </summary>
public static class Distance
{
    public const float UnitsPerMetre = 10;

    public static float Metres(float units) => units / UnitsPerMetre;

    /// <summary>"150 m" (to 10 m) under a kilometre, else "2.3 km".</summary>
    public static string Format(float units)
    {
        float m = Metres(units);
        return m < 995
            ? (MathF.Round(m / 10) * 10).ToString("0", CultureInfo.InvariantCulture) + " m"
            : (m / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " km";
    }
}

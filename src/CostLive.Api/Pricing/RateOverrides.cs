namespace CostLive.Api.Pricing;

/// <summary>
/// Project rate overrides and rate proposals are stored as local rates: the library rate × the project's location
/// factor, rounded to the cent, which is the unit rate the dashboard and the share view show (spec 04 §10).
/// </summary>
public static class RateOverrides
{
    public static decimal ToLocalRate(decimal baseRate, decimal locationFactor) =>
        Math.Round(baseRate * locationFactor, 2, MidpointRounding.AwayFromZero);

    /// <summary>Base rate the engine needs so that base × factor reproduces the local rate (to well under a cent).</summary>
    public static decimal ToBaseRate(decimal localRate, decimal locationFactor) =>
        locationFactor > 0 ? localRate / locationFactor : localRate;
}

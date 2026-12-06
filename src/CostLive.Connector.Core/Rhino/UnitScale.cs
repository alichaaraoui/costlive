namespace CostLive.Connector.Core.Rhino;

/// <summary>
/// Converts model-unit measurements to the contract's feet, SF and CF (spec 11 §5). Build it from the linear factor
/// (feet per model unit), e.g. <c>RhinoMath.UnitScale(doc.ModelUnitSystem, UnitSystem.Feet)</c>.
/// </summary>
public sealed record UnitScale(double FeetPerUnit)
{
    public const double FeetPerMeter = 1 / 0.3048;

    public static UnitScale Feet { get; } = new(1);
    public static UnitScale Inches { get; } = new(1.0 / 12);
    public static UnitScale Meters { get; } = new(FeetPerMeter);
    public static UnitScale Centimeters { get; } = new(FeetPerMeter / 100);
    public static UnitScale Millimeters { get; } = new(FeetPerMeter / 1000);

    /// <summary>Linear factor: model units → feet.</summary>
    public double Length => FeetPerUnit;

    /// <summary>Area factor: square model units → SF.</summary>
    public double Area => FeetPerUnit * FeetPerUnit;

    /// <summary>Volume factor: cubic model units → CF.</summary>
    public double Volume => FeetPerUnit * FeetPerUnit * FeetPerUnit;

    public double ToFeet(double length) => length * Length;

    public double ToSquareFeet(double area) => area * Area;

    public double ToCubicFeet(double volume) => volume * Volume;
}

using System.Text.Json;
using CostLive.Api.Data;
using CostLive.Contracts;

namespace CostLive.Api.Pricing;

internal static class ElementMapping
{
    public static ElementDto ToDto(ElementEntity e) => new(
        e.Key,
        e.ElementId,
        e.Category,
        e.FamilyName,
        e.TypeName,
        e.Level,
        e.Phase,
        e.IsDemolished,
        e.DesignOption,
        Enum.Parse<DesignOptionKind>(e.OptionKind),
        new Quantities(e.AreaSf, e.VolumeCf, e.LengthLf, e.Count),
        e.Params is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(e.Params, ContractJson.Options),
        e.Layers is null ? null : JsonSerializer.Deserialize<LayerDto[]>(e.Layers, ContractJson.Options),
        e.DesignOptionSet);

    public static string? ParamsJson(ElementDto e) =>
        e.Params is null || e.Params.Count == 0 ? null : JsonSerializer.Serialize(e.Params, ContractJson.Options);

    public static string? LayersJson(ElementDto e) =>
        e.Layers is null || e.Layers.Count == 0 ? null : JsonSerializer.Serialize(e.Layers, ContractJson.Options);
}

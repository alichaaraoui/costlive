using CostLive.Contracts;

namespace CostLive.Engine;

/// <summary>Picks the winning type, layer or finish rule (spec 02 §3, §10).</summary>
public sealed class RuleMatcher
{
    private readonly Dictionary<string, PreparedRule[]> _typeRules;
    private readonly Dictionary<string, PreparedRule[]> _layerRules;
    private readonly Dictionary<RoomFinish, PreparedRule[]> _finishRules;

    public RuleMatcher(IEnumerable<MappingRule> rules)
    {
        // Pre-sorted by priority, specificity, id: the first match is the winner.
        var sorted = rules
            .OrderByDescending(r => r.Priority)
            .ThenByDescending(r => r.Specificity)
            .ThenBy(r => r.Id)
            .Select(r => new PreparedRule(r))
            .ToArray();

        _typeRules = ByCategory(sorted.Where(r => r.Rule.IsTypeRule));
        _layerRules = ByCategory(sorted.Where(r => r.Rule.IsLayerRule));
        _finishRules = sorted
            .Where(r => r.Rule.IsFinishRule && r.Rule.Category == Categories.Rooms)
            .GroupBy(r => r.Rule.RoomFinish!.Value)
            .ToDictionary(g => g.Key, g => g.ToArray());
    }

    private static Dictionary<string, PreparedRule[]> ByCategory(IEnumerable<PreparedRule> rules) =>
        rules.GroupBy(r => r.Rule.Category, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);

    /// <summary>Winning type rule for the whole element, or null.</summary>
    public MappingRule? Match(ElementDto element)
    {
        if (!_typeRules.TryGetValue(element.Category, out var candidates)) return null;
        foreach (var candidate in candidates)
            if (candidate.MatchesElement(element)) return candidate.Rule;
        return null;
    }

    /// <summary>True when the element's category has any layer rule (cheap pre-check before walking layers).</summary>
    public bool HasLayerRules(string category) => _layerRules.ContainsKey(category);

    /// <summary>Winning layer rule for one layer of the element, or null.</summary>
    public MappingRule? MatchLayer(ElementDto element, LayerDto layer)
    {
        if (layer.Material is null || !_layerRules.TryGetValue(element.Category, out var candidates)) return null;
        foreach (var candidate in candidates)
            if (candidate.MatchesLayer(layer) && candidate.MatchesElement(element)) return candidate.Rule;
        return null;
    }

    /// <summary>Winning finish rule for one non-empty room finish value, or null.</summary>
    public MappingRule? MatchFinish(ElementDto room, RoomFinish finish, string value)
    {
        if (!_finishRules.TryGetValue(finish, out var candidates)) return null;
        foreach (var candidate in candidates)
        {
            var contains = candidate.Rule.MaterialContains;
            if (contains is not null && !value.Contains(contains, StringComparison.OrdinalIgnoreCase)) continue;
            if (candidate.MatchesElement(room)) return candidate.Rule;
        }
        return null;
    }

    private sealed class PreparedRule(MappingRule rule)
    {
        public MappingRule Rule { get; } = rule;
        private readonly string? _typeEquals = rule.TypeNameEquals?.Trim();

        public bool MatchesElement(ElementDto e)
        {
            if (_typeEquals is not null && !string.Equals(e.TypeName.Trim(), _typeEquals, StringComparison.OrdinalIgnoreCase))
                return false;
            if (Rule.TypeNameContains is not null && !e.TypeName.Contains(Rule.TypeNameContains, StringComparison.OrdinalIgnoreCase))
                return false;
            if (Rule.FamilyNameContains is not null && !e.FamilyName.Contains(Rule.FamilyNameContains, StringComparison.OrdinalIgnoreCase))
                return false;
            if (Rule.ParamKey is not null)
            {
                if (e.Params is null || !e.Params.TryGetValue(Rule.ParamKey, out var value)) return false;
                if (!string.Equals(value, Rule.ParamValue, StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        public bool MatchesLayer(LayerDto layer)
        {
            if (!layer.Material!.Contains(Rule.MaterialContains!, StringComparison.OrdinalIgnoreCase)) return false;
            return Rule.LayerFunction is null || string.Equals(layer.Function, Rule.LayerFunction, StringComparison.OrdinalIgnoreCase);
        }
    }
}

using CostLive.Contracts;

namespace CostLive.Engine;

/// <summary>Picks the winning mapping rule for an element (spec 02 §3).</summary>
public sealed class RuleMatcher
{
    private readonly Dictionary<string, PreparedRule[]> _byCategory;

    public RuleMatcher(IEnumerable<MappingRule> rules)
    {
        // Pre-sorted by priority, specificity, id: the first match is the winner.
        _byCategory = rules
            .OrderByDescending(r => r.Priority)
            .ThenByDescending(r => r.Specificity)
            .ThenBy(r => r.Id)
            .Select(r => new PreparedRule(r))
            .GroupBy(r => r.Rule.Category, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
    }

    public MappingRule? Match(ElementDto element)
    {
        if (!_byCategory.TryGetValue(element.Category, out var candidates)) return null;
        foreach (var candidate in candidates)
            if (candidate.Matches(element)) return candidate.Rule;
        return null;
    }

    private sealed class PreparedRule(MappingRule rule)
    {
        public MappingRule Rule { get; } = rule;
        private readonly string? _typeEquals = rule.TypeNameEquals?.Trim();

        public bool Matches(ElementDto e)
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
    }
}

namespace Mgr.Core.Ir;

/// <summary>État de résolution d'un accès. Tout ce qui n'est pas <see cref="Resolved"/> reste explicitement non résolu (R-08).</summary>
public enum Resolution
{
    Resolved,
    /// <summary>Le nom racine n'existe ni dans le programme, ni dans le contrôleur (ou l'AOI).</summary>
    UnknownRoot,
    /// <summary>Le membre n'existe pas dans le type connu.</summary>
    UnknownMember,
    /// <summary>Le type n'est pas modélisé (alias, structure prédéfinie hors TIMER, indices partiels, type inconnu...).</summary>
    UnanalyzedType
}

public sealed record TypeState(string? Type, string? Dimensions, Resolution Resolution);

/// <summary>
/// Table des symboles visibles depuis une routine : tags du contrôleur puis du programme (le programme masque le contrôleur),
/// ou, pour une AOI, ses paramètres et tags locaux uniquement. Les noms sont insensibles à la casse.
/// </summary>
public sealed class SymbolScope
{
    private readonly Dictionary<string, (string? Type, string? Dims)> _symbols = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, UdtInfo> _types = new(StringComparer.OrdinalIgnoreCase);

    // Structure prédéfinie TIMER (documentation Rockwell de TON, Studio 5000 v37 : EN/TT/DN BOOL ; PRE/ACC DINT).
    private static readonly Dictionary<string, string> TimerMembers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["EN"] = "BOOL", ["TT"] = "BOOL", ["DN"] = "BOOL", ["PRE"] = "DINT", ["ACC"] = "DINT"
    };

    private static readonly HashSet<string> IntegerTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "SINT", "INT", "DINT", "LINT"
    };

    public static SymbolScope ForRoutine(Inventory inventory, RoutineInfo routine)
    {
        var scope = new SymbolScope();
        foreach (UdtInfo u in inventory.UserTypes ?? Array.Empty<UdtInfo>())
            scope._types[u.Name] = u;

        AoiInfo? aoi = inventory.AddOnInstructions.FirstOrDefault(a => a.Name == routine.Owner);
        if (aoi is not null)
        {
            foreach (AoiParameter p in aoi.Parameters ?? Array.Empty<AoiParameter>())
                scope._symbols[p.Name] = (p.DataType, null);
            foreach (TagInfo t in aoi.LocalTags ?? Array.Empty<TagInfo>())
                scope.AddTag(t);
            return scope;
        }

        foreach (TagInfo t in inventory.ControllerTags ?? Array.Empty<TagInfo>())
            scope.AddTag(t);
        ProgramInfo? program = inventory.Programs.FirstOrDefault(p => p.Name == routine.Owner);
        if (program is not null)
        {
            foreach (TagInfo t in program.Tags ?? Array.Empty<TagInfo>())
                scope.AddTag(t); // masque un tag du contrôleur de même nom
        }
        return scope;
    }

    private void AddTag(TagInfo t)
    {
        // Un alias n'a pas de type propre : il reste non analysé tant que la cible n'est pas suivie.
        string? type = t.AliasFor is null ? t.DataType : null;
        _symbols[t.Name] = (type, NormalizeDims(t.Dimensions));
    }

    private static string? NormalizeDims(string? d) =>
        string.IsNullOrWhiteSpace(d) || d.Trim() == "0" ? null : d.Trim();

    public TypeState Lookup(string name)
    {
        if (!_symbols.TryGetValue(name, out var s))
            return new TypeState(null, null, Resolution.UnknownRoot);
        if (s.Type is null)
            return new TypeState(null, s.Dims, Resolution.UnanalyzedType);
        return new TypeState(s.Type, s.Dims, Resolution.Resolved);
    }

    public TypeState Member(TypeState state, string member)
    {
        if (state.Resolution != Resolution.Resolved) return state;
        if (state.Dimensions is not null || state.Type is null)
            return new TypeState(null, null, Resolution.UnanalyzedType); // tableau non indexé

        string type = state.Type;
        if (_types.TryGetValue(type, out UdtInfo? udt))
        {
            UdtMember? m = udt.Members.FirstOrDefault(x => string.Equals(x.Name, member, StringComparison.OrdinalIgnoreCase));
            if (m is null) return new TypeState(null, null, Resolution.UnknownMember);
            return new TypeState(m.DataType, NormalizeDims(m.Dimension), Resolution.Resolved);
        }
        if (string.Equals(type, "TIMER", StringComparison.OrdinalIgnoreCase))
        {
            return TimerMembers.TryGetValue(member, out string? mt)
                ? new TypeState(mt, null, Resolution.Resolved)
                : new TypeState(null, null, Resolution.UnknownMember);
        }
        if (IntegerTypes.Contains(type) && member.Length > 0 && member.All(char.IsAsciiDigit))
            return new TypeState("BOOL", null, Resolution.Resolved); // accès à un bit

        return new TypeState(null, null, Resolution.UnanalyzedType);
    }

    public TypeState Index(TypeState state, int indexCount)
    {
        if (state.Resolution != Resolution.Resolved) return state;
        if (state.Dimensions is null)
            return new TypeState(null, null, Resolution.UnanalyzedType);
        int dims = state.Dimensions.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).Length;
        return indexCount == dims
            ? new TypeState(state.Type, null, Resolution.Resolved)
            : new TypeState(null, null, Resolution.UnanalyzedType); // indices partiels : non modélisé
    }
}

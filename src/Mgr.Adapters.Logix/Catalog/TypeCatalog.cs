using System.Text.Json;

namespace Mgr.Adapters.Logix.Catalog;

public sealed record InstructionInfo(string Name, string Category, string? Return);

/// <summary>Instruction ladder : arité attendue (Max = null : illimitée) et type imposé du premier opérande, si connu.</summary>
public sealed record RllInstructionInfo(string Name, string Category, int MinArity, int? MaxArity, string? Operand0Type);

/// <summary>Catalogue de types et d'instructions chargé depuis des données embarquées (pas codé en dur).</summary>
public sealed class TypeCatalog
{
    public IReadOnlySet<string> Elementary { get; }
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Structures { get; }
    public IReadOnlyDictionary<string, InstructionInfo> Instructions { get; }
    public IReadOnlyDictionary<string, RllInstructionInfo> RllInstructions { get; }
    public IReadOnlySet<string> FbdBlocks { get; }

    private TypeCatalog(IReadOnlySet<string> e, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> s, IReadOnlyDictionary<string, InstructionInfo> i, IReadOnlyDictionary<string, RllInstructionInfo> r, IReadOnlySet<string> fbd)
    {
        FbdBlocks = fbd; Elementary = e; Structures = s; Instructions = i; RllInstructions = r;
    }

    private static readonly Lazy<TypeCatalog> LogixLazy = new(() => Load("Mgr.Adapters.Logix.Catalog.logix-types.json"));
    public static TypeCatalog Logix => LogixLazy.Value;

    private static TypeCatalog Load(string resource)
    {
        using var stream = typeof(TypeCatalog).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"ressource absente : {resource}");
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        var cmp = StringComparer.OrdinalIgnoreCase;

        var elem = new HashSet<string>(root.GetProperty("elementaires").EnumerateArray().Select(x => x.GetString()!), cmp);
        var structs = new Dictionary<string, IReadOnlyDictionary<string, string>>(cmp);
        foreach (var s in root.GetProperty("structures").EnumerateObject())
            structs[s.Name] = s.Value.EnumerateObject().ToDictionary(m => m.Name, m => m.Value.GetString()!, cmp);
        var instr = new Dictionary<string, InstructionInfo>(cmp);
        foreach (var i in root.GetProperty("instructions").EnumerateObject())
        {
            var ret = i.Value.GetProperty("retour");
            instr[i.Name] = new InstructionInfo(i.Name, i.Value.GetProperty("categorie").GetString()!,
                ret.ValueKind == JsonValueKind.Null ? null : ret.GetString());
        }
        var rll = new Dictionary<string, RllInstructionInfo>(cmp);
        foreach (var i in root.GetProperty("instructions_rll").EnumerateObject())
        {
            var v = i.Value;
            var max = v.GetProperty("arite_max");
            rll[i.Name] = new RllInstructionInfo(i.Name, v.GetProperty("categorie").GetString()!, v.GetProperty("arite_min").GetInt32(),
                max.ValueKind == JsonValueKind.Null ? null : max.GetInt32(),
                v.TryGetProperty("operande0", out var o) ? o.GetString() : null);
        }
        var fbd = new HashSet<string>(root.GetProperty("blocs_fbd").EnumerateArray().Select(x => x.GetString()!), cmp);
        return new TypeCatalog(elem, structs, instr, rll, fbd);
    }
}

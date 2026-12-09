using System.Text.Json;

namespace Mgr.Adapters.Logix.Catalog;

public sealed record InstructionInfo(string Name, string Category, string? Return);

/// <summary>Catalogue de types et d'instructions chargé depuis des données embarquées (pas codé en dur).</summary>
public sealed class TypeCatalog
{
    public IReadOnlySet<string> Elementary { get; }
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Structures { get; }
    public IReadOnlyDictionary<string, InstructionInfo> Instructions { get; }

    private TypeCatalog(IReadOnlySet<string> e, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> s, IReadOnlyDictionary<string, InstructionInfo> i)
    {
        Elementary = e; Structures = s; Instructions = i;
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
        return new TypeCatalog(elem, structs, instr);
    }
}

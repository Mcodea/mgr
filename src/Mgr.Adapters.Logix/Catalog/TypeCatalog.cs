using System.Text.Json;

namespace Mgr.Adapters.Logix.Catalog;

public sealed record InstructionInfo(string Name, string Category, string? Return);

/// <summary>Instruction ladder : arité attendue (Max = null : illimitée) et type imposé du premier opérande, si connu.</summary>
/// <summary>Instruction documentée par RM014 (table Neutral Text Format) : existence, forme et nombre d'opérandes seulement. <c>Operands</c> = null : forme sans liste d'opérandes (opérateur, construction).</summary>
public sealed record DocInstruction(string Name, string Form, int? Operands, int Page);

/// <summary>Bloc FBD documenté (RM014 p. 248-255) ; <c>DefaultPins</c> = broches visibles par défaut (PAS la liste complète des broches), null si le texte du manuel est illisible.</summary>
public sealed record DocFbdBlock(string Name, IReadOnlyList<string>? DefaultPins, int Page);

public sealed record RllInstructionInfo(string Name, string Category, int MinArity, int? MaxArity, string? Operand0Type);

/// <summary>Catalogue de types et d'instructions chargé depuis des données embarquées (pas codé en dur).</summary>
public sealed class TypeCatalog
{
    public IReadOnlySet<string> Elementary { get; }
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Structures { get; }
    public IReadOnlyDictionary<string, InstructionInfo> Instructions { get; }
    public IReadOnlyDictionary<string, RllInstructionInfo> RllInstructions { get; }
    public IReadOnlySet<string> FbdBlocks { get; }
    /// <summary>Instructions ladder documentées par RM014 (nombre d'opérandes exact, hors JSR/SBR/RET à liste variable).</summary>
    public IReadOnlyDictionary<string, DocInstruction> DocRll { get; private init; } = new Dictionary<string, DocInstruction>();
    /// <summary>Nouveaux mnémoniques ladder (v36+) -> ancien nom du catalogue. Source partielle, voir logix-types.json.</summary>
    public IReadOnlyDictionary<string, string> RllRenamedV36 { get; private init; } = new Dictionary<string, string>();
    /// <summary>Ancien mnémonique (v35-) -> nouveau (v36+).</summary>
    public IReadOnlyDictionary<string, string> RenamedOldToNew { get; private init; } = new Dictionary<string, string>();
    /// <summary>Version de Logix Designer à partir de laquelle les nouveaux mnémoniques sont utilisés (36).</summary>
    public int RenameVersion { get; private init; } = 36;

    /// <summary>
    /// Identité interne commune d'un mnémonique : l'ancien nom pour une paire renommée (« MOVE » et « MOV » → « MOV »), sinon le nom lui-même.
    /// Hypothèse de travail « même instruction renommée » : l'équivalence sémantique (signature, types, effets, limites) n'est PAS vérifiée.
    /// </summary>
    public string SemanticIdentity(string mnemonic) =>
        RllRenamedV36.TryGetValue(mnemonic, out var old) ? old.ToUpperInvariant() : mnemonic.ToUpperInvariant();

    public IReadOnlyDictionary<string, DocFbdBlock> DocFbd { get; private init; } = new Dictionary<string, DocFbdBlock>();
    /// <summary>Instructions ST documentées par RM014 (forme « appel » ou « fonction » : liste d'opérandes ; opérateurs et constructions : voir Form).</summary>
    public IReadOnlyDictionary<string, DocInstruction> DocSt { get; private init; } = new Dictionary<string, DocInstruction>();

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
        var docRll = new Dictionary<string, DocInstruction>(cmp);
        var docSt = new Dictionary<string, DocInstruction>(cmp);
        if (root.TryGetProperty("documentees_rm014", out var docRm))
        {
            foreach (var i in docRm.GetProperty("rll").EnumerateObject())
                docRll[i.Name] = new DocInstruction(i.Name, "ladder", i.Value.GetProperty("operandes").GetInt32(), i.Value.GetProperty("page").GetInt32());
            foreach (var i in docRm.GetProperty("st").EnumerateObject())
            {
                var o = i.Value.GetProperty("operandes");
                docSt[i.Name] = new DocInstruction(i.Name, i.Value.GetProperty("forme").GetString()!, o.ValueKind == JsonValueKind.Null ? null : o.GetInt32(), i.Value.GetProperty("page").GetInt32());
            }
        }
        var docFbd = new Dictionary<string, DocFbdBlock>(cmp);
        if (root.TryGetProperty("documentees_rm014", out var docRm2) && docRm2.TryGetProperty("fbd", out var fb))
            foreach (var b in fb.EnumerateObject())
            {
                var pins = b.Value.GetProperty("broches_par_defaut");
                docFbd[b.Name] = new DocFbdBlock(b.Name, pins.ValueKind == JsonValueKind.Null ? null : pins.EnumerateArray().Select(x => x.GetString()!).ToList(), b.Value.GetProperty("page").GetInt32());
            }
        var renames = root.TryGetProperty("renommages_v36", out var rn0)
            ? rn0.GetProperty("table").EnumerateArray().Select(x => (Old: x.GetProperty("ancien").GetString()!, New: x.GetProperty("nouveau").GetString()!)).ToList()
            : [];
        return new TypeCatalog(elem, structs, instr, rll, fbd) { DocRll = docRll, DocSt = docSt, DocFbd = docFbd,
            RllRenamedV36 = renames.ToDictionary(x => x.New, x => x.Old, cmp), RenamedOldToNew = renames.ToDictionary(x => x.Old, x => x.New, cmp),
            RenameVersion = root.TryGetProperty("renommages_v36", out var rv) ? rv.GetProperty("version_changement").GetInt32() : 36};
    }
}

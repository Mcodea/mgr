using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mgr.Adapters.Logix.Catalog;

/// <summary>Source documentaire du référentiel (édition, empreinte du PDF, origine de la copie).</summary>
public sealed record SemanticSource(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("edition")] string Edition,
    [property: JsonPropertyName("sha256_pdf")] string Sha256Pdf,
    [property: JsonPropertyName("origine")] string Origin);

public sealed record SemanticEffect(
    [property: JsonPropertyName("effet")] string Effect,
    [property: JsonPropertyName("cible")] string Target);

/// <summary>
/// Action documentée d'une condition d'exécution, reformulée en code + paramètres (AUCUNE phrase du manuel : décision D-11).
/// <c>Code</c> = <c>non_reformule</c> : l'information n'est pas recopiée, <c>Reference</c> renvoie à la page ; la traiter comme NON SPÉCIFIÉE.
/// </summary>
public sealed record SemanticAction(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("effets")] IReadOnlyList<SemanticEffect>? Effects,
    [property: JsonPropertyName("cible")] string? Target,
    [property: JsonPropertyName("source")] string? Source,
    [property: JsonPropertyName("formule")] string? Formula,
    [property: JsonPropertyName("fragment")] string? Fragment,
    [property: JsonPropertyName("vers")] string? SeeTarget,
    [property: JsonPropertyName("table")] string? SeeTable,
    [property: JsonPropertyName("a_reformuler")] bool? NeedsRewording,
    [property: JsonPropertyName("reference")] string? Reference);

public sealed record SemanticExecRow(
    [property: JsonPropertyName("condition")] string Condition,
    [property: JsonPropertyName("actions")] IReadOnlyList<SemanticAction> Actions);

/// <summary>
/// Opérande ou membre documenté (sans description du manuel). <c>Role</c> : « entree », « sortie », « entree_sortie » ou null (indéterminé).
/// <c>RoleBasis</c> : « table_manuel » (structure Input/Output du manuel), « nom_operande » ou « description_reformulee » (heuristique prudente, non relue).
/// </summary>
public sealed record SemanticOperand(
    [property: JsonPropertyName("nom")] string Name,
    [property: JsonPropertyName("types")] IReadOnlyList<string> Types,
    [property: JsonPropertyName("format")] string? Format,
    [property: JsonPropertyName("role")] string? Role,
    [property: JsonPropertyName("role_base")] string? RoleBasis,
    [property: JsonPropertyName("groupe")] string? Group,
    [property: JsonPropertyName("langage")] string? Language);

/// <summary>Défaut documenté. <c>Condition</c> null + <c>NeedsRewording</c> : condition non recopiée (prose), voir <c>Reference</c>.</summary>
public sealed record SemanticFault(
    [property: JsonPropertyName("condition")] string? Condition,
    [property: JsonPropertyName("type")] int Type,
    [property: JsonPropertyName("code")] int Code,
    [property: JsonPropertyName("a_reformuler")] bool? NeedsRewording,
    [property: JsonPropertyName("reference")] string? Reference);

/// <summary>Contenu documenté d'une instruction dans UNE édition de manuel.</summary>
public sealed record SemanticEdition(
    [property: JsonPropertyName("page")] int? Page,
    [property: JsonPropertyName("titre")] string Title,
    [property: JsonPropertyName("mnemoniques")] IReadOnlyList<string> Mnemonics,
    [property: JsonPropertyName("langages_listes")] IReadOnlyList<string> ListedLanguages,
    [property: JsonPropertyName("non_disponible")] IReadOnlyList<string> UnavailableIn,
    [property: JsonPropertyName("drapeaux_math")] string? MathFlags,
    [property: JsonPropertyName("operandes")] IReadOnlyDictionary<string, IReadOnlyList<SemanticOperand>> Operands,
    [property: JsonPropertyName("membres")] IReadOnlyList<SemanticOperand> Members,
    [property: JsonPropertyName("execution")] IReadOnlyDictionary<string, IReadOnlyList<SemanticExecRow>> Execution,
    [property: JsonPropertyName("defauts")] IReadOnlyList<SemanticFault> Faults,
    [property: JsonPropertyName("controle_rm014")] string? CrossCheckRm014);

public sealed record SemanticEditionDiff(
    [property: JsonPropertyName("entre")] IReadOnlyList<string> Between,
    [property: JsonPropertyName("aspect")] string Aspect);

public sealed record SemanticEntry(
    [property: JsonPropertyName("editions")] IReadOnlyDictionary<string, SemanticEdition> Editions,
    [property: JsonPropertyName("ecarts_editions")] SemanticDiffs? EditionDiffs);

public sealed record SemanticDiffs(
    [property: JsonPropertyName("statut")] string Status,
    [property: JsonPropertyName("liste")] IReadOnlyList<SemanticEditionDiff> List);

/// <summary>
/// Référentiel sémantique des instructions Logix, extrait automatiquement de manuels Rockwell (voir docs/REFERENTIEL_SEMANTIQUE.md).
/// Niveau : DOCUMENTÉ PAR LE CONSTRUCTEUR, extraction non relue humainement. Aucune qualification fonctionnelle.
/// Les comportements non écrits dans les tables extraites (limites, rôles ladder) restent absents : ne jamais les combler par déduction.
/// </summary>
public sealed class SemanticCatalog
{
    public string Version { get; }
    public string Status { get; }
    public IReadOnlyList<SemanticSource> Sources { get; }
    public IReadOnlyDictionary<string, SemanticEntry> Instructions { get; }

    private SemanticCatalog(string version, string status, IReadOnlyList<SemanticSource> sources, IReadOnlyDictionary<string, SemanticEntry> instructions)
    { Version = version; Status = status; Sources = sources; Instructions = instructions; }

    private static readonly Lazy<SemanticCatalog> Lazy = new(Load);
    public static SemanticCatalog Logix => Lazy.Value;

    private sealed record Root(
        [property: JsonPropertyName("version_referentiel")] string Version,
        [property: JsonPropertyName("statut")] string Status,
        [property: JsonPropertyName("sources")] List<SemanticSource> Sources,
        [property: JsonPropertyName("instructions")] Dictionary<string, SemanticEntry> Instructions);

    private static SemanticCatalog Load()
    {
        using var s = typeof(SemanticCatalog).Assembly.GetManifestResourceStream("Mgr.Adapters.Logix.Catalog.logix-semantique.json")
            ?? throw new InvalidOperationException("ressource logix-semantique.json absente");
        var root = JsonSerializer.Deserialize<Root>(s) ?? throw new InvalidOperationException("logix-semantique.json illisible");
        return new SemanticCatalog(root.Version, root.Status, root.Sources, new Dictionary<string, SemanticEntry>(root.Instructions, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Recherche par mnémonique, ancien ou nouveau (renommages v36 du TypeCatalog). Retourne null si le référentiel ne documente pas l'instruction :
    /// une instruction absente n'est PAS « sans effet », elle est « non documentée par les manuels chargés ».
    /// </summary>
    public SemanticEntry? Find(string mnemonic)
    {
        if (Instructions.TryGetValue(mnemonic, out var e)) return e;
        var cat = TypeCatalog.Logix;
        if (cat.RenamedOldToNew.TryGetValue(mnemonic, out var neu) && Instructions.TryGetValue(neu, out e)) return e;
        if (cat.RllRenamedV36.TryGetValue(mnemonic, out var old) && Instructions.TryGetValue(old, out e)) return e;
        return null;
    }

    /// <summary>Édition la plus récente disponible (RM018B avant RM006Q avant RM003Z), ou une édition précise.</summary>
    public static SemanticEdition? Edition(SemanticEntry entry, string? editionId = null)
    {
        if (editionId is not null) return entry.Editions.GetValueOrDefault(editionId);
        foreach (var id in new[] { "RM018B", "RM006Q", "RM003Z" })
            if (entry.Editions.TryGetValue(id, out var ed)) return ed;
        return entry.Editions.Values.FirstOrDefault();
    }

    /// <summary>Lignes d'exécution documentées pour une condition (« Prescan », « Postscan »…), dans un langage donné (« Ladder Diagram », « FBD Block »…).</summary>
    public static IReadOnlyList<SemanticExecRow> ExecutionRows(SemanticEdition ed, string language, string conditionPrefix) =>
        ed.Execution.TryGetValue(language, out var rows)
            ? rows.Where(r => r.Condition.StartsWith(conditionPrefix, StringComparison.OrdinalIgnoreCase)).ToList()
            : [];
}

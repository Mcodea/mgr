namespace Mgr.Core.Inventory;

/// <summary>Statut d'un objet de l'inventaire (EX-IMP-02). Aucun objet n'est omis.</summary>
public static class InventoryStatus
{
    /// <summary>Lu et représenté dans l'IR sans élément INCONNU.</summary>
    public const string Analysed = "ANALYSE";
    /// <summary>Lu et représenté, mais contient des éléments INCONNU motivés.</summary>
    public const string Partial = "ANALYSE_PARTIELLE";
    /// <summary>Présent, conservé, non analysé (langage ou domaine non encore pris en charge, contenu protégé).</summary>
    public const string Opaque = "OPAQUE";
    /// <summary>Hors périmètre V1 (Safety, Motion…) : inventorié, jamais migré (R-07).</summary>
    public const string OutOfScope = "HORS_PERIMETRE";
    /// <summary>Non reconnu par l'adaptateur (R-08).</summary>
    public const string Unknown = "INCONNU";
}

public sealed record InventoryEntry(string Kind, string Name, string Status, string? Reason, string Origin);

public sealed record InstructionUsage(string Name, string Kind, int Occurrences, string SemanticStatus);

public sealed record Inventory(
    IReadOnlyList<InventoryEntry> Entries,
    IReadOnlyList<InstructionUsage> Instructions)
{
    public IReadOnlyDictionary<string, int> CountByStatus =>
        Entries.GroupBy(e => e.Status).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count());
}

using Mgr.Core.Ir;

namespace Mgr.Core.Adapters;

/// <summary>Capacités déclarées par un adaptateur source (EX-ARC-03). Le noyau choisit par capacités (R-09).</summary>
public sealed record AdapterCapabilities(
    string Family,
    string AdapterVersion,
    IReadOnlyList<string> Formats,
    IReadOnlyList<string> AnalysedLanguages,
    IReadOnlyList<string> OpaqueLanguages,
    string QualificationLevel);

public sealed record AdapterImportResult(IrProject Ir, Inventory.Inventory Inventory, Equivalence.AccessAnalysis? Accesses = null);

public interface ISourceAdapter
{
    AdapterCapabilities Capabilities { get; }

    /// <summary>Indique si l'adaptateur reconnaît le contenu (examen de l'en-tête, pas de l'extension seule).</summary>
    bool CanRead(ReadOnlySpan<byte> head);

    AdapterImportResult Import(byte[] content, string displayPath);
}

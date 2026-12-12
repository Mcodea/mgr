using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Migration;

/// <summary>Brouillon documentaire. Les déclarations sont celles de la source ; leur représentation cible reste à établir.</summary>
public sealed record TargetPlan(
    SourceFingerprint Source, string TargetProfile, SourceDeclarations SourceStructure,
    IReadOnlyList<StCallOccurrence> StCalls, IReadOnlyList<PlanIssue> Issues,
    IReadOnlyList<IrDiagnostic> SourceDiagnostics, Inventory.Inventory SourceInventory)
{
    public string SchemaVersion => "1";
    public string Status => "BLOQUE";
    public string StCallScope => "Appels représentés dans les corps disponibles des routines ST de programmes et d’AOI. Le ST incorporé aux graphes est exclu du relevé.";
    public string Reason => "Aucune règle de conversion démontrée pour le profil demandé.";
    public string DeclarationMappingStatus => "NON_DETERMINE";
}

public sealed record SourceDeclarations(
    string IrVersion, string SourceFamily, string Controller, string? ProcessorType, string? SoftwareRevision,
    IReadOnlyList<IrStructType> Types, IReadOnlyList<IrVariable> Globals,
    IReadOnlyList<SourceProgram> Programs, IReadOnlyList<SourceAoi> Aois,
    IReadOnlyList<IrTask> Tasks, IrRedundancy? Redundancy);

public sealed record SourceProgram(string Name, string? MainRoutine, IReadOnlyList<IrVariable> Variables, IReadOnlyList<SourceRoutine> Routines);
public sealed record SourceAoi(string Name, string? Revision, IReadOnlyList<IrVariable> Parameters, IReadOnlyList<IrVariable> Locals, IReadOnlyList<SourceRoutine> Routines);
public sealed record SourceRoutine(string Name, string Language, string Status, string? Reason);

/// <summary>Une occurrence dans l'IR ST, en ordre de parcours syntaxique (pas un ordre d'exécution).</summary>
public sealed record StCallOccurrence(SrcRef Src, string Name, string Kind, IReadOnlyList<string> SourceReferences)
{
    public string Status => "NON_MIGRABLE_AUTOMATIQUEMENT";
}

public sealed record PlanIssue(string Code, string Message, string Container, string Routine,
    SrcRef? Src = null, string? SourceText = null);

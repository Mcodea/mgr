namespace Mgr.Core;

/// <summary>Une routine : programme parent (ou AOI), nom et langage tels que déclarés dans la source.</summary>
public sealed record RoutineInfo(string Owner, string Name, string Language);

public sealed record ProgramInfo(string Name, int TagCount, IReadOnlyList<RoutineInfo> Routines);

public sealed record AoiInfo(string Name, IReadOnlyList<RoutineInfo> Routines);

public sealed record TaskInfo(string Name, string Type, string? Priority, IReadOnlyList<string> ScheduledPrograms);

/// <summary>
/// Inventaire des faits extraits d'un L5X. Ne contient aucune inférence (EX-IMP-03).
/// <see cref="UnknownElements"/> liste ce qui n'est pas interprété : jamais transformé en valeur par défaut (R-08).
/// <see cref="SafetyObjects"/> liste les objets de sécurité détectés : isolés, jamais migrés (R-07).
/// </summary>
public sealed record Inventory(
    string? ControllerName,
    string? ProcessorType,
    string? SoftwareRevision,
    string? SchemaRevision,
    IReadOnlyList<string> DataTypes,
    IReadOnlyList<AoiInfo> AddOnInstructions,
    IReadOnlyList<ProgramInfo> Programs,
    IReadOnlyList<TaskInfo> Tasks,
    int ControllerTagCount,
    int ModuleCount,
    IReadOnlyList<string> UnknownElements,
    IReadOnlyList<string> SafetyObjects);

public sealed record ImportResult(string Sha256, long SizeBytes, Inventory Inventory);

namespace Mgr.Core;

/// <summary>Une ligne de code ST telle que lue (texte exact, indentation comprise). <paramref name="XmlLine"/> = ligne dans le fichier source (source map, EX-IR-05).</summary>
public sealed record StLine(int Number, string Text, int XmlLine);

/// <summary>Un échelon LD (RLL) : texte brut de l'échelon, non interprété. <paramref name="XmlLine"/> = ligne dans le fichier source.</summary>
public sealed record Rung(int Number, string Type, string Text, string? Comment, int XmlLine);

/// <summary>
/// Une routine : programme parent (ou AOI), nom et langage déclarés dans la source.
/// <see cref="StLines"/> n'est renseigné que pour ST, <see cref="Rungs"/> que pour RLL ; null = contenu non analysé (signalé dans UnknownElements).
/// </summary>
public sealed record RoutineInfo(
    string Owner,
    string Name,
    string Language,
    IReadOnlyList<StLine>? StLines = null,
    IReadOnlyList<Rung>? Rungs = null);

/// <summary>Un tag déclaré. <see cref="DataType"/> est null pour un alias (voir <see cref="AliasFor"/>). <see cref="Dimensions"/> : ex. « 10 » ou « 3 4 », null si non tableau.</summary>
public sealed record TagInfo(string Name, string TagType, string? DataType, string? Dimensions, string? AliasFor);

public sealed record UdtMember(string Name, string DataType, string? Dimension, bool Hidden);

public sealed record UdtInfo(string Name, IReadOnlyList<UdtMember> Members);

public sealed record AoiParameter(string Name, string? DataType, string? Usage);

public sealed record ProgramInfo(string Name, int TagCount, IReadOnlyList<RoutineInfo> Routines,
    IReadOnlyList<TagInfo>? Tags = null);

public sealed record AoiInfo(string Name, IReadOnlyList<RoutineInfo> Routines,
    IReadOnlyList<AoiParameter>? Parameters = null, IReadOnlyList<TagInfo>? LocalTags = null);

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
    IReadOnlyList<string> SafetyObjects,
    IReadOnlyList<UdtInfo>? UserTypes = null,
    IReadOnlyList<TagInfo>? ControllerTags = null);

public sealed record ImportResult(string Sha256, long SizeBytes, Inventory Inventory);

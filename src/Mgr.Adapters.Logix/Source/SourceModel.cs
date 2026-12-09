namespace Mgr.Adapters.Logix.Source;

/// <summary>Couche (a) : modèle source fidèle au L5X. Tous les attributs XML sont conservés.</summary>
public sealed record XmlOrigin(string Path, int Line, int Column);

public sealed record ControllerInfo(
    string Name,
    string? ProcessorType,
    string? SoftwareRevision,
    string? Description,
    IReadOnlyDictionary<string, string> Attributes,
    XmlOrigin Origin);

public sealed record MemberDef(
    string Name,
    string DataType,
    string Dimension,
    bool Hidden,
    string? Target,
    int? BitNumber,
    string? Description,
    IReadOnlyDictionary<string, string> Attributes,
    XmlOrigin Origin);

public sealed record DataTypeDef(
    string Name,
    string? Class,
    string? Description,
    IReadOnlyList<MemberDef> Members,
    IReadOnlyDictionary<string, string> Attributes,
    XmlOrigin Origin);

public sealed record TagDef(
    string Name,
    string Scope,
    string TagType,
    string? DataType,
    string? Dimensions,
    string? AliasFor,
    string? Usage,
    bool Required,
    bool Visible,
    string? Description,
    IReadOnlyDictionary<string, string> Attributes,
    XmlOrigin Origin);

public sealed record StLine(int Number, string Text);

public sealed record RoutineDef(
    string Name,
    string Type,
    string Container,
    string? Description,
    IReadOnlyList<StLine>? StLines,
    IReadOnlyDictionary<string, string> Attributes,
    XmlOrigin Origin);

public sealed record AoiDef(
    string Name,
    string? Revision,
    string? Description,
    IReadOnlyList<TagDef> Parameters,
    IReadOnlyList<TagDef> LocalTags,
    IReadOnlyList<RoutineDef> Routines,
    IReadOnlyDictionary<string, string> Attributes,
    XmlOrigin Origin);

public sealed record ProgramDef(
    string Name,
    string? MainRoutineName,
    string? Class,
    string? Description,
    IReadOnlyList<TagDef> Tags,
    IReadOnlyList<RoutineDef> Routines,
    IReadOnlyDictionary<string, string> Attributes,
    XmlOrigin Origin);

public sealed record TaskDef(
    string Name,
    string? Type,
    string? Class,
    IReadOnlyList<string> ScheduledPrograms,
    IReadOnlyDictionary<string, string> Attributes,
    XmlOrigin Origin);

/// <summary>Élément présent dans le fichier mais non analysé (opaque, hors périmètre ou inconnu). R-08 : jamais ignoré.</summary>
public sealed record OtherElement(string ElementName, string? Name, string Category, string Reason, XmlOrigin Origin);

public sealed record SourceProject(
    string? SchemaRevision,
    string? SoftwareRevision,
    string? TargetType,
    ControllerInfo Controller,
    IReadOnlyList<DataTypeDef> DataTypes,
    IReadOnlyList<AoiDef> AddOnInstructions,
    IReadOnlyList<TagDef> ControllerTags,
    IReadOnlyList<ProgramDef> Programs,
    IReadOnlyList<TaskDef> Tasks,
    IReadOnlyList<OtherElement> OtherElements);

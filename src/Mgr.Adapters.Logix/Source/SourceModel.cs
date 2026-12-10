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

/// <summary>Donnée brute d'un tag (valeur initiale, valeur par défaut) conservée telle quelle, sans interprétation.</summary>
public sealed record TagData(string Element, string? Format, string Raw);

/// <summary>Commentaire d'opérande (ex. « .Marche ») conservé tel quel.</summary>
public sealed record OperandComment(string Operand, string Text);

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
    IReadOnlyList<TagData> Data,
    IReadOnlyList<OperandComment> Comments,
    IReadOnlyDictionary<string, string> Attributes,
    XmlOrigin Origin);

public sealed record StLine(int Number, string Text);

/// <summary>Rung RLL tel que lu : texte brut conservé sans interprétation.</summary>
public sealed record RungDef(int Number, string? Type, string? Comment, string Text, IReadOnlyDictionary<string, string> Attributes, XmlOrigin Origin);

/// <summary>Élément d'une feuille FBD (IRef, ORef, Block, Wire, ICon, OCon) : attributs conservés intégralement.</summary>
public sealed record FbdElementDef(string Kind, IReadOnlyDictionary<string, string> Attributes, XmlOrigin Origin, IReadOnlyList<FbdElementDef>? Children = null);

public sealed record FbdSheetDef(int Number, IReadOnlyList<FbdElementDef> Elements, IReadOnlyDictionary<string, string> Attributes, XmlOrigin Origin, string? Name = null);

/// <summary>Élément du graphe SFC (Step, Tran, Branch, Leg, DirectedLink, Stop) : attributs conservés intégralement. <c>ParentId</c> : ID de la branche pour une jambe.</summary>
public sealed record SfcElementDef(string Kind, string? ParentId, IReadOnlyDictionary<string, string> Attributes, XmlOrigin Origin, IReadOnlyList<SfcPartDef>? Parts = null);

/// <summary>
/// Sous-élément documenté d'un élément SFC (1756-RM014, chap. 11) : Preset/LimitHigh/LimitLow/Action (étape), Body/Preset (action),
/// Condition (transition), Text (zone de texte). <c>Lines</c> : lignes ST telles que lues ; <c>Text</c> : texte brut d'une zone de texte.
/// </summary>
public sealed record SfcPartDef(string Role, IReadOnlyDictionary<string, string> Attributes, IReadOnlyList<StLine>? Lines, string? Text, XmlOrigin Origin, IReadOnlyList<SfcPartDef>? Children = null);

public sealed record RoutineDef(
    string Name,
    string Type,
    string Container,
    string? Description,
    IReadOnlyList<StLine>? StLines,
    string? RawContent,
    IReadOnlyList<RungDef>? Rungs,
    IReadOnlyList<FbdSheetDef>? Sheets,
    IReadOnlyList<SfcElementDef>? SfcElements,
    IReadOnlyDictionary<string, string> Attributes,
    XmlOrigin Origin);

public sealed record AoiDef(
    string Name,
    string? Revision,
    string? Description,
    IReadOnlyDictionary<string, string> Texts,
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
    string? Description,
    IReadOnlyList<string> ScheduledPrograms,
    IReadOnlyDictionary<string, string> Attributes,
    XmlOrigin Origin);

/// <summary>Élément présent dans le fichier mais non analysé (opaque, hors périmètre ou inconnu), conservé brut (<c>Raw</c>). R-08 : jamais ignoré.</summary>
public sealed record OtherElement(string ElementName, string? Name, string Category, string Reason, XmlOrigin Origin, string Raw);

public sealed record SourceProject(
    IReadOnlyDictionary<string, string> RootAttributes,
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

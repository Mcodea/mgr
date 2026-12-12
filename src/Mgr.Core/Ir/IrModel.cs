using System.Text.Json.Serialization;

namespace Mgr.Core.Ir;

/// <summary>Référence vers la source : conteneur (Program:X / AOI:Y), routine, ligne L5X (ST), colonne. En RLL : Rung = numéro du rung, Line = 0 (sans objet), Column = décalage de caractère (base 1) dans le texte du rung.</summary>
public sealed record SrcRef(string Container, string Routine, int Line, int Column, int? Rung = null, int? Sheet = null, string? ElementId = null);

/// <summary>Type IR. <c>Kind</c> ∈ ELEMENTAIRE, STRUCTURE, AOI, TABLEAU, LITTERAL, INCONNU. Un type INCONNU porte sa raison (R-08).</summary>
public sealed record IrType(string Name, string Kind, string? Reason = null, IrType? Element = null)
{
    public const string Elementary = "ELEMENTAIRE";
    public const string Structure = "STRUCTURE";
    public const string Aoi = "AOI";
    public const string Literal = "LITTERAL";
    public const string Array = "TABLEAU";
    public const string UnknownKind = "INCONNU";

    public static IrType Unknown(string reason) => new("INCONNU", UnknownKind, reason);
    public static readonly IrType Bool = new("BOOL", Elementary);
    public static readonly IrType AnyInt = new("ANY_INT", Literal);
    public static readonly IrType AnyReal = new("ANY_REAL", Literal);
    public static readonly IrType AnyString = new("ANY_STRING", Literal);
    [JsonIgnore] public bool IsUnknown => Kind == UnknownKind;
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "noeud")]
[JsonDerivedType(typeof(IrLiteral), "litteral")]
[JsonDerivedType(typeof(IrVarRef), "variable")]
[JsonDerivedType(typeof(IrMember), "membre")]
[JsonDerivedType(typeof(IrBit), "bit")]
[JsonDerivedType(typeof(IrBitVar), "bit_variable")]
[JsonDerivedType(typeof(IrIndex), "index")]
[JsonDerivedType(typeof(IrUnary), "unaire")]
[JsonDerivedType(typeof(IrBinary), "binaire")]
[JsonDerivedType(typeof(IrCall), "appel")]
[JsonDerivedType(typeof(IrOmitted), "omis")]
public abstract record IrExpr(IrType Type, SrcRef Src);

public sealed record IrLiteral(IrType Type, SrcRef Src, string Text) : IrExpr(Type, Src);
/// <summary>Référence résolue : <c>Declaration</c> = portée de déclaration (ex. « Program:Pompage », « Controller », « AOI:X/parametre »).</summary>
public sealed record IrVarRef(IrType Type, SrcRef Src, string Name, string? Declaration, string? AliasFor) : IrExpr(Type, Src);
public sealed record IrMember(IrType Type, SrcRef Src, IrExpr Target, string Member) : IrExpr(Type, Src);
/// <summary>Argument omis dans un appel ; son type est INCONNU (la valeur par défaut des paramètres optionnels n'est pas spécifiée).</summary>
public sealed record IrOmitted(IrType Type, SrcRef Src) : IrExpr(Type, Src);
public sealed record IrBit(IrType Type, SrcRef Src, IrExpr Target, int Bit) : IrExpr(Type, Src);
/// <summary>Accès à un bit dont le numéro est une expression (<c>tag.[indice]</c>).</summary>
public sealed record IrBitVar(IrType Type, SrcRef Src, IrExpr Target, IrExpr Index) : IrExpr(Type, Src);
public sealed record IrIndex(IrType Type, SrcRef Src, IrExpr Target, IReadOnlyList<IrExpr> Indices) : IrExpr(Type, Src);
public sealed record IrUnary(IrType Type, SrcRef Src, string Op, IrExpr Operand) : IrExpr(Type, Src);
public sealed record IrBinary(IrType Type, SrcRef Src, string Op, IrExpr Left, IrExpr Right) : IrExpr(Type, Src);
/// <summary>Appel. <c>CalleeKind</c> ∈ INSTRUCTION, AOI, CONVERSION, INCONNU. La sémantique de l'appelé n'est pas qualifiée en J1a.</summary>
public sealed record IrCall(IrType Type, SrcRef Src, string Callee, string CalleeKind, IReadOnlyList<IrExpr> Args) : IrExpr(Type, Src);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "noeud")]
[JsonDerivedType(typeof(IrAssign), "affectation")]
[JsonDerivedType(typeof(IrCallStmt), "appel")]
[JsonDerivedType(typeof(IrIf), "si")]
[JsonDerivedType(typeof(IrCase), "selon")]
[JsonDerivedType(typeof(IrFor), "pour")]
[JsonDerivedType(typeof(IrWhile), "tant_que")]
[JsonDerivedType(typeof(IrRepeat), "repeter")]
[JsonDerivedType(typeof(IrExit), "sortie_boucle")]
[JsonDerivedType(typeof(IrReturn), "retour")]
[JsonDerivedType(typeof(IrUnknownStmt), "inconnu")]
public abstract record IrStmt(SrcRef Src);

public sealed record IrAssign(SrcRef Src, IrExpr Target, IrExpr Value, bool NonRetentive) : IrStmt(Src);
public sealed record IrCallStmt(SrcRef Src, IrCall Call) : IrStmt(Src);
public sealed record IrBranch(IrExpr Condition, IReadOnlyList<IrStmt> Body);
public sealed record IrIf(SrcRef Src, IReadOnlyList<IrBranch> Branches, IReadOnlyList<IrStmt>? Else) : IrStmt(Src);
public sealed record IrCaseBranch(IReadOnlyList<string> Labels, IReadOnlyList<IrStmt> Body);
public sealed record IrCase(SrcRef Src, IrExpr Selector, IReadOnlyList<IrCaseBranch> Branches, IReadOnlyList<IrStmt>? Else) : IrStmt(Src);
public sealed record IrFor(SrcRef Src, IrExpr Variable, IrExpr From, IrExpr To, IrExpr? By, IReadOnlyList<IrStmt> Body) : IrStmt(Src);
public sealed record IrWhile(SrcRef Src, IrExpr Condition, IReadOnlyList<IrStmt> Body) : IrStmt(Src);
public sealed record IrRepeat(SrcRef Src, IReadOnlyList<IrStmt> Body, IrExpr Until) : IrStmt(Src);
public sealed record IrExit(SrcRef Src) : IrStmt(Src);
public sealed record IrReturn(SrcRef Src) : IrStmt(Src);
public sealed record IrUnknownStmt(SrcRef Src, string Text, string Reason) : IrStmt(Src);

// ---------- Déclarations ----------

public sealed record IrField(string Name, IrType Type, string Dimension, int? BitOf, string? BitHost, bool Hidden);
public sealed record IrStructType(string Name, string Origin, IReadOnlyList<IrField> Fields);
public sealed record IrVariable(string Name, string Scope, string Kind, IrType Type, string? Dimensions, string? AliasFor, string? Usage, bool Required);

/// <summary>Corps d'une routine. <c>Status</c> ∈ ANALYSEE, PARTIELLE (contient des INCONNU), OPAQUE (langage non analysé).</summary>
public sealed record IrRoutine(string Name, string Language, string Status, string? Reason, IReadOnlyList<IrStmt>? Body, IReadOnlyList<IrRung>? Rungs = null, IReadOnlyList<IrFbdSheet>? Sheets = null, IrSfc? Sfc = null);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "noeud")]
[JsonDerivedType(typeof(IrRllInstr), "instruction")]
[JsonDerivedType(typeof(IrRllBranch), "branche")]
public abstract record IrRllNode(SrcRef Src);
/// <summary><c>Kind</c> ∈ INSTRUCTION, AOI, INCONNU. Les opérandes sont résolus et typés ; la sémantique n'est pas qualifiée.</summary>
public sealed record IrRllInstr(SrcRef Src, string Name, string Kind, IReadOnlyList<IrExpr> Operands) : IrRllNode(Src);
public sealed record IrRllBranch(SrcRef Src, IReadOnlyList<IReadOnlyList<IrRllNode>> Legs) : IrRllNode(Src);

/// <summary>Nœud FBD. <c>Kind</c> ∈ ENTREE (IRef), SORTIE (ORef), BLOC, CONNECTEUR_ENTREE (ICon), CONNECTEUR_SORTIE (OCon). <c>BlockKind</c> ∈ INSTRUCTION, AOI, INCONNU (blocs seulement). L'ordre d'évaluation n'est PAS modélisé.</summary>
public sealed record IrFbdNode(SrcRef Src, string Id, string Kind, string? BlockType, string? BlockKind, string? Name, IrExpr? Operand,
    IReadOnlyDictionary<string, string>? Attributes = null, IReadOnlyList<IrFbdArg>? Args = null);
/// <summary>Argument documenté d'un nœud : tableau d'un bloc (<c>Kind</c> = "TABLEAU") ou paramètre InOut d'une instruction Add-On ("INOUT").</summary>
public sealed record IrFbdArg(string Kind, string Name, string? Raw, IrExpr? Operand);
/// <summary>Fil (<c>Kind</c> = "FIL", éventuellement de rétroaction) ou rattachement d'une zone de texte ("ATTACHEMENT").</summary>
public sealed record IrFbdWire(SrcRef Src, string FromId, string? FromParam, string ToId, string? ToParam, bool Feedback = false, string Kind = "FIL");
public sealed record IrFbdSheet(SrcRef Src, int Number, IReadOnlyList<IrFbdNode> Nodes, IReadOnlyList<IrFbdWire> Wires, string? Name = null);

/// <summary>Élément SFC. <c>Kind</c> ∈ ETAPE, TRANSITION, BRANCHE, JAMBE, ARRET. Actions, qualificatifs et conditions de transition ne sont PAS modélisés.</summary>
public sealed record IrSfcElement(SrcRef Src, string Id, string Kind, string? Name, bool? Initial, string? BranchType, string? BranchFlow, string? ParentId, IrExpr? Operand,
    IReadOnlyDictionary<string, string>? Attributes = null, IReadOnlyList<IrSfcPart>? Parts = null);
/// <summary>Lien dirigé (<c>Kind</c> = "LIEN") ou rattachement d'une zone de texte (<c>Kind</c> = "ATTACHEMENT").</summary>
public sealed record IrSfcLink(SrcRef Src, string FromId, string ToId, string Kind = "LIEN");
/// <summary>
/// Partie d'un élément SFC : <c>Role</c> = PRESET, LIMITE_HAUTE, LIMITE_BASSE, ACTION, CORPS, CONDITION ou TEXTE. <c>Expr</c> : expression ST lue (condition, préréglage
/// déclaré expression) ; <c>Body</c> : instructions ST du corps ; <c>Text</c> : texte brut ; <c>Qualifier</c> : code normalisé d'un qualifiant d'action seulement s'il est documenté.
/// </summary>
public sealed record IrSfcPart(string Role, SrcRef Src, IReadOnlyDictionary<string, string> Attributes, IrExpr? Operand, IrExpr? Expr, IReadOnlyList<IrStmt>? Body, string? Text, string? Qualifier, IReadOnlyList<IrSfcPart>? Children);
public sealed record IrSfc(IReadOnlyList<IrSfcElement> Elements, IReadOnlyList<IrSfcLink> Links);

/// <summary>Rung RLL. Si le texte n'a pas pu être analysé, <c>Elements</c> est null et <c>RawText</c> + <c>UnknownReason</c> le conservent (R-08).</summary>
public sealed record IrRung(SrcRef Src, int Number, string? Type, string? Comment, string RawText, IReadOnlyList<IrRllNode>? Elements, string? UnknownReason);
public sealed record IrAoi(string Name, string? Revision, IReadOnlyList<IrVariable> Parameters, IReadOnlyList<IrVariable> Locals, IReadOnlyList<IrRoutine> Routines);
public sealed record IrProgram(string Name, string? MainRoutine, IReadOnlyList<IrVariable> Variables, IReadOnlyList<IrRoutine> Routines);
/// <summary>Tâche : paramètres lus et validés (RateMs, Priority, WatchdogMs, Inhibited sont null si absents ou illisibles — jamais remplacés par une valeur par défaut). Le modèle d'exécution (préemption, cycle) n'est PAS construit.</summary>
public sealed record IrTask(string Name, string? Type, IReadOnlyDictionary<string, string> Attributes, IReadOnlyList<string> Programs,
    int? RateMs = null, int? Priority = null, int? WatchdogMs = null, bool? Inhibited = null);
/// <summary>
/// Déclaration de redondance LUE dans la source (EX-HA-01, amorce). <c>Enabled</c>/<c>KeepTestEditsOnSwitchOver</c> valent null si
/// l'attribut est absent ou illisible (jamais remplacé par une valeur par défaut). Le modèle de synchronisation, de mémoire
/// transférée et de basculement n'est PAS encore modélisé : un projet redondant est signalé, jamais migré silencieusement.
/// Un <c>Redundancy</c> null signifie « aucune déclaration lue », PAS « non redondant ».
/// </summary>
public sealed record IrRedundancy(bool? Enabled, bool? KeepTestEditsOnSwitchOver, IReadOnlyDictionary<string, string> Attributes);
public sealed record IrDiagnostic(string Severity, string Code, string Message, SrcRef? Src);

public sealed record IrProject(
    string IrVersion,
    string SourceFamily,
    string Controller,
    string? ProcessorType,
    string? SoftwareRevision,
    IReadOnlyList<IrStructType> Types,
    IReadOnlyList<IrVariable> Globals,
    IReadOnlyList<IrAoi> Aois,
    IReadOnlyList<IrProgram> Programs,
    IReadOnlyList<IrTask> Tasks,
    IReadOnlyList<IrDiagnostic> Diagnostics,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IrRedundancy? Redundancy = null);

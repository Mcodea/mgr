namespace Mgr.Core.St;

/// <summary>Position source : <see cref="Line"/> = numéro de ligne de la routine (StLine.Number), <see cref="Column"/> à partir de 1.</summary>
public readonly record struct SourcePos(int Line, int Column);

// ---- Expressions ----
public abstract record Expr(SourcePos Pos);
public sealed record IntLiteral(SourcePos Pos, string Text) : Expr(Pos);
public sealed record RealLiteral(SourcePos Pos, string Text) : Expr(Pos);
/// <summary>Chaîne telle qu'écrite, guillemets simples et échappements « $ » compris.</summary>
public sealed record StringLiteral(SourcePos Pos, string Raw) : Expr(Pos);
public sealed record BoolLiteral(SourcePos Pos, bool Value) : Expr(Pos);
public sealed record NameExpr(SourcePos Pos, string Name) : Expr(Pos);
/// <summary>Accès à un membre ou à un bit : Motor1.Running, Tag.5.</summary>
public sealed record MemberExpr(SourcePos Pos, Expr Target, string Member) : Expr(Pos);
public sealed record IndexExpr(SourcePos Pos, Expr Target, IReadOnlyList<Expr> Indices) : Expr(Pos);
public sealed record CallExpr(SourcePos Pos, string Name, IReadOnlyList<Expr> Args) : Expr(Pos);
public sealed record UnaryExpr(SourcePos Pos, string Op, Expr Operand) : Expr(Pos);
/// <summary>Pos = position de l'opérateur. Op normalisé : AND (pour &amp;), OR, XOR, MOD, +, -, *, /, **, =, &lt;&gt;, &lt;, &gt;, &lt;=, &gt;=.</summary>
public sealed record BinaryExpr(SourcePos Pos, string Op, Expr Left, Expr Right) : Expr(Pos);
public sealed record ParenExpr(SourcePos Pos, Expr Inner) : Expr(Pos);

// ---- Instructions ----
public abstract record Stmt(SourcePos Pos);
public sealed record AssignStmt(SourcePos Pos, Expr Target, Expr Value) : Stmt(Pos);
public sealed record CallStmt(SourcePos Pos, CallExpr Call) : Stmt(Pos);
public sealed record ElsIfBranch(SourcePos Pos, Expr Condition, IReadOnlyList<Stmt> Body);
public sealed record IfStmt(SourcePos Pos, Expr Condition, IReadOnlyList<Stmt> Then,
    IReadOnlyList<ElsIfBranch> ElsIfs, IReadOnlyList<Stmt>? Else) : Stmt(Pos);
public sealed record CaseLabel(Expr From, Expr? To);
public sealed record CaseBranch(SourcePos Pos, IReadOnlyList<CaseLabel> Labels, IReadOnlyList<Stmt> Body);
public sealed record CaseStmt(SourcePos Pos, Expr Selector, IReadOnlyList<CaseBranch> Branches,
    IReadOnlyList<Stmt>? Else) : Stmt(Pos);
public sealed record ForStmt(SourcePos Pos, Expr Variable, Expr From, Expr To, Expr? By,
    IReadOnlyList<Stmt> Body) : Stmt(Pos);
public sealed record WhileStmt(SourcePos Pos, Expr Condition, IReadOnlyList<Stmt> Body) : Stmt(Pos);
public sealed record RepeatStmt(SourcePos Pos, IReadOnlyList<Stmt> Body, Expr Until) : Stmt(Pos);
public sealed record ExitStmt(SourcePos Pos) : Stmt(Pos);
public sealed record ReturnStmt(SourcePos Pos) : Stmt(Pos);
/// <summary>Instruction non comprise : texte source conservé, jamais remplacé par une valeur par défaut (R-08).</summary>
public sealed record UnparsedStmt(SourcePos Pos, string Text) : Stmt(Pos);

public sealed record StParseResult(IReadOnlyList<Stmt> Statements, IReadOnlyList<StDiagnostic> Diagnostics);

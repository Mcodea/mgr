using System.Text;
using Mgr.Core.St;

namespace Mgr.Core.Gen;

/// <summary>Texte ST canonique produit, et instructions qui n'ont pas pu être émises (jamais passées sous silence).</summary>
public sealed record PrintResult(string Text, IReadOnlyList<UnparsedStmt> NotEmitted);

/// <summary>
/// Émetteur ST neutre (premier maillon de la génération, J3). Il n'est PAS spécifique à Control Expert : le dialecte cible n'est pas
/// encore relevé (docs/ENVIRONNEMENT.md, D-xx). Il conserve les parenthèses du source ; une instruction non analysée n'est pas
/// émise comme du code mais remplacée par un commentaire explicite et listée dans <see cref="PrintResult.NotEmitted"/>.
/// </summary>
public static class StPrinter
{
    public static PrintResult Print(IReadOnlyList<Stmt> statements)
    {
        var sb = new StringBuilder();
        var skipped = new List<UnparsedStmt>();
        Block(sb, statements, 0, skipped);
        return new PrintResult(sb.ToString(), skipped);
    }

    private static void Block(StringBuilder sb, IReadOnlyList<Stmt> list, int ind, List<UnparsedStmt> skipped)
    {
        foreach (Stmt s in list) One(sb, s, ind, skipped);
    }

    private static void Line(StringBuilder sb, int ind, string text) =>
        sb.Append(' ', ind * 2).Append(text).Append('\n');

    private static void One(StringBuilder sb, Stmt s, int ind, List<UnparsedStmt> skipped)
    {
        switch (s)
        {
            case AssignStmt a:
                Line(sb, ind, $"{Ex(a.Target)} := {Ex(a.Value)};");
                break;
            case CallStmt c:
                Line(sb, ind, Ex(c.Call) + ";");
                break;
            case IfStmt i:
                Line(sb, ind, $"IF {Ex(i.Condition)} THEN");
                Block(sb, i.Then, ind + 1, skipped);
                foreach (ElsIfBranch b in i.ElsIfs)
                {
                    Line(sb, ind, $"ELSIF {Ex(b.Condition)} THEN");
                    Block(sb, b.Body, ind + 1, skipped);
                }
                if (i.Else is not null)
                {
                    Line(sb, ind, "ELSE");
                    Block(sb, i.Else, ind + 1, skipped);
                }
                Line(sb, ind, "END_IF;");
                break;
            case CaseStmt cs:
                Line(sb, ind, $"CASE {Ex(cs.Selector)} OF");
                foreach (CaseBranch b in cs.Branches)
                {
                    string labels = string.Join(", ", b.Labels.Select(l => l.To is null ? Ex(l.From) : $"{Ex(l.From)}..{Ex(l.To)}"));
                    Line(sb, ind + 1, labels + ":");
                    Block(sb, b.Body, ind + 2, skipped);
                }
                if (cs.Else is not null)
                {
                    Line(sb, ind, "ELSE");
                    Block(sb, cs.Else, ind + 1, skipped);
                }
                Line(sb, ind, "END_CASE;");
                break;
            case ForStmt f:
                Line(sb, ind, $"FOR {Ex(f.Variable)} := {Ex(f.From)} TO {Ex(f.To)}" + (f.By is null ? "" : $" BY {Ex(f.By)}") + " DO");
                Block(sb, f.Body, ind + 1, skipped);
                Line(sb, ind, "END_FOR;");
                break;
            case WhileStmt w:
                Line(sb, ind, $"WHILE {Ex(w.Condition)} DO");
                Block(sb, w.Body, ind + 1, skipped);
                Line(sb, ind, "END_WHILE;");
                break;
            case RepeatStmt r:
                Line(sb, ind, "REPEAT");
                Block(sb, r.Body, ind + 1, skipped);
                Line(sb, ind, $"UNTIL {Ex(r.Until)}");
                Line(sb, ind, "END_REPEAT;");
                break;
            case ExitStmt:
                Line(sb, ind, "EXIT;");
                break;
            case ReturnStmt:
                Line(sb, ind, "RETURN;");
                break;
            case UnparsedStmt u:
                skipped.Add(u);
                Line(sb, ind, $"(* NON_PRIS_EN_CHARGE ligne {u.Pos.Line} : {u.Text.Replace("*)", "* )").Replace("\n", " ").Replace("\r", " ")} *)");
                break;
            default:
                throw new NotSupportedException($"Instruction non émise : {s.GetType().Name}");
        }
    }

    public static string Ex(Expr e) => e switch
    {
        IntLiteral i => i.Text,
        RealLiteral r => r.Text,
        StringLiteral s => s.Raw,
        BoolLiteral b => b.Value ? "TRUE" : "FALSE",
        NameExpr n => n.Name,
        MemberExpr m => $"{Ex(m.Target)}.{m.Member}",
        IndexExpr ix => $"{Ex(ix.Target)}[{string.Join(", ", ix.Indices.Select(Ex))}]",
        CallExpr c => $"{c.Name}({string.Join(", ", c.Args.Select(Ex))})",
        UnaryExpr u => u.Op == "NOT" ? $"NOT {Ex(u.Operand)}" : $"{u.Op}{Ex(u.Operand)}",
        BinaryExpr b => $"{Ex(b.Left)} {b.Op} {Ex(b.Right)}",
        ParenExpr p => $"({Ex(p.Inner)})",
        _ => throw new NotSupportedException($"Expression non émise : {e.GetType().Name}")
    };
}

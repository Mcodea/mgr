using System.Text;
using Mgr.Core.Ir;

namespace Mgr.Core.Gen;

/// <summary>Texte ST canonique produit, et instructions qui n'ont pas pu être émises (jamais passées sous silence).</summary>
public sealed record StEmission(string Text, IReadOnlyList<IrUnknownStmt> NotEmitted);

/// <summary>
/// Émetteur ST NEUTRE à partir de l'IR. Il n'est PAS un générateur Control Expert : le dialecte cible, ses mots réservés, ses
/// types, ses conversions et ses fonctions ne sont pas relevés (docs/ENVIRONNEMENT.md, D-03/D-06) ; aucune conformité à un
/// compilateur constructeur n'est établie. Son rôle est de rendre l'IR lisible et relisible (idempotence à la relecture par
/// l'analyseur du même dialecte). L'IR ne conserve pas les parenthèses du source : elles sont reconstituées au strict minimum
/// d'après les précédences et l'associativité à gauche de l'analyseur, de sorte que le regroupement ne change jamais.
/// Une instruction inconnue n'est jamais émise comme du code : elle est remplacée par un commentaire explicite et listée.
/// </summary>
public static class IrStEmitter
{
    public static StEmission Emit(IReadOnlyList<IrStmt> statements)
    {
        var sb = new StringBuilder();
        var skipped = new List<IrUnknownStmt>();
        Block(sb, statements, 0, skipped);
        return new StEmission(sb.ToString(), skipped);
    }

    private static void Block(StringBuilder sb, IReadOnlyList<IrStmt> list, int ind, List<IrUnknownStmt> skipped)
    {
        foreach (IrStmt s in list) One(sb, s, ind, skipped);
    }

    private static void Line(StringBuilder sb, int ind, string text) =>
        sb.Append(' ', ind * 2).Append(text).Append('\n');

    private static void One(StringBuilder sb, IrStmt s, int ind, List<IrUnknownStmt> skipped)
    {
        switch (s)
        {
            case IrAssign a:
                Line(sb, ind, $"{Ex(a.Target)} {(a.NonRetentive ? "[:=]" : ":=")} {Ex(a.Value)};");
                break;
            case IrCallStmt c:
                Line(sb, ind, Ex(c.Call) + ";");
                break;
            case IrIf i:
                for (int k = 0; k < i.Branches.Count; k++)
                {
                    Line(sb, ind, $"{(k == 0 ? "IF" : "ELSIF")} {Ex(i.Branches[k].Condition)} THEN");
                    Block(sb, i.Branches[k].Body, ind + 1, skipped);
                }
                if (i.Else is not null)
                {
                    Line(sb, ind, "ELSE");
                    Block(sb, i.Else, ind + 1, skipped);
                }
                Line(sb, ind, "END_IF;");
                break;
            case IrCase cs:
                Line(sb, ind, $"CASE {Ex(cs.Selector)} OF");
                foreach (IrCaseBranch b in cs.Branches)
                {
                    Line(sb, ind + 1, string.Join(", ", b.Labels) + ":");
                    Block(sb, b.Body, ind + 2, skipped);
                }
                if (cs.Else is not null)
                {
                    Line(sb, ind, "ELSE");
                    Block(sb, cs.Else, ind + 1, skipped);
                }
                Line(sb, ind, "END_CASE;");
                break;
            case IrFor f:
                Line(sb, ind, $"FOR {Ex(f.Variable)} := {Ex(f.From)} TO {Ex(f.To)}" + (f.By is null ? "" : $" BY {Ex(f.By)}") + " DO");
                Block(sb, f.Body, ind + 1, skipped);
                Line(sb, ind, "END_FOR;");
                break;
            case IrWhile w:
                Line(sb, ind, $"WHILE {Ex(w.Condition)} DO");
                Block(sb, w.Body, ind + 1, skipped);
                Line(sb, ind, "END_WHILE;");
                break;
            case IrRepeat r:
                Line(sb, ind, "REPEAT");
                Block(sb, r.Body, ind + 1, skipped);
                Line(sb, ind, $"UNTIL {Ex(r.Until)}");
                Line(sb, ind, "END_REPEAT;");
                break;
            case IrExit:
                Line(sb, ind, "EXIT;");
                break;
            case IrReturn:
                Line(sb, ind, "RETURN;");
                break;
            case IrUnknownStmt u:
                skipped.Add(u);
                Line(sb, ind, $"(* NON_PRIS_EN_CHARGE ligne {u.Src.Line} : {u.Text.Replace("*)", "* )").Replace("\n", " ").Replace("\r", " ")} *)");
                break;
            default:
                throw new NotSupportedException($"Instruction non émise : {s.GetType().Name}");
        }
    }

    // Précédences (faible → forte), identiques à celles de l'analyseur : OR, XOR, AND, = <>, < > <= >=, + -, * / MOD, **, unaire, postfixe.
    private static int Prec(IrExpr e) => e switch
    {
        IrBinary b => b.Op switch
        {
            "OR" => 1,
            "XOR" => 2,
            "AND" => 3,
            "=" or "<>" => 4,
            "<" or ">" or "<=" or ">=" => 5,
            "+" or "-" => 6,
            "*" or "/" or "MOD" => 7,
            "**" => 8,
            _ => throw new NotSupportedException($"Opérateur binaire non émis : {b.Op}")
        },
        IrUnary => 9,
        _ => 10
    };

    private static string Operand(IrExpr e, int minPrec) => Prec(e) < minPrec ? $"({Ex(e)})" : Ex(e);

    public static string Ex(IrExpr e) => e switch
    {
        IrLiteral l => l.Text,
        IrVarRef v => v.Name,
        IrMember m => $"{Operand(m.Target, 10)}.{m.Member}",
        IrBit b => $"{Operand(b.Target, 10)}.{b.Bit}",
        IrBitVar bv => $"{Operand(bv.Target, 10)}.[{Ex(bv.Index)}]",
        IrIndex ix => $"{Operand(ix.Target, 10)}[{string.Join(", ", ix.Indices.Select(Ex))}]",
        IrCall c => $"{c.Callee}({string.Join(", ", c.Args.Select(Ex))})",
        IrOmitted => "",
        IrUnary u => u.Op == "NOT" ? $"NOT {Operand(u.Operand, 9)}" : $"{u.Op}{Operand(u.Operand, 9)}",
        // Associativité à gauche : l'opérande de gauche accepte le même rang, celui de droite exige un rang strictement supérieur.
        IrBinary b => $"{Operand(b.Left, Prec(b))} {b.Op} {Operand(b.Right, Prec(b) + 1)}",
        _ => throw new NotSupportedException($"Expression non émise : {e.GetType().Name}")
    };
}

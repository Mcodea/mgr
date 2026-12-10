using Mgr.Core.Equivalence;
using Mgr.Core.Ir;

namespace Mgr.Adapters.Logix;

/// <summary>
/// Extraction des accès (lecture / écriture) DÉMONTRÉS. Ne classe que ce qui est certain par définition du langage :
/// ST : cible d'affectation et variable de boucle = écriture ; toute autre variable d'expression = lecture ;
/// RLL : XIC/XIO = lecture, OTE/OTL/OTU = écriture ; FBD : entrée (IRef) = lecture, sortie (ORef) = écriture.
/// Tout le reste (instructions en statement, blocs, SFC, AOI…) est compté comme « non spécifié », jamais deviné.
/// </summary>
public static class LogixAccessAnalyzer
{
    public static AccessAnalysis Analyze(IrProject ir)
    {
        var facts = new List<AccessFact>();
        var unspecified = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int unresolved = 0;

        void Unspec(string name) => unspecified[name] = unspecified.GetValueOrDefault(name) + 1;

        // Lectures de toutes les variables d'une expression (hors cible d'écriture).
        void Reads(IrExpr e, string basis)
        {
            switch (e)
            {
                case IrVarRef or IrMember or IrBit or IrBitVar or IrIndex:
                    Access(e, AccessKind.Read, basis);
                    foreach (var idx in IndexExprs(e)) Reads(idx, basis + " (indice)");
                    break;
                case IrUnary u: Reads(u.Operand, basis); break;
                case IrBinary b: Reads(b.Left, basis); Reads(b.Right, basis); break;
                case IrCall c:
                    // Seule une CONVERSION (X_TO_Y, pure par définition de la norme) lit certainement ses arguments.
                    // Une instruction à valeur de retour dépend du catalogue (« référencé, non vérifié ») : non spécifié.
                    if (c.CalleeKind == "CONVERSION")
                        foreach (var a in c.Args) Reads(a, basis);
                    else { Unspec($"{c.CalleeKind}:{c.Callee}"); }
                    break;
            }
        }

        void Access(IrExpr target, string kind, string basis)
        {
            var root = Root(target);
            if (root is null || root.Declaration is null) { unresolved++; return; }
            facts.Add(new AccessFact($"{root.Declaration}/{root.Name}", Path(target), kind, target.Src, basis));
        }

        void Write(IrExpr target, string basis)
        {
            Access(target, AccessKind.Write, basis);
            foreach (var idx in IndexExprs(target)) Reads(idx, basis + " (indice)");
        }

        void Stmts(IEnumerable<IrStmt>? stmts)
        {
            if (stmts is null) return;
            foreach (var s in stmts)
                switch (s)
                {
                    case IrAssign a: Write(a.Target, "ST : cible d'affectation"); Reads(a.Value, "ST : expression"); break;
                    case IrCallStmt c: Unspec($"{c.Call.CalleeKind}:{c.Call.Callee}"); break;
                    case IrIf i:
                        foreach (var b in i.Branches) { Reads(b.Condition, "ST : condition"); Stmts(b.Body); }
                        Stmts(i.Else); break;
                    case IrCase c:
                        Reads(c.Selector, "ST : sélecteur CASE");
                        foreach (var b in c.Branches) Stmts(b.Body);
                        Stmts(c.Else); break;
                    case IrFor f:
                        Write(f.Variable, "ST : variable de boucle FOR");
                        Reads(f.From, "ST : borne FOR"); Reads(f.To, "ST : borne FOR"); if (f.By is not null) Reads(f.By, "ST : pas FOR");
                        Stmts(f.Body); break;
                    case IrWhile w: Reads(w.Condition, "ST : condition"); Stmts(w.Body); break;
                    case IrRepeat r: Stmts(r.Body); Reads(r.Until, "ST : condition"); break;
                    case IrUnknownStmt: Unspec("ST:INCONNU"); break;
                }
        }

        void Rll(IEnumerable<IrRllNode> nodes)
        {
            foreach (var n in nodes)
            {
                if (n is IrRllBranch b) { foreach (var leg in b.Legs) Rll(leg); continue; }
                var i = (IrRllInstr)n;
                switch (i.Name.ToUpperInvariant())
                {
                    case "XIC" or "XIO" when i.Kind == "INSTRUCTION" && i.Operands.Count == 1:
                        Reads(i.Operands[0], $"RLL : {i.Name} lit son opérande"); break;
                    case "OTE" or "OTL" or "OTU" when i.Kind == "INSTRUCTION" && i.Operands.Count == 1:
                        Write(i.Operands[0], $"RLL : {i.Name} écrit son opérande"); break;
                    default: Unspec($"RLL:{i.Name}"); break;
                }
            }
        }

        foreach (var r in ir.Aois.SelectMany(a => a.Routines).Concat(ir.Programs.SelectMany(p => p.Routines)))
        {
            Stmts(r.Body);
            if (r.Rungs is not null) foreach (var rg in r.Rungs) { if (rg.Elements is null) Unspec("RLL:RUNG_NON_ANALYSE"); else Rll(rg.Elements); }
            if (r.Sheets is not null)
                foreach (var n in r.Sheets.SelectMany(sh => sh.Nodes))
                {
                    // Tableaux de bloc et paramètres InOut d'instruction Add-On : variables désignées, rôle lecture/écriture non spécifié.
                    foreach (var _ in n.Args ?? []) Unspec($"FBD:ARGUMENT:{n.BlockType ?? n.Kind}");
                    switch (n.Kind)
                    {
                        case "ENTREE" when n.Operand is not null: Reads(n.Operand, "FBD : référence d'entrée (IRef)"); break;
                        case "SORTIE" when n.Operand is not null: Write(n.Operand, "FBD : référence de sortie (ORef)"); break;
                        case "BLOC": Unspec($"FBD:{n.BlockType ?? "BLOC_INCONNU"}"); break;
                        case "FONCTION": Unspec($"FBD:FONCTION:{n.BlockType ?? "INCONNUE"}"); break;
                        case "JSR" or "SBR" or "RET": Unspec($"FBD:{n.Kind}"); break;
                    }
                }
            if (r.Sfc is not null)
            {
                foreach (var e in r.Sfc.Elements.Where(e => e.Kind is "ETAPE" or "TRANSITION")) Unspec($"SFC:{e.Kind}");
                void Part(IrSfcPart pt)
                {
                    if (pt.Expr is not null) Reads(pt.Expr, $"SFC : {pt.Role}");
                    Stmts(pt.Body);
                    // Opérande d'action : tag SFC_ACTION, usage non spécifié.
                    if (pt.Role == "ACTION") Unspec("SFC:ACTION");
                    foreach (var k in pt.Children ?? []) Part(k);
                }
                foreach (var pt in r.Sfc.Elements.SelectMany(e => e.Parts ?? [])) Part(pt);
            }
            if (r.Status == "OPAQUE") Unspec($"ROUTINE_OPAQUE:{r.Language}");
        }

        var ordered = facts.OrderBy(f => f.Variable, StringComparer.Ordinal).ThenBy(f => f.Path, StringComparer.Ordinal)
            .ThenBy(f => f.Access, StringComparer.Ordinal).ThenBy(f => f.Src.Container, StringComparer.Ordinal)
            .ThenBy(f => f.Src.Routine, StringComparer.Ordinal).ThenBy(f => f.Src.Rung ?? -1).ThenBy(f => f.Src.Sheet ?? -1)
            .ThenBy(f => f.Src.Line).ThenBy(f => f.Src.Column).ToList();
        return new AccessAnalysis(ordered, unspecified.Select(kv => new UnspecifiedUse(kv.Key, kv.Value)).ToList(), unresolved);
    }

    private static IrVarRef? Root(IrExpr e) => e switch
    {
        IrVarRef v => v,
        IrMember m => Root(m.Target),
        IrBit b => Root(b.Target),
        IrBitVar bv => Root(bv.Target),
        IrIndex i => Root(i.Target),
        _ => null,
    };

    private static IEnumerable<IrExpr> IndexExprs(IrExpr e) => e switch
    {
        IrMember m => IndexExprs(m.Target),
        IrBit b => IndexExprs(b.Target),
        IrBitVar bv => IndexExprs(bv.Target).Append(bv.Index),
        IrIndex i => IndexExprs(i.Target).Concat(i.Indices),
        _ => [],
    };

    private static string Path(IrExpr e) => e switch
    {
        IrVarRef v => v.Name,
        IrMember m => $"{Path(m.Target)}.{m.Member}",
        IrBit b => $"{Path(b.Target)}.{b.Bit}",
        IrBitVar bv => $"{Path(bv.Target)}.[*]",
        IrIndex i => $"{Path(i.Target)}[{string.Join(",", i.Indices.Select(_ => "*"))}]",
        _ => "?",
    };
}

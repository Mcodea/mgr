using System.Text;
using Mgr.Core.St;

namespace Mgr.Core.Ir;

/// <summary>
/// Nature d'un accès. <see cref="CallArgument"/> = argument d'un appel en instruction (TONR(t), AOI...) : le sens réel (lecture,
/// écriture ou les deux) dépend de l'instruction et n'est PAS déduit ici.
/// </summary>
public enum AccessKind { Read, Write, CallArgument }

/// <param name="Root">Nom du tag racine tel qu'écrit.</param>
/// <param name="Path">Chemin normalisé : indices littéraux conservés, indices dynamiques notés [*] (ex. Arr[*], Motor1.Running).</param>
/// <param name="Pos">Position de la racine dans la routine (ligne source, colonne).</param>
public sealed record SymbolAccess(string Root, string Path, AccessKind Kind, SourcePos Pos, string? DataType, Resolution Resolution);

public sealed record CrossReferenceResult(IReadOnlyList<SymbolAccess> Accesses, IReadOnlyList<UnparsedStmt> Unanalyzed);

/// <summary>
/// Références croisées (lectures/écritures de tags) d'un programme ST analysé. Ne déduit que des faits syntaxiques :
/// une affectation écrit sa cible, tout le reste lit, sauf les arguments d'appels en instruction (sens non déterminé).
/// Les instructions non analysées sont retournées séparément : elles ne sont jamais ignorées en silence (R-08).
/// </summary>
public static class CrossReferencer
{
    public static CrossReferenceResult Analyze(IReadOnlyList<Stmt> statements, SymbolScope scope)
    {
        var walker = new Walker(scope);
        foreach (Stmt s in statements) walker.Visit(s);
        return new CrossReferenceResult(walker.Accesses, walker.Unanalyzed);
    }

    private sealed class Walker
    {
        private readonly SymbolScope _scope;
        public List<SymbolAccess> Accesses { get; } = new();
        public List<UnparsedStmt> Unanalyzed { get; } = new();

        public Walker(SymbolScope scope) { _scope = scope; }

        public void Visit(Stmt s)
        {
            switch (s)
            {
                case AssignStmt a:
                    Designator(a.Target, AccessKind.Write);
                    Expression(a.Value);
                    break;
                case CallStmt c:
                    foreach (Expr arg in c.Call.Args)
                    {
                        if (IsDesignator(arg)) Designator(arg, AccessKind.CallArgument);
                        else Expression(arg);
                    }
                    break;
                case IfStmt i:
                    Expression(i.Condition);
                    VisitAll(i.Then);
                    foreach (ElsIfBranch b in i.ElsIfs)
                    {
                        Expression(b.Condition);
                        VisitAll(b.Body);
                    }
                    if (i.Else is not null) VisitAll(i.Else);
                    break;
                case CaseStmt cs:
                    Expression(cs.Selector);
                    foreach (CaseBranch b in cs.Branches) VisitAll(b.Body);
                    if (cs.Else is not null) VisitAll(cs.Else);
                    break;
                case ForStmt f:
                    Designator(f.Variable, AccessKind.Write);
                    Expression(f.From);
                    Expression(f.To);
                    if (f.By is not null) Expression(f.By);
                    VisitAll(f.Body);
                    break;
                case WhileStmt w:
                    Expression(w.Condition);
                    VisitAll(w.Body);
                    break;
                case RepeatStmt r:
                    VisitAll(r.Body);
                    Expression(r.Until);
                    break;
                case UnparsedStmt u:
                    Unanalyzed.Add(u);
                    break;
                // ExitStmt, ReturnStmt : aucun accès.
            }
        }

        private void VisitAll(IReadOnlyList<Stmt> list)
        {
            foreach (Stmt s in list) Visit(s);
        }

        private static bool IsDesignator(Expr e) => e is NameExpr or MemberExpr or IndexExpr;

        private void Expression(Expr e)
        {
            switch (e)
            {
                case NameExpr or MemberExpr or IndexExpr:
                    Designator(e, AccessKind.Read);
                    break;
                case CallExpr c:
                    foreach (Expr arg in c.Args) Expression(arg); // fonction en expression : arguments en entrée
                    break;
                case UnaryExpr u:
                    Expression(u.Operand);
                    break;
                case BinaryExpr b:
                    Expression(b.Left);
                    Expression(b.Right);
                    break;
                case ParenExpr p:
                    Expression(p.Inner);
                    break;
                // Littéraux : aucun accès.
            }
        }

        private void Designator(Expr e, AccessKind kind)
        {
            var segments = new List<Expr>();
            Expr current = e;
            while (true)
            {
                if (current is MemberExpr m) { segments.Add(m); current = m.Target; }
                else if (current is IndexExpr ix) { segments.Add(ix); current = ix.Target; }
                else break;
            }
            segments.Reverse();

            if (current is not NameExpr root) return; // le parseur ne produit pas d'autre racine

            TypeState state = _scope.Lookup(root.Name);
            var path = new StringBuilder(root.Name);
            foreach (Expr seg in segments)
            {
                if (seg is IndexExpr index)
                {
                    path.Append('[').Append(string.Join(",", index.Indices.Select(IndexText))).Append(']');
                    foreach (Expr i in index.Indices) Expression(i); // les indices sont lus
                    state = _scope.Index(state, index.Indices.Count);
                }
                else if (seg is MemberExpr member)
                {
                    path.Append('.').Append(member.Member);
                    state = _scope.Member(state, member.Member);
                }
            }
            Accesses.Add(new SymbolAccess(root.Name, path.ToString(), kind, root.Pos, state.Type, state.Resolution));
        }

        private static string IndexText(Expr e) => e is IntLiteral lit ? lit.Text : "*";
    }
}

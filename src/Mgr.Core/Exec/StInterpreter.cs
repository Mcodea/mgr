using System.Globalization;
using System.Text;
using Mgr.Core.Ir;
using Mgr.Core.St;

namespace Mgr.Core.Exec;

/// <summary>
/// Interpréteur de référence du sous-ensemble ST (J3). Il n'est PAS qualifié : il n'a pas encore été confronté à une exécution
/// constructeur (Logix Echo / simulateur). Principes :
///  - ce qui est documenté par Rockwell est implémenté (classement des types, conversion REAL vers entier, FOR avec pas négatif...) ;
///  - ce qui n'est pas établi (dépassement arithmétique, division par zéro, instructions et fonctions, chaînes...) arrête
///    l'exécution avec <see cref="RunStatus.Unsupported"/> au lieu de deviner ;
///  - toute hypothèse non vérifiée mais exercée est consignée dans <see cref="ExecutionResult.Assumptions"/>.
/// Un appel à <see cref="Run"/> exécute UN balayage ; <see cref="State"/> persiste entre les balayages.
/// </summary>
public sealed class StInterpreter
{
    private readonly SymbolScope _scope;
    private readonly int _maxSteps;
    private readonly SortedSet<string> _assumptions = new(StringComparer.Ordinal);
    private int _steps;

    public StInterpreter(SymbolScope scope, int maxSteps = 100_000)
    {
        _scope = scope;
        _maxSteps = maxSteps;
    }

    public MachineState State { get; } = new();

    private enum Flow { Normal, Exit, Return }

    private sealed record Place(string Key, string Type, int? Bit, string? HostType);

    public ExecutionResult Run(IReadOnlyList<Stmt> program)
    {
        _assumptions.Clear();
        _steps = 0;
        try
        {
            ExecBlock(program, 0);
            return new ExecutionResult(RunStatus.Completed, null, null, _steps, _assumptions.ToList());
        }
        catch (StopException ex)
        {
            return new ExecutionResult(ex.Status, ex.Message, ex.Pos, _steps, _assumptions.ToList());
        }
    }

    // ------------------------------------------------------------------ instructions

    private static StopException Unsupported(string message, SourcePos pos) => new(RunStatus.Unsupported, message, pos);

    private void Tick(SourcePos pos)
    {
        _steps++;
        if (_steps > _maxSteps)
            throw new StopException(RunStatus.Fault, "Boucle trop longue : limite d'étapes atteinte", pos);
    }

    private Flow ExecBlock(IReadOnlyList<Stmt> list, int depth)
    {
        foreach (Stmt s in list)
        {
            Flow f = Exec(s, depth);
            if (f != Flow.Normal) return f;
        }
        return Flow.Normal;
    }

    private Flow Exec(Stmt s, int depth)
    {
        Tick(s.Pos);
        switch (s)
        {
            case AssignStmt a:
            {
                Value v = Eval(a.Value);
                Place p = Resolve(a.Target);
                StoreTo(p, v, a.Pos);
                return Flow.Normal;
            }
            case IfStmt i:
            {
                if (EvalBool(i.Condition)) return ExecBlock(i.Then, depth);
                foreach (ElsIfBranch b in i.ElsIfs)
                {
                    if (EvalBool(b.Condition)) return ExecBlock(b.Body, depth);
                }
                return i.Else is null ? Flow.Normal : ExecBlock(i.Else, depth);
            }
            case CaseStmt c:
                return ExecCase(c, depth);
            case ForStmt f:
                return ExecFor(f, depth);
            case WhileStmt w:
            {
                while (EvalBool(w.Condition))
                {
                    Tick(w.Pos);
                    Flow fl = ExecBlock(w.Body, depth + 1);
                    if (fl == Flow.Exit) break;
                    if (fl == Flow.Return) return Flow.Return;
                }
                return Flow.Normal;
            }
            case RepeatStmt r:
            {
                do
                {
                    Tick(r.Pos);
                    Flow fl = ExecBlock(r.Body, depth + 1);
                    if (fl == Flow.Exit) break;
                    if (fl == Flow.Return) return Flow.Return;
                } while (!EvalBool(r.Until));
                return Flow.Normal;
            }
            case ExitStmt x:
                if (depth == 0) throw Unsupported("EXIT hors d'une boucle : comportement non établi", x.Pos);
                return Flow.Exit;
            case ReturnStmt:
                return Flow.Return;
            case CallStmt call:
                throw Unsupported($"Instruction ou fonction non modélisée : {call.Call.Name}", call.Pos);
            case UnparsedStmt u:
                throw Unsupported($"Instruction non analysée : {u.Text}", u.Pos);
            default:
                throw Unsupported($"Instruction non prise en charge : {s.GetType().Name}", s.Pos);
        }
    }

    private Flow ExecCase(CaseStmt c, int depth)
    {
        Value sel = Eval(c.Selector);
        if (sel is not IntValue si) throw Unsupported("Sélecteur CASE non entier", c.Pos);
        _assumptions.Add("CASE_SEMANTIQUE_STANDARD_NON_VERIFIEE");
        foreach (CaseBranch b in c.Branches)
        {
            foreach (CaseLabel l in b.Labels)
            {
                long lo = EvalInt(l.From);
                long hi = l.To is null ? lo : EvalInt(l.To);
                if (si.V >= lo && si.V <= hi) return ExecBlock(b.Body, depth);
            }
        }
        return c.Else is null ? Flow.Normal : ExecBlock(c.Else, depth);
    }

    private Flow ExecFor(ForStmt f, int depth)
    {
        Place counter = Resolve(f.Variable);
        if (counter.Bit is not null || counter.Type is not ("SINT" or "INT" or "DINT"))
            throw Unsupported("Variable de boucle FOR non entière (SINT, INT ou DINT attendu)", f.Pos);

        long from = EvalInt(f.From);
        long to = EvalInt(f.To);
        long by = f.By is null ? 1 : EvalInt(f.By);
        _assumptions.Add("FOR_BORNES_ET_PAS_EVALUES_UNE_SEULE_FOIS");
        _assumptions.Add("FOR_COMPTEUR_GERE_PAR_L_INTERPRETEUR_MODIFICATIONS_DU_CORPS_IGNOREES");

        long cur = from;
        StoreTo(counter, new IntValue("DINT", cur), f.Pos);
        while (true)
        {
            // Pas positif : fin quand l'indice dépasse la valeur terminale ; pas négatif : fin quand il passe en dessous (documenté).
            bool finished = by >= 0 ? cur > to : cur < to;
            if (finished)
            {
                _assumptions.Add("FOR_VALEUR_FINALE_DU_COMPTEUR_NON_VERIFIEE");
                return Flow.Normal;
            }
            Tick(f.Pos);
            Flow fl = ExecBlock(f.Body, depth + 1);
            if (fl == Flow.Exit) return Flow.Normal;
            if (fl == Flow.Return) return Flow.Return;
            try
            {
                cur = checked(cur + by);
            }
            catch (OverflowException)
            {
                throw Unsupported("Dépassement du compteur de boucle FOR", f.Pos);
            }
            StoreTo(counter, new IntValue("DINT", cur), f.Pos);
        }
    }

    // ------------------------------------------------------------------ variables

    private static (int Rank, int Bits) IntInfo(string type) => type switch
    {
        "SINT" => (1, 8),
        "INT" => (3, 16),
        "DINT" => (5, 32),
        "LINT" => (7, 64),
        _ => (0, 0)
    };

    private static bool IsModeled(string type) => type is "BOOL" or "REAL" or "SINT" or "INT" or "DINT" or "LINT";

    private static long MinOf(int bits) => bits >= 64 ? long.MinValue : -(1L << (bits - 1));

    private static long MaxOf(int bits) => bits >= 64 ? long.MaxValue : (1L << (bits - 1)) - 1;

    private static long Narrow(long raw, int bits) => bits switch
    {
        8 => unchecked((sbyte)raw),
        16 => unchecked((short)raw),
        32 => unchecked((int)raw),
        _ => raw
    };

    private static Value Default(string type) => type switch
    {
        "BOOL" => new BoolValue(false),
        "REAL" => new RealValue(0f),
        _ => new IntValue(type, 0)
    };

    private Place Resolve(Expr e)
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

        if (current is not NameExpr root)
            throw Unsupported("Cible non modélisée (racine autre qu'un nom de variable)", e.Pos);

        TypeState st = _scope.Lookup(root.Name);
        var key = new StringBuilder(root.Name);
        int? bit = null;
        string? hostType = null;

        foreach (Expr seg in segments)
        {
            if (bit is not null)
                throw Unsupported("Accès après un numéro de bit non pris en charge", seg.Pos);

            if (seg is IndexExpr index)
            {
                if (st.Resolution != Resolution.Resolved || st.Dimensions is null)
                    throw Unsupported($"Indexation non résolue : {key} ({st.Resolution})", index.Pos);
                long[] sizes = ParseDims(st.Dimensions, index.Pos);
                if (sizes.Length != index.Indices.Count)
                    throw Unsupported("Indexation partielle d'un tableau non prise en charge", index.Pos);

                var parts = new List<string>();
                for (int k = 0; k < sizes.Length; k++)
                {
                    long idx = EvalInt(index.Indices[k]);
                    if (idx < 0 || idx >= sizes[k])
                        throw new StopException(RunStatus.Fault, $"Index hors limites sur {key} (faute majeure côté contrôleur)", index.Pos);
                    parts.Add(idx.ToString(CultureInfo.InvariantCulture));
                }
                key.Append('[').Append(string.Join(",", parts)).Append(']');
                st = _scope.Index(st, index.Indices.Count);
            }
            else if (seg is MemberExpr member)
            {
                bool allDigits = member.Member.Length > 0 && member.Member.All(char.IsAsciiDigit);
                if (allDigits && st.Resolution == Resolution.Resolved && st.Dimensions is null &&
                    st.Type is not null && IntInfo(st.Type.ToUpperInvariant()).Bits > 0)
                {
                    string host = st.Type.ToUpperInvariant();
                    if (!int.TryParse(member.Member, NumberStyles.None, CultureInfo.InvariantCulture, out int b) || b >= IntInfo(host).Bits)
                        throw Unsupported($"Numéro de bit hors du type {host}", member.Pos);
                    bit = b;
                    hostType = host;
                    st = _scope.Member(st, member.Member);
                }
                else
                {
                    key.Append('.').Append(member.Member);
                    st = _scope.Member(st, member.Member);
                }
            }
        }

        if (st.Resolution != Resolution.Resolved)
            throw Unsupported($"Symbole non résolu ({st.Resolution}) : {key}", e.Pos);
        if (st.Dimensions is not null)
            throw Unsupported($"Tableau complet non pris en charge : {key}", e.Pos);
        string type = (st.Type ?? "").ToUpperInvariant();
        if (!IsModeled(type))
            throw Unsupported($"Type non modélisé : {st.Type} ({key})", e.Pos);

        return new Place(key.ToString(), type, bit, hostType);
    }

    private static long[] ParseDims(string dims, SourcePos pos)
    {
        string[] parts = dims.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        var sizes = new long[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!long.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out sizes[i]))
                throw Unsupported($"Dimensions de tableau illisibles : {dims}", pos);
        }
        return sizes;
    }

    private Value LoadRaw(string key, string type)
    {
        Value? v = State.Get(key);
        if (v is not null) return v;
        _assumptions.Add($"LECTURE_NON_INITIALISEE:{key}");
        return Default(type);
    }

    private Value Load(Place p)
    {
        if (p.Bit is int b)
        {
            var host = (IntValue)LoadRaw(p.Key, p.HostType!);
            return new BoolValue(((host.V >> b) & 1L) != 0);
        }
        return LoadRaw(p.Key, p.Type);
    }

    private void StoreTo(Place p, Value value, SourcePos pos)
    {
        if (p.Bit is int b)
        {
            if (value is not BoolValue bv)
                throw Unsupported("Écriture d'un bit avec une valeur non booléenne", pos);
            var host = (IntValue)LoadRaw(p.Key, p.HostType!);
            long mask = 1L << b;
            long raw = bv.V ? host.V | mask : host.V & ~mask;
            State.Set(p.Key, new IntValue(host.Type, Narrow(raw, IntInfo(host.Type).Bits)));
            return;
        }
        State.Set(p.Key, Convert(value, p.Type, pos));
    }

    private Value Convert(Value v, string type, SourcePos pos)
    {
        switch (type)
        {
            case "BOOL":
                if (v is BoolValue) return v;
                throw Unsupported("Conversion implicite vers BOOL non établie", pos);
            case "REAL":
                if (v is RealValue) return v;
                if (v is IntValue iv) return new RealValue(IntToFloat(iv.V));
                throw Unsupported("Conversion implicite BOOL vers REAL non établie", pos);
            default:
            {
                int bits = IntInfo(type).Bits;
                long raw;
                if (v is IntValue ii)
                {
                    raw = ii.V;
                }
                else if (v is RealValue rv)
                {
                    // Documenté : arrondi à l'entier le plus proche, les moitiés vers l'entier pair.
                    double r = Math.Round((double)rv.V, MidpointRounding.ToEven);
                    bool outside = bits >= 64
                        ? (r >= 9.2233720368547758E18 || r < -9.2233720368547758E18)
                        : (r < MinOf(bits) || r > MaxOf(bits));
                    if (outside)
                        throw Unsupported("Conversion REAL vers entier hors limites : comportement non établi", pos);
                    raw = (long)r;
                }
                else
                {
                    throw Unsupported("Conversion implicite BOOL vers entier non établie", pos);
                }

                if (raw < MinOf(bits) || raw > MaxOf(bits))
                {
                    // Documenté : le contrôleur tronque la partie haute et conserve les bits de poids faible.
                    _assumptions.Add("TRONCATURE_ENTIER_A_L_AFFECTATION");
                    raw = Narrow(raw, bits);
                }
                return new IntValue(type, raw);
            }
        }
    }

    private float IntToFloat(long v)
    {
        if (v > (1L << 24) || v < -(1L << 24))
            _assumptions.Add("ENTIER_VERS_REEL_ARRONDI_IEEE_NON_VERIFIE");
        return (float)v;
    }

    // ------------------------------------------------------------------ expressions

    private bool EvalBool(Expr e)
    {
        Value v = Eval(e);
        if (v is BoolValue b) return b.V;
        throw Unsupported("Condition non booléenne : conversion implicite non établie", e.Pos);
    }

    private long EvalInt(Expr e)
    {
        Value v = Eval(e);
        if (v is IntValue i) return i.V;
        throw Unsupported("Valeur entière attendue", e.Pos);
    }

    private Value Eval(Expr e)
    {
        switch (e)
        {
            case IntLiteral il:
                return EvalIntLiteral(il);
            case RealLiteral rl:
            {
                if (!float.TryParse(rl.Text.Replace("_", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ||
                    float.IsNaN(f) || float.IsInfinity(f))
                    throw Unsupported($"Littéral réel illisible ou hors limites : {rl.Text}", rl.Pos);
                return new RealValue(f);
            }
            case BoolLiteral bl:
                return new BoolValue(bl.Value);
            case StringLiteral sl:
                throw Unsupported("Chaînes de caractères non modélisées", sl.Pos);
            case NameExpr or MemberExpr or IndexExpr:
                return Load(Resolve(e));
            case ParenExpr p:
                return Eval(p.Inner);
            case UnaryExpr u:
                return EvalUnary(u);
            case BinaryExpr b:
                return EvalBinary(b);
            case CallExpr c:
                throw Unsupported($"Fonction non modélisée : {c.Name}", c.Pos);
            default:
                throw Unsupported($"Expression non prise en charge : {e.GetType().Name}", e.Pos);
        }
    }

    private Value EvalIntLiteral(IntLiteral il)
    {
        _assumptions.Add("LITTERAL_ENTIER_TYPE_DINT_OU_LINT_NON_VERIFIE");
        string t = il.Text.Replace("_", "");
        int hash = t.IndexOf('#');
        if (hash >= 0)
        {
            if (!int.TryParse(t.AsSpan(0, hash), NumberStyles.None, CultureInfo.InvariantCulture, out int radix) ||
                (radix != 2 && radix != 8 && radix != 16))
                throw Unsupported($"Base de littéral non prise en charge : {il.Text}", il.Pos);
            long based;
            try
            {
                based = System.Convert.ToInt64(t.Substring(hash + 1), radix);
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
            {
                throw Unsupported($"Littéral en base illisible : {il.Text}", il.Pos);
            }
            if (based > int.MaxValue)
                throw Unsupported($"Littéral en base hors DINT : interprétation non établie ({il.Text})", il.Pos);
            return new IntValue("DINT", based);
        }
        if (!long.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out long v))
            throw Unsupported($"Littéral entier hors limites : {il.Text}", il.Pos);
        return new IntValue(v > int.MaxValue ? "LINT" : "DINT", v);
    }

    private Value EvalUnary(UnaryExpr u)
    {
        Value v = Eval(u.Operand);
        switch (u.Op)
        {
            case "NOT":
                if (v is BoolValue nb) return new BoolValue(!nb.V);
                throw Unsupported("NOT sur un opérande non booléen : sémantique bit à bit non modélisée", u.Pos);
            case "+":
                if (v is IntValue or RealValue) return v;
                throw Unsupported("Plus unaire sur un booléen", u.Pos);
            case "-":
                if (v is RealValue rv) return new RealValue(-rv.V);
                if (v is IntValue iv)
                {
                    string type = PromotedType(iv.Type, "DINT");
                    if (iv.Type is "SINT" or "INT") _assumptions.Add("PROMOTION_ENTIERS_VERS_DINT");
                    long neg = -iv.V; // iv.V est dans la plage d'un LINT ; long.MinValue est exclu ci-dessous
                    if (iv.V == long.MinValue || neg < MinOf(IntInfo(type).Bits) || neg > MaxOf(IntInfo(type).Bits))
                        throw Unsupported("Dépassement de capacité à la négation : comportement non établi", u.Pos);
                    return new IntValue(type, neg);
                }
                throw Unsupported("Négation d'un booléen", u.Pos);
            default:
                throw Unsupported($"Opérateur unaire non modélisé : {u.Op}", u.Pos);
        }
    }

    private Value EvalBinary(BinaryExpr b)
    {
        Value l = Eval(b.Left);
        Value r = Eval(b.Right);
        switch (b.Op)
        {
            case "AND":
            case "OR":
            case "XOR":
            {
                if (l is not BoolValue lb || r is not BoolValue rb)
                    throw Unsupported($"{b.Op} sur des opérandes non booléens : sémantique bit à bit non modélisée", b.Pos);
                _assumptions.Add("EVALUATION_DES_DEUX_OPERANDES_SANS_COURT_CIRCUIT");
                bool res = b.Op == "AND" ? lb.V && rb.V : b.Op == "OR" ? lb.V || rb.V : lb.V ^ rb.V;
                return new BoolValue(res);
            }
            case "=":
            case "<>":
                if (l is BoolValue e1 && r is BoolValue e2)
                    return new BoolValue((e1.V == e2.V) == (b.Op == "="));
                return Compare(b, l, r);
            case "<":
            case ">":
            case "<=":
            case ">=":
                return Compare(b, l, r);
            case "+":
            case "-":
            case "*":
            case "/":
            case "MOD":
                return Arith(b, l, r);
            default:
                throw Unsupported($"Opérateur non modélisé : {b.Op}", b.Pos);
        }
    }

    private Value Compare(BinaryExpr b, Value l, Value r)
    {
        if (l is BoolValue || r is BoolValue)
            throw Unsupported("Comparaison faisant intervenir un booléen non établie", b.Pos);

        int cmp;
        if (l is IntValue li && r is IntValue ri)
        {
            cmp = li.V.CompareTo(ri.V);
        }
        else
        {
            float x = ToFloat(l, b.Pos);
            float y = ToFloat(r, b.Pos);
            if (float.IsNaN(x) || float.IsNaN(y))
                throw Unsupported("Comparaison avec NaN non modélisée", b.Pos);
            cmp = x.CompareTo(y);
        }

        bool res = b.Op switch
        {
            "<" => cmp < 0,
            ">" => cmp > 0,
            "<=" => cmp <= 0,
            ">=" => cmp >= 0,
            "=" => cmp == 0,
            "<>" => cmp != 0,
            _ => throw Unsupported($"Opérateur de comparaison inconnu : {b.Op}", b.Pos)
        };
        return new BoolValue(res);
    }

    private float ToFloat(Value v, SourcePos pos)
    {
        if (v is RealValue rv) return rv.V;
        if (v is IntValue iv) return IntToFloat(iv.V);
        throw Unsupported("Opérande numérique attendu", pos);
    }

    private static string PromotedType(string a, string b)
    {
        int ra = Math.Max(IntInfo(a).Rank, 5);
        int rb = Math.Max(IntInfo(b).Rank, 5);
        return Math.Max(ra, rb) >= 7 ? "LINT" : "DINT";
    }

    private Value Arith(BinaryExpr b, Value l, Value r)
    {
        if (l is BoolValue || r is BoolValue)
            throw Unsupported("Opérande booléen dans une opération arithmétique", b.Pos);

        // Documenté : si un entier et un REAL sont mélangés, l'entier est converti en REAL avant l'opération.
        if (l is RealValue || r is RealValue)
        {
            float x = ToFloat(l, b.Pos);
            float y = ToFloat(r, b.Pos);
            float res;
            switch (b.Op)
            {
                case "+": res = x + y; break;
                case "-": res = x - y; break;
                case "*": res = x * y; break;
                case "/":
                    if (y == 0f) throw Unsupported("Division réelle par zéro : comportement non établi", b.Pos);
                    res = x / y;
                    break;
                default:
                    throw Unsupported($"Opérateur {b.Op} non modélisé sur REAL", b.Pos);
            }
            if (float.IsNaN(res) || float.IsInfinity(res))
                throw Unsupported("Résultat REAL non fini : comportement non établi", b.Pos);
            return new RealValue(res);
        }

        if (l is not IntValue li || r is not IntValue ri)
            throw Unsupported("Opérandes numériques attendus", b.Pos);

        string type = PromotedType(li.Type, ri.Type);
        if ((li.Type is "SINT" or "INT") || (ri.Type is "SINT" or "INT"))
            _assumptions.Add("PROMOTION_ENTIERS_VERS_DINT");

        long a = li.V;
        long c = ri.V;
        long result;
        try
        {
            checked
            {
                switch (b.Op)
                {
                    case "+": result = a + c; break;
                    case "-": result = a - c; break;
                    case "*": result = a * c; break;
                    case "/":
                        if (c == 0) throw Unsupported("Division entière par zéro : comportement non établi", b.Pos);
                        _assumptions.Add("DIVISION_ENTIERE_TRONQUEE_NON_VERIFIEE");
                        result = a / c;
                        break;
                    case "MOD":
                        if (c == 0) throw Unsupported("MOD par zéro : comportement non établi", b.Pos);
                        _assumptions.Add("MOD_SIGNE_DU_DIVIDENDE_NON_VERIFIE");
                        result = a % c;
                        break;
                    default:
                        throw Unsupported($"Opérateur {b.Op} non modélisé sur entiers", b.Pos);
                }
            }
        }
        catch (ArithmeticException)
        {
            throw Unsupported("Dépassement de capacité arithmétique : comportement du contrôleur non établi", b.Pos);
        }

        int bits = IntInfo(type).Bits;
        if (result < MinOf(bits) || result > MaxOf(bits))
            throw Unsupported($"Dépassement de capacité {type} : comportement du contrôleur non établi", b.Pos);
        return new IntValue(type, result);
    }
}

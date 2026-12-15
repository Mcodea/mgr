using System.Globalization;
using Mgr.Core.Ir;

namespace Mgr.Core.Exec;

/// <summary>
/// Interpréteur de référence du sous-ensemble ST, opérant sur l'IR universelle (<see cref="IrStmt"/>) : il ne connaît ni le format
/// source ni le constructeur (R-09) ; la résolution des noms et des types est déjà faite par l'adaptateur. Il n'est PAS qualifié :
/// il n'a pas été confronté à une exécution constructeur. Moyen de vérification : il reste séparé du moteur de migration
/// (aucune dépendance du moteur vers ce dossier). Principes :
///  - ce qui est documenté est implémenté (arrondi REAL vers entier, FOR à pas négatif, …) et la source documentaire à établir
///    est suivie dans <c>docs/INTERPRETE_ST.md</c> ;
///  - ce qui n'est pas établi (dépassement, division par zéro, appels, chaînes, alias, …) arrête l'exécution avec
///    <see cref="RunStatus.Unsupported"/> au lieu de deviner ;
///  - toute hypothèse exercée mais non vérifiée est consignée dans <see cref="ExecutionResult.Assumptions"/>.
/// Un appel à <see cref="Run(IReadOnlyList{IrStmt})"/> exécute UN balayage ; <see cref="State"/> persiste entre les balayages.
/// </summary>
public sealed class IrInterpreter(int maxSteps = 100_000)
{
    private readonly SortedSet<string> _assumptions = new(StringComparer.Ordinal);
    private int _steps;
    private bool _truncated;

    public MachineState State { get; } = new();

    /// <summary>
    /// Horloge de balayage fournie par l'appelant (ms). Les timers ne s'exécutent pas sans elle (Unsupported) : le temps n'est jamais
    /// inventé. Le modèle de temps réel du contrôleur (résolution, repli à 69 minutes) n'est pas reproduit.
    /// </summary>
    public long? CurrentTimeMs { get; set; }

    private enum Flow { Normal, Exit, Return }

    private sealed record Place(string Key, string Type, int? Bit, string? HostType);

    /// <summary>Exécute une routine ST ou RLL (<paramref name="mode"/> : balayage normal, prescan ou postscan, RLL seulement). Toute autre routine, ou une routine OPAQUE, n'est jamais exécutée (Unsupported).</summary>
    public ExecutionResult Run(IrRoutine routine, ScanMode mode = ScanMode.Normal)
    {
        SrcRef at = new("", routine.Name, 0, 0);
        if (string.Equals(routine.Language, "RLL", StringComparison.OrdinalIgnoreCase) && routine.Rungs is not null)
            return RunRungs(routine.Rungs, mode);
        if (mode != ScanMode.Normal)
            return new ExecutionResult(RunStatus.Unsupported, $"Prescan/postscan non modélisé pour le langage {routine.Language}", at, 0, []);
        if (!string.Equals(routine.Language, "ST", StringComparison.OrdinalIgnoreCase) || routine.Body is null)
            return new ExecutionResult(RunStatus.Unsupported, $"Routine « {routine.Name} » non exécutable : langage {routine.Language}, statut {routine.Status}" + (routine.Reason is null ? "" : $" ({routine.Reason})"), at, 0, []);
        return Run(routine.Body);
    }

    public ExecutionResult Run(IReadOnlyList<IrStmt> program)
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

    // ------------------------------------------------------------------ ladder (sous-ensemble : instructions sur bit)

    /// <summary>
    /// Exécute des rungs RLL : seules XIC, XIO, OTE, OTL, OTU sont modélisées (RM018B p. 83-89, vérifiées dans le manuel).
    /// Toute autre instruction, AOI ou instruction inconnue arrête l'exécution (Unsupported). Le rung démarre avec une condition vraie ;
    /// une branche rend le OU de ses jambes. L'ordre d'exécution des jambes (haut vers bas, gauche vers droite) n'est pas établi ici :
    /// hypothèse tracée.
    /// </summary>
    public ExecutionResult RunRungs(IReadOnlyList<IrRung> rungs, ScanMode mode = ScanMode.Normal)
    {
        _assumptions.Clear();
        _steps = 0;
        try
        {
            foreach (IrRung rung in rungs)
            {
                Tick(rung.Src);
                if (rung.Elements is null)
                    throw Unsupported($"Rung {rung.Number} non analysé : {rung.UnknownReason}", rung.Src);
                RllNodes(rung.Elements, true, mode);
            }
            return new ExecutionResult(RunStatus.Completed, null, null, _steps, _assumptions.ToList());
        }
        catch (StopException ex)
        {
            return new ExecutionResult(ex.Status, ex.Message, ex.Pos, _steps, _assumptions.ToList());
        }
    }

    private bool RllNodes(IReadOnlyList<IrRllNode> nodes, bool rungIn, ScanMode mode)
    {
        bool cond = rungIn;
        foreach (IrRllNode n in nodes)
        {
            switch (n)
            {
                case IrRllBranch br:
                {
                    _assumptions.Add("ORDRE_D_EXECUTION_DES_JAMBES_DE_BRANCHE_NON_VERIFIE");
                    bool any = false;
                    foreach (var leg in br.Legs) any |= RllNodes(leg, cond, mode);
                    cond = any;
                    break;
                }
                case IrRllInstr i:
                    Tick(i.Src);
                    cond = RllInstr(i, cond, mode);
                    break;
                default:
                    throw Unsupported($"Élément RLL non pris en charge : {n.GetType().Name}", n.Src);
            }
        }
        return cond;
    }

    /// <summary>
    /// DIV (RM018B p. 395-399, notes de bas de tableau) : Dest = A / B ; si B = 0 : résultat = A pour les entiers et « 1.$ » (+infini)
    /// pour les réels ; quotient entier tronqué. Faute mineure (type 4, code 4) et S:V éventuels non modélisés. Entiers en sources
    /// avec destination REAL : la note ne couvre que « destination ET sources entières » ⇒ Unsupported.
    /// </summary>
    private bool DivInstr(IrRllInstr i, bool rungIn, ScanMode mode)
    {
        if (i.Operands.Count != 3)
            throw Unsupported($"DIV : 3 opérandes attendus, {i.Operands.Count} fourni(s)", i.Src);
        if (mode != ScanMode.Normal || !rungIn) return rungIn;
        Value a = Eval(i.Operands[0]);
        Value b = Eval(i.Operands[1]);
        Place dst = Resolve(i.Operands[2]);
        if (dst.Bit is not null) throw Unsupported("DIV : destination bit non prise en charge", i.Src);
        if (a is BoolValue || b is BoolValue) throw Unsupported("DIV : opérande booléen", i.Src);
        _assumptions.Add("DIV_FAUTE_MINEURE_ET_S_V_PAR_ZERO_NON_MODELISES");

        Value res;
        if (a is IntValue ia && b is IntValue ib)
        {
            if (dst.Type == "REAL")
                throw Unsupported("DIV : sources entières et destination REAL, mode de division non établi", i.Src);
            if (ib.V == 0) { _assumptions.Add("DIV_ENTIERE_PAR_ZERO_RESULTAT_EGAL_A_SOURCE_A"); res = ia; }
            else if (ia.V == long.MinValue && ib.V == -1) throw Unsupported("DIV : dépassement du quotient entier", i.Src);
            else
            {
                _assumptions.Add("DIVISION_ENTIERE_TRONQUEE_NON_VERIFIEE");
                res = new IntValue(ia.Type == "LINT" || ib.Type == "LINT" ? "LINT" : "DINT", ia.V / ib.V);
                _assumptions.Add("PROMOTION_ENTIERS_VERS_DINT");
            }
        }
        else
        {
            float x = ToFloat(a, i.Src), y = ToFloat(b, i.Src);
            if (y == 0f)
            {
                _assumptions.Add("DIV_REELLE_PAR_ZERO_PLUS_INFINI_QUEL_QUE_SOIT_A");
                res = new RealValue(float.PositiveInfinity);
            }
            else
            {
                float q = x / y;
                if (float.IsNaN(q) || float.IsInfinity(q)) throw Unsupported("DIV : résultat REAL non fini hors division par zéro", i.Src);
                res = new RealValue(q);
            }
        }
        _truncated = false;
        StoreTo(dst, res, i.Src);
        if (_truncated) State.Set("S:V", new BoolValue(true));
        (bool zero, bool neg) = State.Get(dst.Key) switch
        {
            IntValue iv => (iv.V == 0, iv.V < 0),
            RealValue rv => (rv.V == 0f, rv.V < 0f),
            _ => (false, false)
        };
        State.Set("S:Z", new BoolValue(zero));
        State.Set("S:N", new BoolValue(neg));
        return rungIn;
    }

    /// <summary>
    /// NEG (Dest = 0 − Source), ABS (valeur absolue), CLR (Dest = 0) et MOD (Dest = A − (tronqué(A/B) × B)) d'après RM018B
    /// (NEG p. 411, ABS p. 380, CLR p. 460, MOD p. 400). MOD : B = 0 ⇒ faute mineure et résultat non décrit ⇒ Unsupported ; MOD sur REAL ⇒
    /// Unsupported (précision de l'algorithme flottant non établie). Indicateurs S:Z/S:N d'après la valeur stockée, S:V sur troncature.
    /// </summary>
    private bool UnaryMathInstr(IrRllInstr i, string name, bool rungIn, ScanMode mode)
    {
        int expected = name switch { "CLR" => 1, "MOD" => 3, _ => 2 };
        if (i.Operands.Count != expected)
            throw Unsupported($"{name} : {expected} opérande(s) attendu(s), {i.Operands.Count} fourni(s)", i.Src);
        if (mode != ScanMode.Normal || !rungIn) return rungIn;

        Place dst = Resolve(i.Operands[^1]);
        if (dst.Bit is not null) throw Unsupported($"{name} : destination bit non prise en charge", i.Src);
        Value res;
        if (name == "CLR")
        {
            res = dst.Type == "REAL" ? new RealValue(0f) : dst.Type == "BOOL" ? throw Unsupported("CLR : destination BOOL non modélisée", i.Src) : new IntValue("DINT", 0);
        }
        else if (name == "MOD")
        {
            Value a = Eval(i.Operands[0]);
            Value b = Eval(i.Operands[1]);
            if (a is not IntValue ia || b is not IntValue ib)
                throw Unsupported("MOD : entiers seulement (REAL non établi)", i.Src);
            if (ib.V == 0) throw Unsupported("MOD : diviseur nul, résultat non décrit (faute mineure type 4 code 4)", i.Src);
            if (ia.V == long.MinValue && ib.V == -1) throw Unsupported("MOD : dépassement", i.Src);
            _assumptions.Add("PROMOTION_ENTIERS_VERS_DINT");
            res = new IntValue(ia.Type == "LINT" || ib.Type == "LINT" ? "LINT" : "DINT", ia.V - (ia.V / ib.V) * ib.V);
        }
        else
        {
            Value v = Eval(i.Operands[0]);
            if (v is BoolValue) throw Unsupported($"{name} : opérande booléen", i.Src);
            if (v is RealValue rv)
                res = new RealValue(name == "NEG" ? -rv.V : Math.Abs(rv.V));
            else
            {
                var iv = (IntValue)v;
                bool negate = name == "NEG" || iv.V < 0;
                if (!negate) { res = iv; }
                else
                {
                    if (iv.V == long.MinValue) throw Unsupported($"{name} : dépassement", i.Src);
                    if (iv.Type is "SINT" or "INT") _assumptions.Add("PROMOTION_ENTIERS_VERS_DINT");
                    string t = PromotedType(iv.Type, "DINT");
                    long neg = -iv.V;
                    if (neg < MinOf(IntInfo(t).Bits) || neg > MaxOf(IntInfo(t).Bits))
                        throw Unsupported($"{name} : dépassement du type promu, comportement non établi", i.Src);
                    res = new IntValue(t, neg);
                }
            }
        }
        _truncated = false;
        StoreTo(dst, res, i.Src);
        if (_truncated) State.Set("S:V", new BoolValue(true));
        (bool zero, bool neg2) = State.Get(dst.Key) switch
        {
            IntValue iv2 => (iv2.V == 0, iv2.V < 0),
            RealValue rv2 => (rv2.V == 0f, rv2.V < 0f),
            _ => (false, false)
        };
        State.Set("S:Z", new BoolValue(zero));
        State.Set("S:N", new BoolValue(neg2));
        _assumptions.Add("INDICATEURS_S_C_EFFACEMENT_DE_S_V_ET_FAUTE_MINEURE_NON_MODELISES");
        return rungIn;
    }

    /// <summary>
    /// AND/OR/XOR/NOT bit à bit (RM018B p. 438-454). Périmètre établi : opérandes et destination entiers signés de MÊME type
    /// (le complément à deux à largeur égale est sans ambiguïté). Types mélangés (le manuel parle d'« extension par zéro »
    /// pour la promotion, ce qui contredit l'extension de signe utilisée ailleurs), non signés, REAL ⇒ Unsupported.
    /// S:Z/S:N d'après la valeur stockée (les indicateurs sont « conditionnels » dans le manuel : sens non précisé ⇒ hypothèse tracée).
    /// </summary>
    private bool BitwiseInstr(IrRllInstr i, string name, bool rungIn, ScanMode mode)
    {
        int expected = name == "NOT" ? 2 : 3;
        if (i.Operands.Count != expected)
            throw Unsupported($"{name} : {expected} opérandes attendus, {i.Operands.Count} fourni(s)", i.Src);
        if (mode != ScanMode.Normal || !rungIn) return rungIn;
        Place dst = Resolve(i.Operands[^1]);
        if (dst.Bit is not null) throw Unsupported($"{name} : destination bit non prise en charge", i.Src);
        var vals = new List<IntValue>();
        for (int k = 0; k < expected - 1; k++)
        {
            Value v = Eval(i.Operands[k]);
            if (v is not IntValue iv || iv.Type is not ("SINT" or "INT" or "DINT" or "LINT"))
                throw Unsupported($"{name} : opérande entier signé attendu", i.Src);
            vals.Add(iv);
        }
        string t = vals[0].Type;
        if (vals.Any(x => x.Type != t) || dst.Type != t)
            throw Unsupported($"{name} : types mélangés, extension par zéro du manuel non établie", i.Src);
        long r = name switch
        {
            "AND" => vals[0].V & vals[1].V,
            "OR" => vals[0].V | vals[1].V,
            "XOR" => vals[0].V ^ vals[1].V,
            _ => ~vals[0].V
        };
        StoreTo(dst, new IntValue(t, r), i.Src);
        State.Set("S:Z", new BoolValue(r == 0));
        State.Set("S:N", new BoolValue(r < 0));
        _assumptions.Add("INDICATEURS_S_Z_S_N_CONDITIONNELS_SENS_NON_PRECISE_POUR_OPERATIONS_BINAIRES");
        return rungIn;
    }

    private static readonly Dictionary<string, string> CompareOps = new(StringComparer.Ordinal)
    {
        ["EQ"] = "=", ["EQU"] = "=", ["NE"] = "<>", ["NEQ"] = "<>", ["GT"] = ">", ["GRT"] = ">",
        ["GE"] = ">=", ["GEQ"] = ">=", ["LT"] = "<", ["LE"] = "<=", ["LEQ"] = "<=",
    };

    private bool RllInstr(IrRllInstr i, bool rungIn, ScanMode mode)
    {
        string name = i.Name.ToUpperInvariant();
        if (i.Kind == "INSTRUCTION" && name is "CTU" or "CTD" or "RES")
            return CounterInstr(i, name, rungIn, mode);
        if (i.Kind == "INSTRUCTION" && name is "MOV" or "MOVE")
        {
            if (i.Operands.Count != 2)
                throw Unsupported($"{name} : 2 opérandes attendus, {i.Operands.Count} fourni(s)", i.Src);
            if (mode != ScanMode.Normal || !rungIn) return rungIn;
            Value src = Eval(i.Operands[0]);
            Place dst = Resolve(i.Operands[1]);
            _truncated = false;
            StoreTo(dst, src, i.Src);
            // RM018B p. 469, 780-781 : valeur trop grande pour la destination ⇒ S:V positionné (et faute mineure si le contrôleur
            // est configuré pour la signaler : configuration non lue). S:N, S:Z, S:C : non modélisés.
            if (_truncated) State.Set("S:V", new BoolValue(true));
            _assumptions.Add("INDICATEURS_S_N_S_Z_S_C_ET_FAUTE_MINEURE_DE_DEPASSEMENT_NON_MODELISES");
            return rungIn;
        }
        if (i.Kind == "INSTRUCTION" && name is "ADD" or "SUB" or "MUL")
        {
            if (i.Operands.Count != 3)
                throw Unsupported($"{name} : 3 opérandes attendus, {i.Operands.Count} fourni(s)", i.Src);
            if (mode != ScanMode.Normal || !rungIn) return rungIn;
            Value a = Eval(i.Operands[0]);
            Value b2 = Eval(i.Operands[1]);
            Place dst = Resolve(i.Operands[2]);
            if (dst.Bit is not null) throw Unsupported($"{name} : destination bit non prise en charge", i.Src);
            // Opération réalisée selon les règles de conversion déjà documentées (promotion, REAL), dépassement du type promu = non établi.
            string op = name == "ADD" ? "+" : name == "SUB" ? "-" : "*";
            Value res = Arith(new IrBinary(i.Operands[0].Type, i.Src, op, i.Operands[0], i.Operands[1]), a, b2);
            _truncated = false;
            StoreTo(dst, res, i.Src);
            if (_truncated) State.Set("S:V", new BoolValue(true));
            // S:Z et S:N d'après la valeur STOCKÉE (RM018B p. 780-781) ; S:C, effacement de S:V et faute mineure non modélisés.
            Value stored = State.Get(dst.Key)!;
            (bool zero, bool neg) = stored switch
            {
                IntValue iv => (iv.V == 0, iv.V < 0),
                RealValue rv => (rv.V == 0f, rv.V < 0f),
                _ => (false, false)
            };
            State.Set("S:Z", new BoolValue(zero));
            State.Set("S:N", new BoolValue(neg));
            _assumptions.Add("INDICATEURS_S_C_EFFACEMENT_DE_S_V_ET_FAUTE_MINEURE_NON_MODELISES");
            return rungIn;
        }
        if (i.Kind == "INSTRUCTION" && name is "AND" or "OR" or "XOR" or "NOT")
            return BitwiseInstr(i, name, rungIn, mode);
        if (i.Kind == "INSTRUCTION" && name is "NEG" or "ABS" or "CLR" or "MOD")
            return UnaryMathInstr(i, name, rungIn, mode);
        if (i.Kind == "INSTRUCTION" && name == "DIV")
            return DivInstr(i, rungIn, mode);
        if (i.Kind == "INSTRUCTION" && name == "LES")
            throw Unsupported("LES : ancien mnémonyme ambigu (LT d'après RM014, LE d'après RM018B/RM003Z) ; non exécuté", i.Src);
        if (i.Kind == "INSTRUCTION" && CompareOps.TryGetValue(name, out string? cmpOp))
        {
            if (i.Operands.Count != 2)
                throw Unsupported($"{name} : 2 opérandes attendus, {i.Operands.Count} fourni(s)", i.Src);
            if (mode != ScanMode.Normal || !rungIn) return rungIn;
            Value a = Eval(i.Operands[0]);
            Value b2 = Eval(i.Operands[1]);
            return CompareValues(cmpOp, i.Src, a, b2, nanDocumented: true);
        }
        if (i.Kind == "INSTRUCTION" && name is "TON" or "TOF" or "RTO")
            return TimerInstr(i, name, rungIn, mode);
        if (i.Kind != "INSTRUCTION" || name is not ("XIC" or "XIO" or "OTE" or "OTL" or "OTU"))
            throw Unsupported($"Instruction ladder non modélisée : {i.Name} ({i.Kind})", i.Src);
        if (i.Operands.Count != 1)
            throw Unsupported($"{name} : un opérande attendu, {i.Operands.Count} fourni(s)", i.Src);
        Place p = Resolve(i.Operands[0]);
        if (p.Type != "BOOL")
            throw Unsupported($"{name} : opérande BOOL attendu, {p.Type} fourni", i.Src);

        if (mode != ScanMode.Normal)
        {
            // Prescan/postscan : XIC, XIO, OTL, OTU = sans action ; OTE efface le bit (RM018B p. 83, 87-89).
            if (name == "OTE") StoreTo(p, new BoolValue(false), i.Src);
            return rungIn;
        }

        switch (name)
        {
            case "XIC":
                return rungIn && ((BoolValue)Load(p)).V;
            case "XIO":
                return rungIn && !((BoolValue)Load(p)).V;
            case "OTE":
                StoreTo(p, new BoolValue(rungIn), i.Src);
                return rungIn;
            case "OTL":
                if (rungIn) StoreTo(p, new BoolValue(true), i.Src);
                return rungIn;
            default: // OTU
                if (rungIn) StoreTo(p, new BoolValue(false), i.Src);
                return rungIn;
        }
    }

    /// <summary>
    /// CTU / CTD / RES sur COUNTER (et RES sur TIMER), d'après les organigrammes de 1756-RM018B (CTU p. 99-100, CTD p. 94-95) et le
    /// tableau de RES (p. 105-106), relus sur les pages rendues. Les opérandes Preset/Accum sont des pseudo-opérandes miroirs de
    /// .PRE/.ACC : les valeurs du tag (état) font foi (hypothèse tracée). Un dépassement de capacité de .ACC n'est PAS décrit
    /// (valeur résultante non établie) ⇒ Unsupported.
    /// </summary>
    private bool CounterInstr(IrRllInstr i, string name, bool rungIn, ScanMode mode)
    {
        int expected = name == "RES" ? 1 : 3;
        if (i.Operands.Count != expected)
            throw Unsupported($"{name} : {expected} opérande(s) attendu(s), {i.Operands.Count} fourni(s)", i.Src);
        (string key, IrType t) = PathOf(i.Operands[0]);
        RequireResolved(t, key, i.Src);
        if (t.Kind != IrType.Structure && t.Kind != IrType.Aoi && t.Kind != IrType.Elementary)
            throw Unsupported($"{name} : opérande structuré attendu ({key})", i.Src);
        string st = t.Name.ToUpperInvariant();

        bool B(string m) => ((BoolValue)LoadRaw($"{key}.{m}", "BOOL")).V;
        void SetB(string m, bool v) => State.Set($"{key}.{m}", new BoolValue(v));
        long D(string m) => ((IntValue)LoadRaw($"{key}.{m}", "DINT")).V;

        if (name == "RES")
        {
            if (st is not ("COUNTER" or "TIMER"))
                throw Unsupported($"RES : type {t.Name} non modélisé (COUNTER et TIMER seulement)", i.Src);
            if (mode != ScanMode.Normal || !rungIn) return rungIn; // prescan/postscan : N/A ; rung faux : aucune action
            _assumptions.Add("RES_EFFACE_ACC_ET_TOUS_LES_BITS_D_ETAT_DE_LA_STRUCTURE");
            State.Set($"{key}.ACC", new IntValue("DINT", 0));
            foreach (string bit in st == "COUNTER" ? ["CU", "CD", "DN", "OV", "UN"] : new[] { "EN", "TT", "DN" }) SetB(bit, false);
            return rungIn;
        }

        if (st != "COUNTER") throw Unsupported($"{name} : opérande COUNTER attendu, {t.Name} fourni", i.Src);
        string flag = name == "CTU" ? "CU" : "CD";

        if (mode == ScanMode.Prescan) { SetB(flag, true); return rungIn; }
        if (mode == ScanMode.Postscan) return rungIn;

        _assumptions.Add("PRESET_ET_ACCUM_OPERANDES_IGNORES_VALEURS_DU_TAG_UTILISEES");

        void UpdateDone()
        {
            if (!B("OV") && !B("UN")) SetB("DN", !(D("ACC") < D("PRE")));
        }

        if (!rungIn)
        {
            SetB(flag, false);
            UpdateDone();
            return rungIn;
        }

        if (!B(flag))
        {
            SetB(flag, true);
            long acc = D("ACC");
            long next = name == "CTU" ? acc + 1 : acc - 1;
            if (next > int.MaxValue || next < int.MinValue)
                throw Unsupported($"{name} : dépassement de .ACC non décrit par le manuel (valeur résultante non établie)", i.Src);
            State.Set($"{key}.ACC", new IntValue("DINT", next));
        }
        UpdateDone();
        return rungIn;
    }

    /// <summary>
    /// TON, TOF, RTO (ladder, structure TIMER, base 1 ms) d'après les tableaux d'exécution et organigrammes de 1756-RM018B :
    /// TON p. 130-131, RTO p. 110-111, TOF p. 121-122 (relus sur les pages rendues). Le temps vient de <see cref="CurrentTimeMs"/> ;
    /// l'instant du dernier balayage (last_time) est un état caché (clé « &lt;timer&gt;.#last_time »). RTO « rung vrai » suit le même
    /// organigramme que TON ; TOF « rung faux » est son symétrique (DN effacé à l'échéance, EN effacé en fin).
    /// </summary>
    private bool TimerInstr(IrRllInstr i, string name, bool rungIn, ScanMode mode)
    {
        if (i.Operands.Count != 3)
            throw Unsupported($"{name} : 3 opérandes attendus, {i.Operands.Count} fourni(s)", i.Src);
        (string key, IrType t) = PathOf(i.Operands[0]);
        RequireResolved(t, key, i.Src);
        if (!string.Equals(t.Name, "TIMER", StringComparison.OrdinalIgnoreCase))
            throw Unsupported($"{name} : opérande TIMER attendu, {t.Name} fourni (TIMER_T non modélisé)", i.Src);

        void SetB(string m, bool v) => State.Set($"{key}.{m}", new BoolValue(v));
        bool B(string m) => ((BoolValue)LoadRaw($"{key}.{m}", "BOOL")).V;
        long D(string m) => ((IntValue)LoadRaw($"{key}.{m}", "DINT")).V;
        void SetAcc(long v) => State.Set($"{key}.ACC", new IntValue("DINT", v));
        string lastKey = $"{key}.#last_time";

        if (mode != ScanMode.Normal)
        {
            // Prescan/postscan : TON efface tout et ACC = 0 ; RTO prescan : EN, TT effacés, postscan N/A ; TOF : tout effacé et ACC = PRE.
            if (name == "RTO" && mode == ScanMode.Postscan) return rungIn;
            SetB("EN", false); SetB("TT", false);
            if (name == "TON") { SetB("DN", false); SetAcc(0); }
            if (name == "TOF") { SetB("DN", false); SetAcc(D("PRE")); }
            return rungIn;
        }

        // Cas sans accumulation.
        if (name == "TON" && !rungIn)
        {
            SetB("EN", false); SetB("TT", false); SetB("DN", false); SetAcc(0);
            return rungIn;
        }
        if (name == "RTO" && !rungIn)
        {
            SetB("EN", false); SetB("TT", false);
            return rungIn;
        }
        if (name == "TOF" && rungIn)
        {
            SetB("EN", true); SetB("TT", false); SetB("DN", true); SetAcc(0);
            return rungIn;
        }

        // Organigramme avec accumulation : TON/RTO (rung vrai) ou TOF (rung faux).
        _assumptions.Add("PRESET_ET_ACCUM_OPERANDES_IGNORES_VALEURS_DU_TAG_UTILISEES");
        if (CurrentTimeMs is not long now)
            throw Unsupported($"{name} : horloge de balayage non fournie (CurrentTimeMs) ; le temps n'est jamais inventé", i.Src);
        _assumptions.Add("HORLOGE_FOURNIE_PAR_L_APPELANT_REPLI_69_MINUTES_NON_MODELISE");
        if (D("PRE") < 0 || D("ACC") < 0)
            throw new StopException(RunStatus.Fault, $"{name} : faute majeure type 4 code 34 (.PRE ou .ACC négatif)", i.Src);

        bool off = name == "TOF";
        SetB("TT", true);
        // TON/RTO : « DN vrai » interrompt l'accumulation ; « EN faux » amorce last_time.
        // TOF     : « DN faux » interrompt l'accumulation ; « EN vrai » amorce last_time.
        if (off ? !B("DN") : B("DN"))
        {
            SetB("TT", false);
        }
        else if (off ? B("EN") : !B("EN"))
        {
            State.Set(lastKey, new IntValue("LINT", now));
        }
        else
        {
            if (State.Get(lastKey) is not IntValue last)
                throw Unsupported($"{name} : instant du dernier balayage inconnu (état initial incohérent)", i.Src);
            long acc = D("ACC") + (now - last.V);
            State.Set(lastKey, new IntValue("LINT", now));
            bool done;
            if (acc > int.MaxValue) { SetAcc(int.MaxValue); done = true; }
            else { SetAcc(acc); done = acc >= D("PRE"); }
            if (done)
            {
                SetB("TT", false);
                SetB("DN", !off);
            }
        }
        SetB("EN", !off);
        return rungIn;
    }

    // ------------------------------------------------------------------ instructions

    private static StopException Unsupported(string message, SrcRef pos) => new(RunStatus.Unsupported, message, pos);

    private void Tick(SrcRef pos)
    {
        _steps++;
        if (_steps > maxSteps)
            throw new StopException(RunStatus.Fault, "Boucle trop longue : limite d'étapes atteinte", pos);
    }

    private Flow ExecBlock(IReadOnlyList<IrStmt> list, int depth)
    {
        foreach (IrStmt s in list)
        {
            Flow f = Exec(s, depth);
            if (f != Flow.Normal) return f;
        }
        return Flow.Normal;
    }

    private Flow Exec(IrStmt s, int depth)
    {
        Tick(s.Src);
        switch (s)
        {
            case IrAssign a:
            {
                if (a.NonRetentive) _assumptions.Add("AFFECTATION_NON_RETENTIVE_TRAITEE_COMME_AFFECTATION_SIMPLE");
                Value v = Eval(a.Value);
                Place p = Resolve(a.Target);
                StoreTo(p, v, a.Src);
                return Flow.Normal;
            }
            case IrIf i:
            {
                foreach (IrBranch b in i.Branches)
                {
                    if (EvalBool(b.Condition)) return ExecBlock(b.Body, depth);
                }
                return i.Else is null ? Flow.Normal : ExecBlock(i.Else, depth);
            }
            case IrCase c:
                return ExecCase(c, depth);
            case IrFor f:
                return ExecFor(f, depth);
            case IrWhile w:
            {
                while (EvalBool(w.Condition))
                {
                    Tick(w.Src);
                    Flow fl = ExecBlock(w.Body, depth + 1);
                    if (fl == Flow.Exit) break;
                    if (fl == Flow.Return) return Flow.Return;
                }
                return Flow.Normal;
            }
            case IrRepeat r:
            {
                do
                {
                    Tick(r.Src);
                    Flow fl = ExecBlock(r.Body, depth + 1);
                    if (fl == Flow.Exit) break;
                    if (fl == Flow.Return) return Flow.Return;
                } while (!EvalBool(r.Until));
                return Flow.Normal;
            }
            case IrExit x:
                if (depth == 0) throw Unsupported("EXIT hors d'une boucle : comportement non établi", x.Src);
                return Flow.Exit;
            case IrReturn:
                return Flow.Return;
            case IrCallStmt call:
                throw Unsupported($"Instruction ou fonction non modélisée : {call.Call.Callee}", call.Src);
            case IrUnknownStmt u:
                throw Unsupported($"Instruction non analysée : {u.Text}", u.Src);
            default:
                throw Unsupported($"Instruction non prise en charge : {s.GetType().Name}", s.Src);
        }
    }

    private Flow ExecCase(IrCase c, int depth)
    {
        Value sel = Eval(c.Selector);
        if (sel is not IntValue si) throw Unsupported("Sélecteur CASE non entier", c.Src);
        _assumptions.Add("CASE_SEMANTIQUE_STANDARD_NON_VERIFIEE");
        foreach (IrCaseBranch b in c.Branches)
        {
            foreach (string label in b.Labels)
            {
                (long lo, long hi) = ParseLabel(label, c.Src);
                if (si.V >= lo && si.V <= hi) return ExecBlock(b.Body, depth);
            }
        }
        return c.Else is null ? Flow.Normal : ExecBlock(c.Else, depth);
    }

    /// <summary>Étiquette CASE : entier, entier signé, entier en base, ou intervalle « a..b » de ces formes. Tout autre cas (constante nommée, …) est non pris en charge.</summary>
    private (long Lo, long Hi) ParseLabel(string label, SrcRef pos)
    {
        int dots = label.IndexOf("..", StringComparison.Ordinal);
        if (dots < 0)
        {
            long v = LabelInt(label, pos);
            return (v, v);
        }
        long lo = LabelInt(label[..dots], pos);
        long hi = LabelInt(label[(dots + 2)..], pos);
        return (lo, hi);
    }

    private long LabelInt(string text, SrcRef pos)
    {
        string t = text.Trim();
        bool neg = false;
        if (t.StartsWith('-')) { neg = true; t = t[1..]; }
        else if (t.StartsWith('+')) t = t[1..];
        if (t.Length == 0 || !char.IsAsciiDigit(t[0]))
            throw Unsupported($"Étiquette CASE non entière littérale : « {text} »", pos);
        long v = ParseIntLiteral(t, pos);
        return neg ? -v : v;
    }

    private Flow ExecFor(IrFor f, int depth)
    {
        Place counter = Resolve(f.Variable);
        if (counter.Bit is not null || counter.Type is not ("SINT" or "INT" or "DINT"))
            throw Unsupported("Variable de boucle FOR non entière (SINT, INT ou DINT attendu)", f.Src);

        long from = EvalInt(f.From);
        long to = EvalInt(f.To);
        long by = f.By is null ? 1 : EvalInt(f.By);
        _assumptions.Add("FOR_BORNES_ET_PAS_EVALUES_UNE_SEULE_FOIS");
        _assumptions.Add("FOR_COMPTEUR_GERE_PAR_L_INTERPRETEUR_MODIFICATIONS_DU_CORPS_IGNOREES");

        long cur = from;
        StoreTo(counter, new IntValue("DINT", cur), f.Src);
        while (true)
        {
            // Pas positif : fin quand l'indice dépasse la valeur terminale ; pas négatif : fin quand il passe en dessous.
            bool finished = by >= 0 ? cur > to : cur < to;
            if (finished)
            {
                _assumptions.Add("FOR_VALEUR_FINALE_DU_COMPTEUR_NON_VERIFIEE");
                return Flow.Normal;
            }
            Tick(f.Src);
            Flow fl = ExecBlock(f.Body, depth + 1);
            if (fl == Flow.Exit) return Flow.Normal;
            if (fl == Flow.Return) return Flow.Return;
            try
            {
                cur = checked(cur + by);
            }
            catch (OverflowException)
            {
                throw Unsupported("Dépassement du compteur de boucle FOR", f.Src);
            }
            StoreTo(counter, new IntValue("DINT", cur), f.Src);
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

    /// <summary>Clé d'état et type (IR) d'une référence variable / membre / élément de tableau ; le dernier niveau n'est pas encore contrôlé.</summary>
    private (string Key, IrType Type) PathOf(IrExpr e)
    {
        switch (e)
        {
            case IrVarRef v:
                if (v.AliasFor is not null)
                    throw Unsupported($"Alias non modélisé : {v.Name} → {v.AliasFor}", e.Src);
                return (v.Name, v.Type);
            case IrMember m:
            {
                (string key, IrType t) = PathOf(m.Target);
                RequireResolved(t, key, e.Src);
                if (t.Kind is not (IrType.Structure or IrType.Aoi))
                    throw Unsupported($"Membre « {m.Member} » d'un type non structuré ({t.Name}) : {key}", e.Src);
                return (key + "." + m.Member, m.Type);
            }
            case IrIndex ix:
            {
                (string key, IrType t) = PathOf(ix.Target);
                RequireResolved(t, key, e.Src);
                if (t.Kind != IrType.Array) throw Unsupported($"Indexation d'un type non tableau : {key}", e.Src);
                long[] sizes = ParseDims(t.Name, e.Src);
                if (sizes.Length != ix.Indices.Count)
                    throw Unsupported("Indexation partielle d'un tableau non prise en charge", e.Src);
                var parts = new List<string>();
                for (int k = 0; k < sizes.Length; k++)
                {
                    long idx = EvalInt(ix.Indices[k]);
                    if (idx < 0 || idx >= sizes[k])
                        throw new StopException(RunStatus.Fault, $"Index hors limites sur {key} (faute majeure côté contrôleur)", ix.Src);
                    parts.Add(idx.ToString(CultureInfo.InvariantCulture));
                }
                return (key + "[" + string.Join(",", parts) + "]", ix.Type);
            }
            default:
                throw Unsupported("Cible non modélisée (racine autre qu'un nom de variable)", e.Src);
        }
    }

    private static void RequireResolved(IrType t, string key, SrcRef pos)
    {
        if (t.IsUnknown) throw Unsupported($"Symbole non résolu ({t.Reason}) : {key}", pos);
    }

    private static long[] ParseDims(string arrayTypeName, SrcRef pos)
    {
        // Forme produite par l'IR : « ARRAY[3,4] OF DINT ».
        int open = arrayTypeName.IndexOf('[');
        int close = arrayTypeName.IndexOf(']');
        if (!arrayTypeName.StartsWith("ARRAY[", StringComparison.Ordinal) || close < open)
            throw Unsupported($"Dimensions de tableau illisibles : {arrayTypeName}", pos);
        string[] parts = arrayTypeName[(open + 1)..close].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var sizes = new long[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!long.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out sizes[i]))
                throw Unsupported($"Dimensions de tableau illisibles : {arrayTypeName}", pos);
        }
        return sizes;
    }

    private Place Resolve(IrExpr e)
    {
        if (e is IrBitVar)
            throw Unsupported("Accès bit à indice variable non pris en charge", e.Src);

        if (e is IrBit bit)
        {
            (string hkey, IrType ht) = PathOf(bit.Target);
            RequireResolved(ht, hkey, e.Src);
            string host = ht.Name.ToUpperInvariant();
            if (ht.Kind != IrType.Elementary || IntInfo(host).Bits == 0)
                throw Unsupported($"Accès bit sur un type non entier modélisé : {ht.Name} ({hkey})", e.Src);
            if (bit.Bit < 0 || bit.Bit >= IntInfo(host).Bits)
                throw Unsupported($"Numéro de bit hors du type {host}", e.Src);
            return new Place(hkey, "BOOL", bit.Bit, host);
        }

        (string key, IrType t) = PathOf(e);
        RequireResolved(t, key, e.Src);
        if (t.Kind == IrType.Array)
            throw Unsupported($"Tableau complet non pris en charge : {key}", e.Src);
        string type = t.Name.ToUpperInvariant();
        if (t.Kind != IrType.Elementary || !IsModeled(type))
            throw Unsupported($"Type non modélisé : {t.Name} ({key})", e.Src);
        return new Place(key, type, null, null);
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

    private void StoreTo(Place p, Value value, SrcRef pos)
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

    private Value Convert(Value v, string type, SrcRef pos)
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
                    // Arrondi à l'entier le plus proche, les moitiés vers l'entier pair (comportement revendiqué documenté).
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
                    // Le contrôleur tronque la partie haute et conserve les bits de poids faible (comportement revendiqué documenté).
                    _assumptions.Add("TRONCATURE_ENTIER_A_L_AFFECTATION");
                    _truncated = true;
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

    private bool EvalBool(IrExpr e)
    {
        Value v = Eval(e);
        if (v is BoolValue b) return b.V;
        throw Unsupported("Condition non booléenne : conversion implicite non établie", e.Src);
    }

    private long EvalInt(IrExpr e)
    {
        Value v = Eval(e);
        if (v is IntValue i) return i.V;
        throw Unsupported("Valeur entière attendue", e.Src);
    }

    private Value Eval(IrExpr e)
    {
        switch (e)
        {
            case IrLiteral l:
                return EvalLiteral(l);
            case IrVarRef or IrMember or IrIndex or IrBit or IrBitVar:
                return Load(Resolve(e));
            case IrUnary u:
                return EvalUnary(u);
            case IrBinary b:
                return EvalBinary(b);
            case IrCall c:
                throw Unsupported($"Fonction non modélisée : {c.Callee}", c.Src);
            default:
                throw Unsupported($"Expression non prise en charge : {e.GetType().Name}", e.Src);
        }
    }

    private Value EvalLiteral(IrLiteral l)
    {
        if (l.Type.IsUnknown) throw Unsupported($"Littéral non interprété : {l.Text} ({l.Type.Reason})", l.Src);
        switch (l.Type.Name)
        {
            case "BOOL":
                if (string.Equals(l.Text, "TRUE", StringComparison.OrdinalIgnoreCase)) return new BoolValue(true);
                if (string.Equals(l.Text, "FALSE", StringComparison.OrdinalIgnoreCase)) return new BoolValue(false);
                throw Unsupported($"Littéral booléen illisible : {l.Text}", l.Src);
            case "ANY_REAL":
            {
                if (!float.TryParse(l.Text.Replace("_", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ||
                    float.IsNaN(f) || float.IsInfinity(f))
                    throw Unsupported($"Littéral réel illisible ou hors limites : {l.Text}", l.Src);
                return new RealValue(f);
            }
            case "ANY_STRING":
                throw Unsupported("Chaînes de caractères non modélisées", l.Src);
            case "ANY_INT":
                return EvalIntLiteral(l.Text, l.Src);
            default:
                throw Unsupported($"Littéral de type non modélisé : {l.Type.Name} ({l.Text})", l.Src);
        }
    }

    private long ParseIntLiteral(string text, SrcRef pos)
    {
        string t = text.Replace("_", "");
        int hash = t.IndexOf('#');
        if (hash >= 0)
        {
            if (!int.TryParse(t.AsSpan(0, hash), NumberStyles.None, CultureInfo.InvariantCulture, out int radix) ||
                (radix != 2 && radix != 8 && radix != 16))
                throw Unsupported($"Base de littéral non prise en charge : {text}", pos);
            long based;
            try
            {
                based = System.Convert.ToInt64(t[(hash + 1)..], radix);
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
            {
                throw Unsupported($"Littéral en base illisible : {text}", pos);
            }
            if (based > int.MaxValue)
                throw Unsupported($"Littéral en base hors DINT : interprétation non établie ({text})", pos);
            return based;
        }
        if (!long.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out long v))
            throw Unsupported($"Littéral entier hors limites : {text}", pos);
        return v;
    }

    private Value EvalIntLiteral(string text, SrcRef pos)
    {
        _assumptions.Add("LITTERAL_ENTIER_TYPE_DINT_OU_LINT_NON_VERIFIE");
        long v = ParseIntLiteral(text, pos);
        return new IntValue(v > int.MaxValue ? "LINT" : "DINT", v);
    }

    private Value EvalUnary(IrUnary u)
    {
        Value v = Eval(u.Operand);
        switch (u.Op)
        {
            case "NOT":
                if (v is BoolValue nb) return new BoolValue(!nb.V);
                throw Unsupported("NOT sur un opérande non booléen : sémantique bit à bit non modélisée", u.Src);
            case "+":
                if (v is IntValue or RealValue) return v;
                throw Unsupported("Plus unaire sur un booléen", u.Src);
            case "-":
                if (v is RealValue rv) return new RealValue(-rv.V);
                if (v is IntValue iv)
                {
                    string type = PromotedType(iv.Type, "DINT");
                    if (iv.Type is "SINT" or "INT") _assumptions.Add("PROMOTION_ENTIERS_VERS_DINT");
                    if (iv.V == long.MinValue)
                        throw Unsupported("Dépassement de capacité à la négation : comportement non établi", u.Src);
                    long neg = -iv.V;
                    if (neg < MinOf(IntInfo(type).Bits) || neg > MaxOf(IntInfo(type).Bits))
                        throw Unsupported("Dépassement de capacité à la négation : comportement non établi", u.Src);
                    return new IntValue(type, neg);
                }
                throw Unsupported("Négation d'un booléen", u.Src);
            default:
                throw Unsupported($"Opérateur unaire non modélisé : {u.Op}", u.Src);
        }
    }

    private Value EvalBinary(IrBinary b)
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
                    throw Unsupported($"{b.Op} sur des opérandes non booléens : sémantique bit à bit non modélisée", b.Src);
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
                throw Unsupported($"Opérateur non modélisé : {b.Op}", b.Src);
        }
    }

    private Value Compare(IrBinary b, Value l, Value r) => new BoolValue(CompareValues(b.Op, b.Src, l, r, nanDocumented: false));

    /// <summary>
    /// Comparaison numérique. <paramref name="nanDocumented"/> : comportement NaN du manuel (instructions ladder de comparaison : faux pour
    /// =, &lt;, &gt;, &lt;=, &gt;= ; vrai pour &lt;&gt;) ; sinon NaN ⇒ Unsupported (opérateurs ST : non établi).
    /// </summary>
    private bool CompareValues(string op, SrcRef pos, Value l, Value r, bool nanDocumented)
    {
        if (l is BoolValue || r is BoolValue)
            throw Unsupported("Comparaison faisant intervenir un booléen non établie", pos);

        int cmp;
        if (l is IntValue li && r is IntValue ri)
        {
            cmp = li.V.CompareTo(ri.V);
        }
        else
        {
            float x = ToFloat(l, pos);
            float y = ToFloat(r, pos);
            if (float.IsNaN(x) || float.IsNaN(y))
            {
                if (!nanDocumented) throw Unsupported("Comparaison avec NaN non modélisée", pos);
                return op == "<>";
            }
            cmp = x.CompareTo(y);
        }

        return op switch
        {
            "<" => cmp < 0,
            ">" => cmp > 0,
            "<=" => cmp <= 0,
            ">=" => cmp >= 0,
            "=" => cmp == 0,
            "<>" => cmp != 0,
            _ => throw Unsupported($"Opérateur de comparaison inconnu : {op}", pos)
        };
    }

    private float ToFloat(Value v, SrcRef pos)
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

    private Value Arith(IrBinary b, Value l, Value r)
    {
        if (l is BoolValue || r is BoolValue)
            throw Unsupported("Opérande booléen dans une opération arithmétique", b.Src);

        // Si un entier et un REAL sont mélangés, l'entier est converti en REAL avant l'opération (comportement revendiqué documenté).
        if (l is RealValue || r is RealValue)
        {
            float x = ToFloat(l, b.Src);
            float y = ToFloat(r, b.Src);
            float res;
            switch (b.Op)
            {
                case "+": res = x + y; break;
                case "-": res = x - y; break;
                case "*": res = x * y; break;
                case "/":
                    if (y == 0f) throw Unsupported("Division réelle par zéro : comportement non établi", b.Src);
                    res = x / y;
                    break;
                default:
                    throw Unsupported($"Opérateur {b.Op} non modélisé sur REAL", b.Src);
            }
            if (float.IsNaN(res) || float.IsInfinity(res))
                throw Unsupported("Résultat REAL non fini : comportement non établi", b.Src);
            return new RealValue(res);
        }

        if (l is not IntValue li || r is not IntValue ri)
            throw Unsupported("Opérandes numériques attendus", b.Src);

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
                        if (c == 0) throw Unsupported("Division entière par zéro : comportement non établi", b.Src);
                        _assumptions.Add("DIVISION_ENTIERE_TRONQUEE_NON_VERIFIEE");
                        result = a / c;
                        break;
                    case "MOD":
                        if (c == 0) throw Unsupported("MOD par zéro : comportement non établi", b.Src);
                        _assumptions.Add("MOD_SIGNE_DU_DIVIDENDE_NON_VERIFIE");
                        result = a % c;
                        break;
                    default:
                        throw Unsupported($"Opérateur {b.Op} non modélisé sur entiers", b.Src);
                }
            }
        }
        catch (ArithmeticException)
        {
            throw Unsupported("Dépassement de capacité arithmétique : comportement du contrôleur non établi", b.Src);
        }

        int bits = IntInfo(type).Bits;
        if (result < MinOf(bits) || result > MaxOf(bits))
            throw Unsupported($"Dépassement de capacité {type} : comportement du contrôleur non établi", b.Src);
        return new IntValue(type, result);
    }
}

using System.Globalization;
using Mgr.Adapters.Logix.Catalog;
using Mgr.Adapters.Logix.Source;
using Mgr.Adapters.Logix.Rll;
using Mgr.Adapters.Logix.St;
using Mgr.Core.Ir;

namespace Mgr.Adapters.Logix;

/// <summary>
/// Construction de l'IR typée (couche b) à partir du modèle source Logix.
/// Portée J1a : typage des références et des expressions ; AUCUNE règle de conversion implicite ni sémantique
/// d'instruction n'est encodée (tâches P2 soumises à relecture indépendante, R-12). Tout ce qui ne peut pas être
/// typé avec certitude reçoit un type INCONNU motivé.
/// </summary>
public sealed class IrBuilder
{
    public const string IrVersion = "0.1.0-j1a";

    private readonly SourceProject _src;
    private readonly TypeCatalog _cat;
    private readonly Dictionary<string, DataTypeDef> _udts;
    private readonly Dictionary<string, AoiDef> _aois;
    private readonly List<IrDiagnostic> _diags = [];
    private static readonly StringComparer Cmp = StringComparer.OrdinalIgnoreCase;

    private IrBuilder(SourceProject src, TypeCatalog cat)
    {
        _src = src;
        _cat = cat;
        // Un nom défini plusieurs fois est ambigu : il n'est jamais résolu « au premier trouvé ».
        // Les exports de projet complets contiennent des déclarations « Class="ProductDefined" » des types prédéfinis (BOOL, TIMER…).
        // Une telle déclaration d'un type que le catalogue connaît n'est pas un doublon de type utilisateur : le catalogue prévaut,
        // la déclaration n'est pas utilisée et reste signalée (avertissement agrégé) ; ses membres ne sont pas comparés au catalogue.
        var productDefined = src.DataTypes.Where(d => string.Equals(d.Class, "ProductDefined", StringComparison.OrdinalIgnoreCase)
            && (cat.Elementary.Contains(d.Name) || cat.Structures.ContainsKey(d.Name))).ToList();
        if (productDefined.Count > 0)
            Diag("AVERTISSEMENT", "IR-DUP-03", $"{productDefined.Count} déclaration(s) de type prédéfini (Class=\"ProductDefined\") ignorée(s) au profit du catalogue (membres non comparés) : "
                + string.Join(", ", productDefined.Select(d => d.Name).Take(8)) + (productDefined.Count > 8 ? ", …" : ""), null);
        var pdSet = productDefined.ToHashSet();
        _udts = Unique(src.DataTypes.Where(d => !pdSet.Contains(d)), d => d.Name, "type utilisateur (UDT)");
        _aois = Unique(src.AddOnInstructions, a => a.Name, "AOI");
        foreach (var n in _udts.Keys.Where(_aois.ContainsKey).Concat(_udts.Keys.Concat(_aois.Keys).Where(k => cat.Elementary.Contains(k) || cat.Structures.ContainsKey(k))).ToList())
        {
            Diag("ERREUR", "IR-DUP-02", $"le nom de type « {n} » est défini plusieurs fois (UDT, AOI ou type prédéfini)", null);
            _ambiguousTypes.Add(n);
        }
        Unique(src.ControllerTags, t => t.Name, "tag de portée contrôleur");
        Unique(src.Programs, p => p.Name, "programme");
        Unique(src.Tasks, t => t.Name, "tâche");
        foreach (var p in src.Programs)
        {
            Unique(p.Tags, t => t.Name, $"tag du programme {p.Name}");
            Unique(p.Routines, r => r.Name, $"routine du programme {p.Name}");
        }
        foreach (var a in src.AddOnInstructions)
        {
            Unique(a.Parameters.Concat(a.LocalTags), t => t.Name, $"paramètre ou tag local de l'AOI {a.Name}");
            Unique(a.Routines, r => r.Name, $"routine de l'AOI {a.Name}");
        }
    }

    private readonly HashSet<string> _ambiguousTypes = new(StringComparer.OrdinalIgnoreCase);

    private Dictionary<string, T> Unique<T>(IEnumerable<T> items, Func<T, string> name, string what)
    {
        var result = new Dictionary<string, T>(Cmp);
        foreach (var g in items.GroupBy(name, Cmp))
        {
            if (g.Count() == 1) result[g.Key] = g.First();
            else
            {
                Diag("ERREUR", "IR-DUP-01", $"{what} « {g.Key} » défini {g.Count()} fois (noms insensibles à la casse)", null);
                _ambiguousTypes.Add(g.Key);
            }
        }
        return result;
    }

    public static IrProject Build(SourceProject src, TypeCatalog? catalog = null) => new IrBuilder(src, catalog ?? TypeCatalog.Logix).Run();

    private IrProject Run()
    {
        var types = _src.DataTypes.Select(d => new IrStructType(d.Name, "UDT",
            d.Members.Select(m => new IrField(m.Name, ResolveTypeName(m.DataType == "BIT" ? "BOOL" : m.DataType), m.Dimension,
                m.DataType == "BIT" ? m.BitNumber : null, m.DataType == "BIT" ? m.Target : null, m.Hidden)).ToList())).ToList();

        var globals = _src.ControllerTags.Select(ToVariable).ToList();

        var aois = _src.AddOnInstructions.Select(a =>
        {
            var scope = new Scope(Parent: null, Vars: a.Parameters.Concat(a.LocalTags), ScopeName: $"AOI:{a.Name}");
            return new IrAoi(a.Name, a.Revision,
                a.Parameters.Select(ToVariable).ToList(),
                a.LocalTags.Select(ToVariable).ToList(),
                a.Routines.Select(r => BuildRoutine(r, scope, a.Routines)).ToList());
        }).ToList();

        var controllerScope = new Scope(null, _src.ControllerTags, "Controller");
        var programs = _src.Programs.Select(p =>
        {
            var scope = new Scope(controllerScope, p.Tags, $"Program:{p.Name}");
            if (p.MainRoutineName is not null && !p.Routines.Any(r => Cmp.Equals(r.Name, p.MainRoutineName)))
                Diag("ERREUR", "IR-PRG-01", $"routine principale « {p.MainRoutineName} » absente du programme {p.Name}", null);
            return new IrProgram(p.Name, p.MainRoutineName, p.Tags.Select(ToVariable).ToList(),
                p.Routines.Select(r => BuildRoutine(r, scope, p.Routines)).ToList());
        }).ToList();

        var tasks = BuildTasks();

        var redundancy = BuildRedundancy();

        return new IrProject(IrVersion, "Logix5000", _src.Controller.Name, _src.Controller.ProcessorType, _src.SoftwareRevision,
            types, globals, aois, programs, tasks, _diags, redundancy);
    }

    /// <summary>Lit la déclaration RedundancyInfo (attributs bruts). Aucune valeur par défaut ; une redondance activée est signalée (non modélisée).</summary>
    private IrRedundancy? BuildRedundancy()
    {
        var other = _src.OtherElements.FirstOrDefault(o => o.ElementName == "RedundancyInfo");
        if (other is null) return null;
        var src = new SrcRef("Controller", "", other.Origin.Line, other.Origin.Column);
        System.Xml.Linq.XElement el;
        try { el = System.Xml.Linq.XElement.Parse(other.Raw); }
        catch (System.Xml.XmlException)
        {
            Diag("ERREUR", "IR-RED-02", "RedundancyInfo illisible : la redondance de la source est inconnue", src);
            return new IrRedundancy(null, null, new Dictionary<string, string>());
        }
        var attrs = el.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.Ordinal);
        bool? Flag(string name)
        {
            if (!attrs.TryGetValue(name, out var v)) return null;
            if (bool.TryParse(v, out var b)) return b;
            Diag("ERREUR", "IR-RED-02", $"RedundancyInfo/@{name} = « {v} » illisible (booléen attendu)", src);
            return null;
        }
        var enabled = Flag("Enabled");
        var keep = Flag("KeepTestEditsOnSwitchOver");
        if (enabled == true)
            Diag("AVERTISSEMENT", "IR-RED-01", "la source déclare la redondance activée : synchronisation, mémoire transférée et basculement ne sont pas modélisés ; cible Hot Standby non qualifiée (EX-HA-01..03)", src);
        else if (enabled is null)
            Diag("AVERTISSEMENT", "IR-RED-03", "RedundancyInfo sans attribut Enabled lisible : redondance inconnue", src);
        return new IrRedundancy(enabled, keep, attrs);
    }

    private List<IrTask> BuildTasks()
    {
        var result = new List<IrTask>();
        int continuous = 0;
        var scheduledIn = new Dictionary<string, string>(Cmp);
        foreach (var t in _src.Tasks)
        {
            string? A(string k) => t.Attributes.TryGetValue(k, out var v) ? v : null;
            var at = new SrcRef("Task:" + t.Name, "", t.Origin.Line, t.Origin.Column);
            int? Int(string key, int min, int max)
            {
                var v = A(key);
                if (v is null) return null;
                if (!int.TryParse(v, System.Globalization.NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                {
                    Diag("ERREUR", "IR-TSK-02", $"tâche {t.Name} : {key}=\"{v}\" n'est pas un entier positif", at);
                    return null;
                }
                if (n < min || n > max)
                {
                    Diag("ERREUR", "IR-TSK-03", $"tâche {t.Name} : {key}={n} hors de la plage {min}..{max}", at);
                    return null;
                }
                return n;
            }
            var type = A("Type");
            if (type is not ("CONTINUOUS" or "PERIODIC" or "EVENT"))
                Diag("ERREUR", "IR-TSK-04", $"tâche {t.Name} : Type « {type ?? "(absent)"} » non reconnu (CONTINUOUS, PERIODIC ou EVENT attendu)", at);
            int? rate = Int("Rate", 1, int.MaxValue);
            int? priority = Int("Priority", 1, 15);
            int? watchdog = Int("Watchdog", 1, int.MaxValue);
            if (type == "PERIODIC" && A("Rate") is null) Diag("ERREUR", "IR-TSK-05", $"tâche périodique {t.Name} sans période (Rate)", at);
            if (type == "CONTINUOUS") continuous++;
            if (type == "EVENT")
                Diag("AVERTISSEMENT", "IR-TSK-06", $"tâche événementielle {t.Name} : déclencheur (EventInfo) non analysé", at);
            bool? inhibited = A("InhibitTask") switch
            {
                null => null,
                var v when v.Equals("true", StringComparison.OrdinalIgnoreCase) => true,
                var v when v.Equals("false", StringComparison.OrdinalIgnoreCase) => false,
                var v => Bad(v),
            };
            bool? Bad(string v) { Diag("ERREUR", "IR-TSK-02", $"tâche {t.Name} : InhibitTask=\"{v}\" n'est pas un booléen", at); return null; }

            foreach (var sp in t.ScheduledPrograms)
            {
                if (!_src.Programs.Any(p => Cmp.Equals(p.Name, sp)))
                    Diag("AVERTISSEMENT", "IR-TSK-01", $"la tâche {t.Name} planifie le programme « {sp} » absent ou non analysé", at);
                else if (scheduledIn.TryGetValue(sp, out var other))
                    Diag("ERREUR", "IR-TSK-07", $"le programme « {sp} » est planifié dans plusieurs tâches ({other} et {t.Name}) ou deux fois dans la même", at);
                else scheduledIn[sp] = t.Name;
            }
            result.Add(new IrTask(t.Name, type, t.Attributes, t.ScheduledPrograms, rate, priority, watchdog, inhibited));
        }
        if (continuous > 1)
            Diag("ERREUR", "IR-TSK-08", $"{continuous} tâches continues (une seule autorisée)", null);
        return result;
    }

    private IrVariable ToVariable(TagDef t)
    {
        var kind = t.TagType;
        IrType type = t.TagType == "Alias"
            ? IrType.Unknown("alias : type déterminé à l'usage")
            : t.DataType is null ? IrType.Unknown("DataType absent") : ResolveTypeName(t.DataType);
        return new IrVariable(t.Name, t.Scope, kind, type, t.Dimensions, t.AliasFor, t.Usage, t.Required);
    }

    private IrType ResolveTypeName(string name)
    {
        if (_ambiguousTypes.Contains(name) && (_cat.Elementary.Contains(name) || _cat.Structures.ContainsKey(name)
            || _src.DataTypes.Any(d => Cmp.Equals(d.Name, name)) || _src.AddOnInstructions.Any(a => Cmp.Equals(a.Name, name))))
            return IrType.Unknown($"type « {name} » ambigu (défini plusieurs fois)");
        if (_cat.Elementary.Contains(name)) return new IrType(name.ToUpperInvariant(), IrType.Elementary);
        if (_udts.ContainsKey(name)) return new IrType(_udts[name].Name, IrType.Structure);
        if (_aois.ContainsKey(name)) return new IrType(_aois[name].Name, IrType.Aoi);
        if (_cat.Structures.ContainsKey(name)) return new IrType(name.ToUpperInvariant(), IrType.Structure);
        return IrType.Unknown($"type « {name} » absent du projet et du catalogue");
    }

    // ---------- SFC ----------
    // Structure lue d'après Rockwell 1756-RM014 (« Logix 5000 Controllers Import/Export »), chap. 11, p. 256-276 (voir docs/REFERENCES_RM014.md).

    /// <summary>Qualifiants d'action documentés (RM014 p. 267) ; l'exemple officiel p. 276 utilise aussi « NonStored » (N) et « Pulse » (P). Rien d'autre n'est supposé.</summary>
    private static readonly HashSet<string> SfcQualifiers = new(StringComparer.Ordinal) { "N", "R", "S", "L", "D", "P", "P1", "P0", "SL", "SD", "DS" };
    private static readonly Dictionary<string, string> SfcQualifierWords = new(StringComparer.Ordinal) { ["NonStored"] = "N", ["Pulse"] = "P" };

    private static int SfcRank(string kind) => kind switch { "DirectedLink" => 1, "TextBox" => 2, "Attachment" => 3, _ => 0 };

    private IrRoutine BuildSfc(RoutineDef r, Scope scope)
    {
        _container = r.Container;
        _routine = r.Name;
        int diagsBefore = _diags.Count;
        var elements = new List<IrSfcElement>();
        var links = new List<IrSfcLink>();
        var ids = new Dictionary<string, string>(StringComparer.Ordinal); // ID -> Kind
        string? Get(SfcElementDef e, string k) => e.Attributes.TryGetValue(k, out var v) ? v : null;
        int initial = 0;

        // Booléen d'attribut : « true/false » (exemple officiel p. 276) ou « Yes/No » (tableaux p. 263-267), insensible à la casse ; autre valeur = erreur.
        bool? Bool(IReadOnlyDictionary<string, string> attrs, string name, SrcRef src)
        {
            if (!attrs.TryGetValue(name, out var v)) return null;
            if (v.Equals("true", StringComparison.OrdinalIgnoreCase) || v.Equals("yes", StringComparison.OrdinalIgnoreCase)) return true;
            if (v.Equals("false", StringComparison.OrdinalIgnoreCase) || v.Equals("no", StringComparison.OrdinalIgnoreCase)) return false;
            Diag("ERREUR", "IR-SFC-06", $"attribut {name} = « {v} » : booléen attendu (true/false ou Yes/No)", src);
            return null;
        }

        IrExpr? OperandOf(string? text, string what, SrcRef src)
        {
            if (text is null) { Diag("ERREUR", "IR-SFC-04", $"{what} sans opérande", src); return null; }
            try { return Expr(StParser.ParseExpression(text), scope); }
            catch (StSyntaxException ex)
            {
                var reason = $"opérande « {text} » illisible : {ex.Message}";
                Diag("ERREUR", "IR-SFC-04", reason, src);
                return new IrLiteral(IrType.Unknown(reason), src, text);
            }
        }

        // Expression ST isolée (condition, préréglage déclaré expression) : un « ; » final est toléré (RM014 p. 264-269 le montre dans la forme L5X).
        IrExpr? ExprOf(IReadOnlyList<StLine> lines, string what, SrcRef src)
        {
            var text = string.Join("\n", lines.Select(l => l.Text)).Trim().TrimEnd(';').Trim();
            // Contenu vide : état observé dans un export réel (condition non renseignée) ; sa sémantique d'exécution n'est PAS spécifiée.
            if (text.Length == 0) { Diag("AVERTISSEMENT", "IR-SFC-08", $"{what} vide : sémantique d'exécution non spécifiée", src); return null; }
            try { return Expr(StParser.ParseExpression(text), scope); }
            catch (StSyntaxException ex)
            {
                var reason = $"{what} illisible : {ex.Message}";
                Diag("ERREUR", "IR-SFC-08", reason, src);
                return new IrLiteral(IrType.Unknown(reason), src, text);
            }
        }

        IrSfcPart Part(SfcPartDef p, SrcRef src, bool usesExprForPreset)
        {
            int line = p.Lines is { Count: > 0 } ? p.Lines[0].Number : 0;
            var psrc = src with { Line = Math.Max(line, 0) };
            switch (p.Role)
            {
                case "Condition":
                {
                    // Un export réel contient une AFFECTATION (« tag := expr; ») dans une condition : forme non documentée comme expression.
                    // Elle est conservée comme instruction (aucune perte, accès analysés) et signalée ; jamais interprétée comme condition booléenne.
                    var ctext = string.Join("\n", (p.Lines ?? []).Select(l => l.Text));
                    if (ctext.Contains(":=", StringComparison.Ordinal) && (p.Lines?.Count ?? 0) > 0)
                    {
                        var stmts = StParser.Parse(p.Lines!).Select(st => Stmt(st, scope)).ToList();
                        Diag("ERREUR", "IR-SFC-08", "condition de transition contenant une instruction (« := ») : forme non documentée comme expression booléenne ; instruction conservée, rôle non spécifié", psrc);
                        return new IrSfcPart("CONDITION", psrc, p.Attributes, null, null, stmts, null, null, null);
                    }
                    var e = ExprOf(p.Lines ?? [], "condition de transition", psrc);
                    if (e is not null && !e.Type.IsUnknown && e.Type.Name != "BOOL")
                        Diag("AVERTISSEMENT", "IR-SFC-08", $"condition de type {e.Type.Name} et non BOOL : règle de typage des conditions non vérifiée", psrc);
                    return new IrSfcPart("CONDITION", psrc, p.Attributes, null, e, null, null, null, null);
                }
                case "Preset" or "LimitHigh" or "LimitLow":
                {
                    var role = p.Role switch { "Preset" => "PRESET", "LimitHigh" => "LIMITE_HAUTE", _ => "LIMITE_BASSE" };
                    // Le manuel ne dit pas comment lire le contenu quand l'attribut …UsesExpr est faux : texte conservé tel quel, sans interprétation.
                    if (usesExprForPreset) return new IrSfcPart(role, psrc, p.Attributes, null, ExprOf(p.Lines ?? [], $"{p.Role} (expression)", psrc), null, null, null, null);
                    return new IrSfcPart(role, psrc, p.Attributes, null, null, null, string.Join("\n", (p.Lines ?? []).Select(l => l.Text)), null, null);
                }
                case "Body":
                {
                    var lines = p.Lines ?? [];
                    var body = lines.Count == 0 ? new List<IrStmt>() : StParser.Parse(lines).Select(st => Stmt(st, scope)).ToList();
                    return new IrSfcPart("CORPS", psrc, p.Attributes, null, null, body, null, null, null);
                }
                default:
                    return new IrSfcPart(p.Role.ToUpperInvariant(), psrc, p.Attributes, null, null, null, null, null, null);
            }
        }

        int lastRank = 0; bool orderReported = false;
        foreach (var e in r.SfcElements!)
        {
            if (e.Kind == "Leg") continue;
            int rank = SfcRank(e.Kind);
            if (rank < lastRank && !orderReported)
            {
                orderReported = true;
                Diag("AVERTISSEMENT", "IR-SFC-09", $"ordre des blocs non conforme à RM014 p. 274-276 (liens après étapes/transitions/arrêts/branches, zones de texte après liens, rattachements en dernier) : <{e.Kind}> mal placé", new SrcRef(_container, _routine, 0, 0));
            }
            lastRank = Math.Max(lastRank, rank);
        }

        foreach (var e in r.SfcElements!.Where(e => e.Kind is not ("DirectedLink" or "Attachment")))
        {
            var id = Get(e, "ID");
            var src = new SrcRef(_container, _routine, 0, 0, null, null, id);
            if (id is null) { Diag("ERREUR", "IR-SFC-01", $"élément <{e.Kind}> sans attribut ID", src); continue; }
            string kind = e.Kind switch { "Step" => "ETAPE", "Transition" => "TRANSITION", "Branch" => "BRANCHE", "Leg" => "JAMBE", "SbrRet" => "RETOUR_SBR", "TextBox" => "ZONE_TEXTE", _ => "ARRET" };
            if (!ids.TryAdd(id, kind)) Diag("ERREUR", "IR-SFC-01", $"identifiant {id} dupliqué dans la routine SFC {r.Name}", src);

            IrExpr? operand = null;
            var operandText = Get(e, "Operand");
            if (e.Kind is "Step" or "Transition" or "Stop") operand = OperandOf(operandText, $"<{e.Kind}> {id}", src);

            bool? init = null;
            if (e.Kind == "Step") { init = Bool(e.Attributes, "InitialStep", src) ?? false; if (init == true) initial++; }

            var parts = new List<IrSfcPart>();
            if (e.Kind == "Step")
            {
                foreach (var p in e.Parts ?? [])
                {
                    if (p.Role != "Action")
                    {
                        var flag = p.Role switch { "Preset" => "PresetUsesExpr", "LimitHigh" => "LimitHighUsesExpr", _ => "LimitLowUsesExpr" };
                        parts.Add(Part(p, src, Bool(e.Attributes, flag, src) == true));
                        continue;
                    }
                    var aid = p.Attributes.GetValueOrDefault("ID");
                    var asrc = src with { ElementId = aid };
                    if (aid is null) Diag("ERREUR", "IR-SFC-01", "<Action> sans attribut ID", asrc);
                    else if (!ids.TryAdd(aid, "ACTION")) Diag("ERREUR", "IR-SFC-01", $"identifiant {aid} dupliqué dans la routine SFC {r.Name}", asrc);
                    var aop = OperandOf(p.Attributes.GetValueOrDefault("Operand"), $"<Action> {aid}", asrc);
                    var qraw = p.Attributes.GetValueOrDefault("Qualifier");
                    string? q = null;
                    if (qraw is null) Diag("ERREUR", "IR-SFC-07", $"action {aid} sans qualifiant", asrc);
                    else if (SfcQualifiers.Contains(qraw)) q = qraw;
                    else if (SfcQualifierWords.TryGetValue(qraw, out var qw)) q = qw;
                    else Diag("AVERTISSEMENT", "IR-SFC-07", $"action {aid} : qualifiant « {qraw} » absent du manuel (codes N R S L D P P1 P0 SL SD DS ; exemple officiel NonStored, Pulse) : conservé tel quel, non normalisé", asrc);
                    bool usesExpr = Bool(p.Attributes, "PresetUsesExpr", asrc) == true;
                    _ = Bool(p.Attributes, "IsBoolean", asrc);
                    var kids = (p.Children ?? []).Select(k => Part(k, asrc, usesExpr)).ToList();
                    parts.Add(new IrSfcPart("ACTION", asrc, p.Attributes, aop, null, null, null, q, kids));
                }
            }
            else foreach (var p in e.Parts ?? []) parts.Add(p.Role == "Text"
                ? new IrSfcPart("TEXTE", src, p.Attributes, null, null, null, p.Text, null, null)
                : Part(p, src, false));

            var bType = Get(e, "BranchType"); var bFlow = Get(e, "BranchFlow");
            if (e.Kind == "Branch")
            {
                if (bType is not ("Selection" or "Simultaneous")) Diag("ERREUR", "IR-SFC-05", $"branche {id} : BranchType « {bType ?? "(absent)"} » non reconnu (Selection ou Simultaneous attendu)", src);
                if (bFlow is not ("Diverge" or "Converge")) Diag("ERREUR", "IR-SFC-05", $"branche {id} : BranchFlow « {bFlow ?? "(absent)"} » non reconnu (Diverge ou Converge attendu)", src);
            }
            elements.Add(new IrSfcElement(src, id, kind, operandText, init, bType, bFlow, e.ParentId, operand, e.Attributes, parts.Count > 0 ? parts : null));
        }

        foreach (var l in r.SfcElements!.Where(e => e.Kind is "DirectedLink" or "Attachment"))
        {
            var from = Get(l, "FromID"); var to = Get(l, "ToID");
            var src = new SrcRef(_container, _routine, 0, 0);
            if (from is null || to is null) { Diag("ERREUR", "IR-SFC-02", "lien sans FromID ou sans ToID", src); continue; }
            links.Add(new IrSfcLink(src, from, to, l.Kind == "Attachment" ? "ATTACHEMENT" : "LIEN"));
            foreach (var (id, role) in new[] { (from, "source"), (to, "destination") })
                if (!ids.ContainsKey(id)) Diag("ERREUR", "IR-SFC-02", $"lien {from}→{to} : {role} {id} absente de la routine SFC {r.Name}", src);
        }

        if (initial != 1)
            Diag("ERREUR", "IR-SFC-03", $"{initial} étape(s) initiale(s) dans {r.Name} (exactement 1 attendue)", new SrcRef(_container, _routine, 0, 0));

        var codes = _diags.Skip(diagsBefore).Select(d => d.Code).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList();
        // Lecture structurelle d'après la documentation du constructeur ; sémantique d'exécution (qualifiants, minuteries, ordre de scan) non modélisée : jamais « ANALYSEE ».
        return new IrRoutine(r.Name, "SFC", "PARTIELLE",
            "SFC lu d'après 1756-RM014 chap. 11 (étapes, actions, transitions, conditions, branches, liens) ; sémantique d'exécution (qualifiants, minuteries, ordre d'évaluation) non modélisée, non qualifié sur Studio 5000" +
            (codes.Count > 0 ? " ; diagnostics : " + string.Join(", ", codes) : ""),
            null, null, null, new IrSfc(elements, links));
    }

    // ---------- FBD ----------

    private IrRoutine BuildFbd(RoutineDef r, Scope scope)
    {
        _container = r.Container;
        _routine = r.Name;
        int diagsBefore = _diags.Count;
        var sheets = new List<IrFbdSheet>();
        int previous = -1;
        bool anyUnknown = false;
        foreach (var sh in r.Sheets!)
        {
            var at = new SrcRef(_container, _routine, 0, 0, null, sh.Number);
            if (sh.Number < 0) Diag("ERREUR", "IR-FBD-01", "numéro de feuille absent ou illisible", at);
            else if (sh.Number <= previous) Diag("ERREUR", "IR-FBD-01", $"numéros de feuille non strictement croissants ({previous} puis {sh.Number})", at);
            previous = Math.Max(previous, sh.Number);
            var (sheet, unknown) = BuildSheet(sh, scope);
            anyUnknown |= unknown;
            sheets.Add(sheet);
        }
        // RM014 p. 232 : les noms de connecteurs de sortie doivent être uniques dans une routine FBD.
        foreach (var dup in sheets.SelectMany(sh => sh.Nodes).Where(n => n.Kind == "CONNECTEUR_SORTIE" && !string.IsNullOrEmpty(n.Name))
                     .GroupBy(n => n.Name!, StringComparer.Ordinal).Where(g => g.Count() > 1))
            Diag("ERREUR", "IR-FBD-11", $"nom de connecteur de sortie « {dup.Key} » dupliqué dans la routine {r.Name} ({dup.Count()} occurrences) : unicité exigée par RM014 p. 232", dup.First().Src);
        var codes = _diags.Skip(diagsBefore).Select(d => d.Code).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList();
        bool partial = anyUnknown || codes.Count > 0;
        // L'ordre d'évaluation FBD n'est pas modélisé : la routine ne peut jamais être déclarée entièrement analysée.
        return new IrRoutine(r.Name, "FBD", "PARTIELLE",
            "graphe FBD lu d'après 1756-RM014 chap. 10 (nœuds, fils, fils de rétroaction) ; ordre d'évaluation non modélisé (couche c)" + (partial ? " ; éléments INCONNU ou diagnostics : " + (codes.Count > 0 ? string.Join(", ", codes) : "opérandes de type inconnu") : ""),
            null, null, sheets);
    }

    private (IrFbdSheet, bool Unknown) BuildSheet(FbdSheetDef sh, Scope sc)
    {
        var at = new SrcRef(_container, _routine, 0, 0, null, sh.Number);
        bool anyUnknown = false;
        var nodes = new List<IrFbdNode>();
        var wires = new List<IrFbdWire>();
        var byId = new Dictionary<string, IrFbdNode>(StringComparer.Ordinal);
        string? Get(FbdElementDef e, string k) => e.Attributes.TryGetValue(k, out var v) ? v : null;

        bool wireSeen = false, orderReported = false;
        foreach (var e in sh.Elements)
        {
            // RM014 p. 228 : les fils (Wire, FeedbackWire) doivent venir après tous les autres composants.
            // Les zones de texte et rattachements suivent les fils dans un export réel : exemptés (le manuel p. 228 ne les mentionne pas).
            if (e.Kind is "Wire" or "FeedbackWire") wireSeen = true;
            else if (wireSeen && !orderReported && e.Kind is not ("TextBox" or "Attachment"))
            {
                orderReported = true;
                Diag("AVERTISSEMENT", "IR-FBD-10", $"feuille {sh.Number} : <{e.Kind}> placé après des fils ; RM014 p. 228 exige les fils après tous les autres composants", at);
            }
        }
        foreach (var e in sh.Elements.Where(e => e.Kind is not ("Wire" or "FeedbackWire" or "Attachment")))
        {
            var id = Get(e, "ID");
            var src = new SrcRef(_container, _routine, 0, 0, null, sh.Number, id);
            if (id is null) { Diag("ERREUR", "IR-FBD-03", $"élément <{e.Kind}> sans attribut ID", src); anyUnknown = true; continue; }
            var operandText = Get(e, "Operand");
            IrExpr? operand = null;
            if (operandText is not null && operandText.Trim().Length == 0)
            {
                // Opérande vide : état observé dans un export réel (référence non affectée) ; sémantique non spécifiée.
                Diag("AVERTISSEMENT", "IR-FBD-04", $"<{e.Kind}> {id} : opérande vide (référence non affectée), sémantique non spécifiée", src);
                operand = new IrLiteral(IrType.Unknown("opérande vide"), src, "");
            }
            else if (operandText is not null)
            {
                try { operand = Expr(StParser.ParseExpression(operandText), sc); }
                catch (StSyntaxException ex)
                {
                    var reason = $"opérande « {operandText} » illisible : {ex.Message}";
                    Diag("ERREUR", "IR-FBD-04", reason, src);
                    operand = new IrLiteral(IrType.Unknown(reason), src, operandText);
                }
            }
            string kind = e.Kind switch
            {
                "IRef" => "ENTREE", "ORef" => "SORTIE", "Block" => "BLOC", "AddOnInstruction" => "BLOC", "Function" => "FONCTION", "ICon" => "CONNECTEUR_ENTREE",
                "JSR" => "JSR", "SBR" => "SBR", "RET" => "RET", "TextBox" => "ZONE_TEXTE", _ => "CONNECTEUR_SORTIE",
            };
            string? blockType = null, blockKind = null;
            if (e.Kind is "IRef" or "ORef" && operandText is null)
            {
                Diag("ERREUR", "IR-FBD-04", $"<{e.Kind}> {id} sans opérande", src);
                anyUnknown = true;
            }
            if (e.Kind == "Block")
            {
                blockType = Get(e, "Type");
                if (blockType is null) { Diag("ERREUR", "IR-FBD-02", $"bloc {id} sans attribut Type", src); blockKind = "INCONNU"; }
                else if (_aois.ContainsKey(blockType)) { blockType = _aois[blockType].Name; blockKind = "AOI"; }
                else if (_cat.RllRenamedV36.TryGetValue(blockType, out var oldBlock) && (_cat.FbdBlocks.Contains(oldBlock) || _cat.DocFbd.ContainsKey(oldBlock)))
                {
                    // Nouveau mnémonique v36+ : appliqué aux blocs FBD par analogie, NON vérifié pour FBD ; mnémonique d'origine conservé.
                    CheckMnemonicVersion(blockType, "IR-FBD-12", src);
                    blockType = blockType.ToUpperInvariant(); blockKind = "INSTRUCTION";
                }
                else if (_cat.FbdBlocks.Contains(blockType)) { blockType = _cat.FbdBlocks.First(b => Cmp.Equals(b, blockType)); blockKind = "INSTRUCTION"; }
                else if (_cat.DocFbd.TryGetValue(blockType, out var docBlk)) { blockType = docBlk.Name; blockKind = "INSTRUCTION"; }
                else { Diag("ERREUR", "IR-FBD-02", $"bloc {id} : type « {blockType} » inconnu du projet et du catalogue FBD", src); blockKind = "INCONNU"; }
                if (blockKind == "INCONNU") anyUnknown = true;
            }
            var args = new List<IrFbdArg>();
            if (e.Kind == "TextBox")
                foreach (var t in e.Children ?? []) args.Add(new IrFbdArg("TEXTE", "", t.Attributes.GetValueOrDefault("valeur"), null));
            if (e.Kind == "Block")
            {
                foreach (var a in e.Children ?? [])
                {
                    var an = a.Attributes.GetValueOrDefault("Name") ?? "";
                    var ao = a.Attributes.GetValueOrDefault("Operand");
                    args.Add(new IrFbdArg("TABLEAU", an, ao, ArgExpr(ao, src, sc)));
                }
                if (blockType is not null && FbdRequiredArrays.TryGetValue(blockType.ToUpperInvariant(), out var spec))
                {
                    foreach (var req in spec.Required.Where(rq => !args.Any(a => a.Name == rq)))
                        Diag("AVERTISSEMENT", "IR-FBD-09", $"bloc {id} ({blockType}) : tableau « {req} » indiqué requis par RM014 p. 234, absent (le nom peut différer dans les exports réels)", src);
                    foreach (var a in args.Where(a => !spec.Required.Concat(spec.Optional).Contains(a.Name)))
                        Diag("AVERTISSEMENT", "IR-FBD-09", $"bloc {id} ({blockType}) : tableau « {a.Name} » absent de la liste de RM014 p. 234 (un export réel nomme le tableau de DEDT « StorageArray »)", src);
                }
            }
            if (e.Kind == "AddOnInstruction")
            {
                // RM014 p. 235 : utilisation d'une instruction Add-On (pas sa définition) ; son nom est l'attribut Name.
                blockType = Get(e, "Name");
                if (blockType is null) { Diag("ERREUR", "IR-FBD-02", $"instruction Add-On {id} sans attribut Name", src); blockKind = "INCONNU"; }
                else if (_aois.ContainsKey(blockType)) { blockType = _aois[blockType].Name; blockKind = "AOI"; }
                else { Diag("ERREUR", "IR-FBD-02", $"instruction Add-On {id} : « {blockType} » absente du projet", src); blockKind = "INCONNU"; }
                if (blockKind == "INCONNU") anyUnknown = true;
                foreach (var a in e.Children ?? [])
                {
                    var arg = a.Attributes.GetValueOrDefault("Argument");
                    args.Add(new IrFbdArg("INOUT", a.Attributes.GetValueOrDefault("Name") ?? "", arg, ArgExpr(arg, src, sc)));
                }
            }
            if (e.Kind is "JSR" or "SBR" or "RET")
            {
                var target = Get(e, "Routine");
                if (target is null) { Diag("ERREUR", "IR-FBD-08", $"<{e.Kind}> {id} sans attribut Routine", src); anyUnknown = true; }
                else if (!_siblings.Any(x => Cmp.Equals(x.Name, target))) { Diag("ERREUR", "IR-FBD-08", $"<{e.Kind}> {id} : routine « {target} » absente du conteneur", src); anyUnknown = true; }
            }
            if (e.Kind == "Function")
            {
                // Élément <Function Type="…"> observé dans des exports réels : lu comme nœud ; sa sémantique n'est dans aucun catalogue vérifié.
                blockType = Get(e, "Type");
                blockKind = "INCONNU";
                var fbase = blockType is not null && blockType.EndsWith("__F", StringComparison.Ordinal) ? blockType[..^3] : null;
                if (fbase is not null && (_cat.FbdBlocks.Contains(fbase) || _cat.DocFbd.ContainsKey(fbase)))
                    // Suffixe « __F » observé dans des exports réels, NON documenté par RM014 : base documentée, sémantique non spécifiée.
                    Diag("AVERTISSEMENT", "IR-FBD-02", $"fonction {id} : type « {blockType} » = forme fonction observée du bloc documenté {fbase} (suffixe « __F » non documenté) ; sémantique non spécifiée", src);
                else
                    Diag("ERREUR", "IR-FBD-02", blockType is null
                        ? $"fonction {id} sans attribut Type"
                        : $"fonction {id} : type « {blockType} » non spécifié (aucun catalogue vérifié des fonctions FBD)", src);
                anyUnknown = true;
            }
            if (operand is not null && Unknown(operand)) anyUnknown = true;
            var node = new IrFbdNode(src, id, kind, blockType, blockKind, Get(e, "Name"), operand, e.Attributes, args.Count > 0 ? args : null);
            if (!byId.TryAdd(id, node)) Diag("ERREUR", "IR-FBD-03", $"identifiant {id} dupliqué sur la feuille {sh.Number}", src);
            nodes.Add(node);
        }

        foreach (var at2 in sh.Elements.Where(e => e.Kind == "Attachment"))
        {
            var fa = Get(at2, "FromID"); var ta = Get(at2, "ToID");
            var asrc = new SrcRef(_container, _routine, 0, 0, null, sh.Number, null);
            if (fa is null || ta is null) { Diag("ERREUR", "IR-FBD-05", "rattachement sans FromID ou sans ToID", asrc); continue; }
            wires.Add(new IrFbdWire(asrc, fa, null, ta, null, false, "ATTACHEMENT"));
            foreach (var (id, role) in new[] { (fa, "source"), (ta, "destination") })
                if (!byId.ContainsKey(id)) Diag("ERREUR", "IR-FBD-05", $"rattachement {fa}→{ta} : {role} {id} absente de la feuille {sh.Number}", asrc);
        }
        foreach (var w in sh.Elements.Where(e => e.Kind is "Wire" or "FeedbackWire"))
        {
            var from = Get(w, "FromID"); var to = Get(w, "ToID");
            var fromP = Get(w, "FromParam"); var toP = Get(w, "ToParam");
            var src = new SrcRef(_container, _routine, 0, 0, null, sh.Number, null);
            if (from is null || to is null)
            {
                Diag("ERREUR", "IR-FBD-05", "fil sans FromID ou sans ToID", src);
                anyUnknown = true;
                continue;
            }
            wires.Add(new IrFbdWire(src, from, fromP, to, toP, w.Kind == "FeedbackWire"));
            foreach (var (id, param, role) in new[] { (from, fromP, "source"), (to, toP, "destination") })
            {
                if (!byId.TryGetValue(id, out var n))
                {
                    Diag("ERREUR", "IR-FBD-05", $"fil {from}→{to} : {role} {id} absente de la feuille {sh.Number}", src);
                    anyUnknown = true;
                    continue;
                }
                // RM014 p. 241 : broche « In » pour une source IRef/ICon, « Out » pour une destination ORef/OCon.
                if ((role == "source" && n.Kind is "ENTREE" or "CONNECTEUR_ENTREE" && param == "In") || (role == "destination" && n.Kind is "SORTIE" or "CONNECTEUR_SORTIE" && param == "Out")) { }
                else if (n.Kind == "BLOC" && param is null)
                {
                    Diag("ERREUR", "IR-FBD-06", $"fil {from}→{to} : broche non précisée sur le bloc {id} ({role})", src);
                    anyUnknown = true;
                }
                else if (n.Kind == "BLOC" && param is not null) CheckPin(n, param, from, to, src);
                else if (n.Kind is "JSR" or "SBR" or "RET" && param is not null)
                {
                    // Export réel : les broches d'un JSR portent les noms de ses listes In/Ret (séparés par des espaces).
                    var names = ((n.Attributes?.GetValueOrDefault("In") ?? "") + " " + (n.Attributes?.GetValueOrDefault("Ret") ?? "")).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (!names.Contains(param, StringComparer.Ordinal))
                        Diag("ERREUR", "IR-FBD-07", $"fil {from}→{to} : broche « {param} » absente des listes In/Ret de {n.Kind} {n.Id}", src);
                }
                else if (n.Kind is not ("BLOC" or "FONCTION") && param is not null)
                    Diag("ERREUR", "IR-FBD-06", $"fil {from}→{to} : broche « {param} » précisée sur un élément {n.Kind} ({role})", src);
            }
        }
        return (new IrFbdSheet(at, sh.Number, nodes, wires, sh.Name), anyUnknown);
    }

    /// <summary>Tableaux requis/facultatifs de certains blocs (RM014 p. 234, seuls blocs documentés).</summary>
    private static readonly Dictionary<string, (string[] Required, string[] Optional)> FbdRequiredArrays = new(StringComparer.Ordinal)
    {
        ["DEDT"] = (["Storage"], []), ["FGEN"] = (["X1", "Y1"], ["X2", "Y2"]), ["MAVE"] = (["Storage"], ["Weight"]), ["RMPS"] = (["RampValue", "SoakValue", "SoakTime"], []),
    };

    private IrExpr? ArgExpr(string? text, SrcRef src, Scope sc)
    {
        if (text is null) return null;
        try { return Expr(StParser.ParseExpression(text), sc); }
        catch (StSyntaxException ex)
        {
            var reason = $"opérande « {text} » illisible : {ex.Message}";
            Diag("ERREUR", "IR-FBD-04", reason, src);
            return new IrLiteral(IrType.Unknown(reason), src, text);
        }
    }

    /// <summary>Vérifie le nom de broche seulement quand il est démontrable : opérande de type structure du catalogue, ou AOI du projet.</summary>
    private void CheckPin(IrFbdNode block, string pin, string from, string to, SrcRef src)
    {
        IEnumerable<string>? valid = null;
        if (block.BlockKind == "AOI" && _aois.TryGetValue(block.BlockType!, out var aoi))
            valid = aoi.Parameters.Select(p => p.Name).Concat(["EnableIn", "EnableOut"]);
        else if (block.Operand is { Type: { IsUnknown: false, Kind: IrType.Structure } t } && _cat.Structures.TryGetValue(t.Name, out var members))
            valid = members.Keys;
        if (valid is not null && !valid.Contains(pin, Cmp))
            Diag("ERREUR", "IR-FBD-07", $"fil {from}→{to} : broche « {pin} » absente de {block.BlockType} (bloc {block.Id})", src);
    }

    // ---------- RLL ----------

    private IrRoutine BuildRll(RoutineDef r, Scope scope)
    {
        _container = r.Container;
        _routine = r.Name;
        int diagsBefore = _diags.Count;
        var rungs = new List<IrRung>();
        int previous = -1;
        bool anyUnknown = false;
        foreach (var rung in r.Rungs!)
        {
            var at = new SrcRef(_container, _routine, 0, 1, rung.Number);
            if (rung.Number < 0) Diag("ERREUR", "IR-RLL-07", "numéro de rung absent ou illisible", at);
            else if (rung.Number <= previous) Diag("ERREUR", "IR-RLL-07", $"numéros de rung non strictement croissants ({previous} puis {rung.Number})", at);
            previous = Math.Max(previous, rung.Number);
            if (rung.Type is not null && rung.Type != "N")
                Diag("ERREUR", "IR-RLL-08", $"type de rung « {rung.Type} » non pris en charge (« N » attendu)", at);
            try
            {
                var nodes = RllParser.Parse(rung.Text);
                _rungCtx = null;
                var elements = nodes.Select(n => RllNodeToIr(n, rung.Number, scope)).ToList();
                anyUnknown |= ContainsUnknownRll(elements);
                rungs.Add(new IrRung(at, rung.Number, rung.Type, rung.Comment, rung.Text, elements, null));
            }
            catch (RllSyntaxException ex)
            {
                var reason = $"syntaxe de rung non reconnue : {ex.Message} (colonne {ex.Column})";
                Diag("ERREUR", "IR-RLL-01", reason, new SrcRef(_container, _routine, 0, ex.Column, rung.Number));
                rungs.Add(new IrRung(at, rung.Number, rung.Type, rung.Comment, rung.Text, null, reason));
                anyUnknown = true;
            }
            finally { _rungCtx = null; }
        }
        var codes = _diags.Skip(diagsBefore).Select(d => d.Code).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList();
        bool partial = anyUnknown || codes.Count > 0;
        return new IrRoutine(r.Name, "RLL", partial ? "PARTIELLE" : "ANALYSEE",
            partial ? "éléments INCONNU ou diagnostics : " + (codes.Count > 0 ? string.Join(", ", codes) : "opérandes de type inconnu") : null,
            null, rungs);
    }

    private IrRllNode RllNodeToIr(RllNode n, int rung, Scope sc)
    {
        var src = new SrcRef(_container, _routine, 0, n.Column, rung);
        switch (n)
        {
            case RllBranch b:
                return new IrRllBranch(src, b.Legs.Select(leg => (IReadOnlyList<IrRllNode>)leg.Select(x => RllNodeToIr(x, rung, sc)).ToList()).ToList());
            case RllInstr i:
                return RllInstrToIr(i, src, rung, sc);
        }
        throw new InvalidOperationException("nœud RLL inattendu");
    }

    /// <summary>Version majeure de Logix Designer de l'export (« 36.00 » → 36), null si absente ou illisible.</summary>
    private int? SoftwareMajor() =>
        int.TryParse((_src.SoftwareRevision ?? "").Split('.')[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var m) ? m : null;

    /// <summary>
    /// Contrôle de cohérence mnémonique/version (renommages v36 : tableau fourni par l'utilisateur, voir logix-types.json) : un nouveau nom dans un export antérieur à la v36,
    /// ou un ancien nom dans un export v36+, est signalé en AVERTISSEMENT (jamais rejeté : la disponibilité par langage, CPU et firmware n'est pas vérifiée).
    /// </summary>
    private void CheckMnemonicVersion(string mnemonic, string code, SrcRef src)
    {
        var major = SoftwareMajor();
        if (major is null) return;
        if (_cat.RllRenamedV36.ContainsKey(mnemonic) && major < _cat.RenameVersion)
            Diag("AVERTISSEMENT", code, $"mnémonique « {mnemonic} » (v{_cat.RenameVersion}+) dans un export de version {_src.SoftwareRevision} : incohérence de version à vérifier", src);
        else if (_cat.RenamedOldToNew.TryGetValue(mnemonic, out var nw) && major >= _cat.RenameVersion)
            Diag("AVERTISSEMENT", code, $"ancien mnémonique « {mnemonic} » (v{_cat.RenameVersion - 1} et antérieures ; nouveau nom « {nw} ») dans un export de version {_src.SoftwareRevision} : incohérence de version à vérifier", src);
    }

    /// <summary>Instructions dont la liste d'opérandes varie (RM014 en donne la forme maximale) : aucun contrôle d'arité.</summary>
    private static readonly string[] VariableArity = ["JSR", "SBR", "RET"];

    private IrRllInstr RllInstrToIr(RllInstr i, SrcRef src, int rung, Scope sc)
    {
        _aois.TryGetValue(i.Name, out var aoi);
        var legacy = _cat.RllRenamedV36.TryGetValue(i.Name, out var old) ? old : i.Name;   // MOVE -> MOV, etc. (v36+, source partielle)
        _cat.RllInstructions.TryGetValue(legacy, out var info);
        _cat.DocRll.TryGetValue(legacy, out var docInfo);
        string kind;
        if (aoi is not null) kind = "AOI";
        else if (info is not null || docInfo is not null) kind = "INSTRUCTION";
        else
        {
            kind = "INCONNU";
            Diag("ERREUR", "IR-RLL-02", $"instruction « {i.Name} » inconnue du projet et du catalogue RLL", src);
        }
        if (aoi is null && (info is not null || docInfo is not null)) CheckMnemonicVersion(i.Name, "IR-RLL-10", src);
        var name = aoi?.Name ?? (legacy != i.Name ? i.Name.ToUpperInvariant() : info?.Name ?? docInfo?.Name ?? i.Name);

        if (info is not null)
        {
            if (i.Operands.Count < info.MinArity || (info.MaxArity is { } max && i.Operands.Count > max))
                Diag("ERREUR", "IR-RLL-03", $"{info.Name} : {i.Operands.Count} opérande(s), " +
                    (info.MaxArity == info.MinArity ? $"{info.MinArity} attendu(s)" : $"{info.MinArity} à {(info.MaxArity?.ToString() ?? "n")} attendu(s)"), src);
        }
        else if (aoi is null && docInfo is not null && !VariableArity.Contains(docInfo.Name, StringComparer.OrdinalIgnoreCase) && i.Operands.Count != docInfo.Operands)
            // AVERTISSEMENT et non ERREUR : des exports réels valides (Studio 5000) portent plus d'opérandes que le manuel (MAJ, MAM, MAS, MCLM : versions récentes) ; le manuel n'est pas un oracle d'arité.
            Diag("AVERTISSEMENT", "IR-RLL-03", $"{docInfo.Name} : {i.Operands.Count} opérande(s), {docInfo.Operands} dans RM014 p. {docInfo.Page} (écart possible selon la version ou les opérandes facultatifs)", src);
        else if (aoi is not null)
            Diag("AVERTISSEMENT", "IR-RLL-05", $"appel de l'AOI {aoi.Name} en RLL : liste des opérandes non vérifiée (règle de visibilité des paramètres non spécifiée)", src);

        var operands = new List<IrExpr>();
        for (int k = 0; k < i.Operands.Count; k++)
        {
            var op = i.Operands[k];
            var osrc = new SrcRef(_container, _routine, 0, op.Column, rung);
            if (info is { Category: "appel" } && i.Name.Equals("JSR", StringComparison.OrdinalIgnoreCase) && k == 0)
            {
                // Premier opérande de JSR : nom de routine, pas un tag.
                var target = _siblings.FirstOrDefault(x => Cmp.Equals(x.Name, op.Text));
                if (target is null) Diag("ERREUR", "IR-RLL-06", $"JSR vers la routine « {op.Text} » absente du conteneur {_container}", osrc);
                operands.Add(new IrLiteral(target is null ? IrType.Unknown($"routine « {op.Text} » absente") : new IrType("ROUTINE", IrType.Literal), osrc, op.Text));
                continue;
            }
            StExpr expr;
            try { expr = StParser.ParseExpression(op.Text); }
            catch (StSyntaxException ex)
            {
                var reason = $"opérande « {op.Text} » illisible : {ex.Message}";
                Diag("ERREUR", "IR-RLL-09", reason, osrc);
                operands.Add(new IrLiteral(IrType.Unknown(reason), osrc, op.Text));
                continue;
            }
            _rungCtx = (rung, op.Column);
            if (kind == "INCONNU") _quietResolution++;
            try { operands.Add(Expr(expr, sc)); }
            finally { _rungCtx = null; if (kind == "INCONNU") _quietResolution--; }
        }

        if (info?.Operand0Type is { } want && operands.Count > 0 && !operands[0].Type.IsUnknown && !Cmp.Equals(operands[0].Type.Name, want))
            Diag("ERREUR", "IR-RLL-04", $"{info.Name} : le premier opérande doit être de type {want}, {operands[0].Type.Name} trouvé", src);

        return new IrRllInstr(src, name, kind, operands);
    }

    private static bool ContainsUnknownRll(IEnumerable<IrRllNode> nodes) => nodes.Any(n => n switch
    {
        IrRllInstr i => i.Kind == "INCONNU" || i.Operands.Any(Unknown),
        IrRllBranch b => b.Legs.Any(ContainsUnknownRll),
        _ => false,
    });

    // ---------- Routines ----------

    private sealed record Scope(Scope? Parent, IEnumerable<TagDef> Vars, string ScopeName)
    {
        /// <summary>Recherche du plus proche au plus lointain. Plusieurs déclarations au même niveau : ambiguïté signalée.</summary>
        public (TagDef? Tag, Scope Scope, bool Ambiguous)? Find(string name)
        {
            var found = Vars.Where(v => Cmp.Equals(v.Name, name)).Take(2).ToList();
            if (found.Count == 2) return (null, this, true);
            if (found.Count == 1) return (found[0], this, false);
            return Parent?.Find(name);
        }
    }

    private string _container = "";
    private string _routine = "";

    private IReadOnlyList<RoutineDef> _siblings = [];
    private (int Rung, int BaseColumn)? _rungCtx;

    private IrRoutine BuildRoutine(RoutineDef r, Scope scope, IReadOnlyList<RoutineDef> siblings)
    {
        _siblings = siblings;
        if (r.Type == "RLL" && r.Rungs is not null) return BuildRll(r, scope);
        if (r.Type == "FBD" && r.Sheets is not null) return BuildFbd(r, scope);
        if (r.Type == "SFC" && r.SfcElements is not null) return BuildSfc(r, scope);
        if (r.Type != "ST" || r.StLines is null)
        {
            var reason = r.Type.Length == 0
                ? "routine sans attribut Type (référence sans contenu exporté, Use=\"Reference\" dans les exports réels observés) : contenu absent, rien à analyser"
                : $"langage {r.Type} non analysé en J1a (jalons J3–J6)";
            return new IrRoutine(r.Name, r.Type, "OPAQUE", reason, null);
        }
        _container = r.Container;
        _routine = r.Name;
        int diagsBefore = _diags.Count;
        var first = new SrcRef(_container, _routine, r.StLines.Count > 0 ? r.StLines[0].Number : 0, 1);
        if (r.StLines.Any(l => l.Number < 0))
            Diag("ERREUR", "IR-ST-02", "numéro de ligne ST absent ou illisible : positions non fiables", first);
        for (int i = 1; i < r.StLines.Count; i++)
        {
            if (r.StLines[i].Number <= r.StLines[i - 1].Number)
            {
                Diag("ERREUR", "IR-ST-03", $"numéros de ligne ST non strictement croissants ({r.StLines[i - 1].Number} puis {r.StLines[i].Number}) : ordre du texte non garanti", first);
                break;
            }
        }
        var ast = StParser.Parse(r.StLines);
        var body = ast.Select(s => Stmt(s, scope)).ToList();
        var codes = _diags.Skip(diagsBefore).Select(d => d.Code).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList();
        bool partial = ContainsUnknown(body) || codes.Count > 0;
        return new IrRoutine(r.Name, "ST", partial ? "PARTIELLE" : "ANALYSEE",
            partial ? "éléments INCONNU ou diagnostics : " + (codes.Count > 0 ? string.Join(", ", codes) : "types inconnus") : null, body);
    }

    private static bool ContainsUnknown(IEnumerable<IrStmt> stmts) => stmts.Any(s => s switch
    {
        IrUnknownStmt => true,
        IrAssign a => Unknown(a.Target) || Unknown(a.Value),
        IrCallStmt c => Unknown(c.Call),
        IrIf i => i.Branches.Any(b => Unknown(b.Condition) || ContainsUnknown(b.Body)) || (i.Else is not null && ContainsUnknown(i.Else)),
        IrCase c => Unknown(c.Selector) || c.Branches.Any(b => ContainsUnknown(b.Body)) || (c.Else is not null && ContainsUnknown(c.Else)),
        IrFor f => Unknown(f.Variable) || Unknown(f.From) || Unknown(f.To) || (f.By is not null && Unknown(f.By)) || ContainsUnknown(f.Body),
        IrWhile w => Unknown(w.Condition) || ContainsUnknown(w.Body),
        IrRepeat rp => Unknown(rp.Until) || ContainsUnknown(rp.Body),
        _ => false,
    });

    private static bool Unknown(IrExpr e) => e.Type.IsUnknown || e switch
    {
        IrMember m => Unknown(m.Target),
        IrBit b => Unknown(b.Target),
        IrBitVar bv => Unknown(bv.Target) || Unknown(bv.Index),
        IrIndex i => Unknown(i.Target) || i.Indices.Any(Unknown),
        IrUnary u => Unknown(u.Operand),
        IrBinary b => Unknown(b.Left) || Unknown(b.Right),
        IrCall c => c.CalleeKind == "INCONNU" || c.Args.Any(Unknown),
        _ => false,
    };

    private SrcRef Ref(StPos p) => _rungCtx is { } c
        ? new SrcRef(_container, _routine, 0, c.BaseColumn + p.Column - 1, c.Rung)
        : new SrcRef(_container, _routine, p.Line, p.Column);

    private void Diag(string sev, string code, string msg, SrcRef? src) => _diags.Add(new IrDiagnostic(sev, code, msg, src));

    private IrStmt Stmt(StStmt s, Scope sc) => s switch
    {
        StAssign a => Assign(a, sc),
        StCallStmt c => new IrCallStmt(Ref(c.Pos), Call(c.Call, sc)),
        StIf i => new IrIf(Ref(i.Pos), i.Branches.Select(b => new IrBranch(Cond(b.Cond, sc), b.Body.Select(x => Stmt(x, sc)).ToList())).ToList(),
            i.Else?.Select(x => Stmt(x, sc)).ToList()),
        StCase c => new IrCase(Ref(c.Pos), Expr(c.Selector, sc),
            c.Branches.Select(b => new IrCaseBranch(b.Labels, b.Body.Select(x => Stmt(x, sc)).ToList())).ToList(),
            c.Else?.Select(x => Stmt(x, sc)).ToList()),
        StFor f => new IrFor(Ref(f.Pos), Expr(f.Var, sc), Expr(f.From, sc), Expr(f.To, sc), f.By is null ? null : Expr(f.By, sc),
            f.Body.Select(x => Stmt(x, sc)).ToList()),
        StWhile w => new IrWhile(Ref(w.Pos), Cond(w.Cond, sc), w.Body.Select(x => Stmt(x, sc)).ToList()),
        StRepeat r => new IrRepeat(Ref(r.Pos), r.Body.Select(x => Stmt(x, sc)).ToList(), Cond(r.Until, sc)),
        StExit e => new IrExit(Ref(e.Pos)),
        StReturn r => new IrReturn(Ref(r.Pos)),
        StUnknown u => Unk(u),
        _ => new IrUnknownStmt(Ref(s.Pos), s.ToString() ?? "", "nœud syntaxique non traduit"),
    };

    private IrAssign Assign(StAssign a, Scope sc)
    {
        var src = Ref(a.Pos);
        var target = Expr(a.Target, sc);
        var value = Expr(a.Value, sc);
        if (target is not (IrVarRef or IrMember or IrBit or IrBitVar or IrIndex))
            Diag("ERREUR", "IR-AFF-01", "la cible de l'affectation n'est pas une variable", src);
        else if (!target.Type.IsUnknown && !value.Type.IsUnknown && (target.Type.Kind == IrType.Array) != (value.Type.Kind == IrType.Array))
            Diag("ERREUR", "IR-TYP-09", $"affectation {value.Type.Name} → {target.Type.Name} : un tableau et un non-tableau ne sont pas de même forme", src);
        else if (!target.Type.IsUnknown && !value.Type.IsUnknown && !AssignCompatible(target.Type, value))
            Diag("AVERTISSEMENT", "IR-TYP-07",
                $"affectation {value.Type.Name} → {target.Type.Name} : conversion implicite dont la sémantique n'est pas encore spécifiée", src);
        return new IrAssign(src, target, value, a.NonRetentive);
    }

    /// <summary>Compatibilité stricte : même type, ou littéral représentable exactement dans le type cible.</summary>
    private static bool AssignCompatible(IrType target, IrExpr value)
    {
        if (value.Type.Kind != IrType.Literal) return Cmp.Equals(target.Name, value.Type.Name) && target.Kind != IrType.Literal;
        return Unify(target, value) is not null;
    }

    private IrUnknownStmt Unk(StUnknown u)
    {
        var r = Ref(u.Pos);
        Diag("ERREUR", "IR-ST-01", u.Reason, r);
        return new IrUnknownStmt(r, u.Text, u.Reason);
    }

    private IrExpr Cond(StExpr e, Scope sc)
    {
        var x = Expr(e, sc);
        if (!x.Type.IsUnknown && x.Type.Name != "BOOL")
            Diag("AVERTISSEMENT", "IR-TYP-02", $"condition de type {x.Type.Name} (BOOL attendu) : conversion implicite non spécifiée", x.Src);
        return x;
    }

    private IrExpr Expr(StExpr e, Scope sc)
    {
        var src = Ref(e.Pos);
        switch (e)
        {
            case StLiteral l:
                return new IrLiteral(l.LiteralKind switch
                {
                    TokKind.Ident => IrType.Bool,
                    TokKind.Real => IrType.AnyReal,
                    TokKind.Str => IrType.AnyString,
                    _ when l.Text.Contains('#') && !IsBasedInteger(l.Text) => IrType.Unknown($"littéral typé « {l.Text} » non interprété en J1a"),
                    _ => IrType.AnyInt,
                }, src, l.Text);

            case StName n:
            {
                var found = sc.Find(n.Name);
                if (found is null)
                {
                    if (_quietResolution > 0) { }
                    else if (n.Name.StartsWith('\\'))
                        Diag("ERREUR", "IR-RES-05", $"« {n.Name} » : chemin qualifié par « \\ » ; sa règle de portée n'est pas spécifiée et la cible n'est pas déclarée dans la portée courante", src);
                    else if (n.Name.Contains(':'))
                        Diag("ERREUR", "IR-RES-04", $"« {n.Name} » : tag implicite de module d'E/S ou d'état système, non déclaré dans le projet ; la configuration des modules n'est pas analysée (OPAQUE)", src);
                    else
                        Diag("ERREUR", "IR-RES-01", $"référence « {n.Name} » non résolue dans la portée {sc.ScopeName}", src);
                    return new IrVarRef(IrType.Unknown($"« {n.Name} » non résolu"), src, n.Name, null, null);
                }
                if (found.Value.Ambiguous)
                {
                    Diag("ERREUR", "IR-RES-03", $"référence « {n.Name} » ambiguë : plusieurs déclarations dans {found.Value.Scope.ScopeName}", src);
                    return new IrVarRef(IrType.Unknown($"« {n.Name} » ambigu"), src, n.Name, found.Value.Scope.ScopeName, null);
                }
                var tag = found.Value.Tag!;
                var scopeName = found.Value.Scope.ScopeName;
                // Un alias se résout dans la portée où il est déclaré, pas dans celle de l'utilisation.
                var type = tag.TagType == "Alias" ? ResolveAlias(tag, found.Value.Scope)
                    : tag.DataType is null ? IrType.Unknown("DataType absent") : ResolveTypeName(tag.DataType);
                if (!string.IsNullOrEmpty(tag.Dimensions) && tag.Dimensions != "0")
                    type = ArrayOf(type, tag.Dimensions);
                return new IrVarRef(type, src, tag.Name, scopeName, tag.AliasFor);
            }

            case StMember m:
            {
                var target = Expr(m.Target, sc);
                return new IrMember(MemberType(target.Type, m.Member, src), src, target, m.Member);
            }

            case StOmitted:
                return new IrOmitted(IrType.Unknown("argument omis"), src);

            case StBitVar bv:
            {
                var target = Expr(bv.Target, sc);
                var index = Expr(bv.Index, sc);
                IrType t = target.Type.IsUnknown ? IrType.Unknown("cible du bit non typée")
                    : BitWidth(target.Type.Name) is null ? Bad($"accès bit sur le type non entier {target.Type.Name}")
                    : !index.Type.IsUnknown && !IsInteger(index.Type) && index.Type.Name != "ANY_INT" ? Bad($"indice de bit de type {index.Type.Name} (entier attendu)")
                    : IrType.Bool;
                return new IrBitVar(t, src, target, index);

                IrType Bad(string msg) { Diag("ERREUR", "IR-TYP-03", msg, src); return IrType.Unknown(msg); }
            }

            case StBit b:
            {
                var target = Expr(b.Target, sc);
                IrType t = target.Type.IsUnknown ? IrType.Unknown("cible du bit non typée")
                    : BitWidth(target.Type.Name) is int w
                        ? (b.Bit >= 0 && b.Bit < w ? IrType.Bool : Bad($"bit {b.Bit} hors de la plage 0..{w - 1} de {target.Type.Name}"))
                        : Bad($"accès bit sur le type non entier {target.Type.Name}");
                return new IrBit(t, src, target, b.Bit);

                IrType Bad(string msg) { Diag("ERREUR", "IR-TYP-03", msg, src); return IrType.Unknown(msg); }
            }

            case StIndex ix:
            {
                var target = Expr(ix.Target, sc);
                var idx = ix.Indices.Select(i => Expr(i, sc)).ToList();
                IrType t = target.Type.IsUnknown ? IrType.Unknown("cible de l'index non typée")
                    : target.Type.Kind == IrType.Array && target.Type.Element is { } el
                        ? (ix.Indices.Count == target.Type.Name.Count(ch => ch == ',') + 1 ? el : BadIdx($"nombre d'indices ({ix.Indices.Count}) différent du nombre de dimensions de {target.Type.Name}"))
                        : BadIdx($"indexation d'un type non tableau {target.Type.Name}");
                return new IrIndex(t, src, target, idx);

                IrType BadIdx(string msg) { Diag("ERREUR", "IR-TYP-06", msg, src); return IrType.Unknown(msg); }
            }

            case StUnary u:
            {
                var op = Expr(u.Operand, sc);
                IrType t = op.Type.IsUnknown ? IrType.Unknown("opérande non typé")
                    : u.Op == "NOT" ? (op.Type.Name == "BOOL" || IsInteger(op.Type) ? op.Type : IrType.Unknown($"NOT sur {op.Type.Name}"))
                    : (IsNumeric(op.Type) ? op.Type : IrType.Unknown($"- sur {op.Type.Name}"));
                return new IrUnary(t, src, u.Op, op);
            }

            case StBinary bin:
            {
                var l = Expr(bin.Left, sc);
                var r = Expr(bin.Right, sc);
                return new IrBinary(BinaryType(bin.Op, l, r, src), src, bin.Op, l, r);
            }

            case StCall c:
                return Call(c, sc);
        }
        return new IrLiteral(IrType.Unknown("expression non traduite"), src, e.ToString() ?? "");
    }

    private IrCall Call(StCall c, Scope sc)
    {
        var src = Ref(c.Pos);
        var parts0 = c.Name.Split("_TO_", StringSplitOptions.None);
        _cat.DocSt.TryGetValue(c.Name, out var docSt);
        if (docSt is not null && docSt.Form is not ("appel" or "fonction")) docSt = null;   // opérateurs et constructions : pas des appels
        bool known = _aois.ContainsKey(c.Name) || _cat.Instructions.ContainsKey(c.Name) || docSt is not null
            || (parts0.Length == 2 && _cat.Elementary.Contains(parts0[0]) && _cat.Elementary.Contains(parts0[1]));
        if (!known) _quietResolution++;
        List<IrExpr> args;
        try { args = c.Args.Select(a => Expr(a, sc)).ToList(); }
        finally { if (!known) _quietResolution--; }
        if (known && args.Any(a => a is IrOmitted))
            Diag("ERREUR", "IR-ST-04", $"appel de {c.Name} avec un argument omis : la valeur par défaut des paramètres optionnels n'est pas spécifiée", src);

        if (_aois.TryGetValue(c.Name, out var aoi))
        {
            // Convention Logix ST : premier argument = instance, puis paramètres obligatoires (Required) dans l'ordre.
            int expected = 1 + aoi.Parameters.Count(p => p.Required);
            if (args.Count != expected)
                Diag("ERREUR", "IR-AOI-01", $"appel de {aoi.Name} avec {args.Count} argument(s), {expected} attendu(s) (instance + paramètres requis)", src);
            if (args.Count > 0 && !Cmp.Equals(args[0].Type.Name, aoi.Name))
                Diag("ERREUR", "IR-AOI-02", $"l'instance passée à {aoi.Name} est de type {args[0].Type.Name}", src);
            return new IrCall(new IrType("VOID", IrType.Elementary), src, aoi.Name, "AOI", args);
        }

        if (_cat.Instructions.TryGetValue(c.Name, out var info))
        {
            IrType ret = info.Return switch
            {
                null => new IrType("VOID", IrType.Elementary),
                "=arg0" => args.Count > 0 ? args[0].Type : IrType.Unknown("argument absent"),
                var t => ResolveTypeName(t),
            };
            return new IrCall(ret, src, info.Name, "INSTRUCTION", args);
        }

        if (docSt is not null)
        {
            // Instruction ou fonction documentée par RM014 (table Neutral Text Format ST) : existence et nombre d'opérandes seulement ; type de retour NON spécifié.
            if (!VariableArity.Contains(docSt.Name, StringComparer.OrdinalIgnoreCase) && !args.Any(a => a is IrOmitted) && args.Count != docSt.Operands)
                Diag("AVERTISSEMENT", "IR-ST-05", $"{docSt.Name} : {args.Count} argument(s), {docSt.Operands} dans RM014 p. {docSt.Page} (écart possible selon la version ou les arguments facultatifs, ex. MAVE)", src);
            IrType ret2 = docSt.Form == "appel" ? new IrType("VOID", IrType.Elementary) : IrType.Unknown($"type de retour de {docSt.Name} non spécifié par RM014");
            return new IrCall(ret2, src, docSt.Name, "INSTRUCTION", args);
        }

        var parts = c.Name.Split("_TO_", StringSplitOptions.None);
        if (parts.Length == 2 && _cat.Elementary.Contains(parts[0]) && _cat.Elementary.Contains(parts[1]))
        {
            if (args.Count != 1)
                Diag("ERREUR", "IR-CNV-01", $"{c.Name} attend 1 argument, {args.Count} fourni(s)", src);
            else if (!args[0].Type.IsUnknown && args[0].Type.Kind != IrType.Literal && !Cmp.Equals(args[0].Type.Name, parts[0]))
                Diag("AVERTISSEMENT", "IR-CNV-02", $"{c.Name} appliqué à un argument de type {args[0].Type.Name}", src);
            return new IrCall(new IrType(parts[1].ToUpperInvariant(), IrType.Elementary), src, c.Name.ToUpperInvariant(), "CONVERSION", args);
        }

        Diag("ERREUR", "IR-RES-02", $"fonction ou instruction « {c.Name} » inconnue du projet et du catalogue", src);
        return new IrCall(IrType.Unknown($"appel « {c.Name} » non résolu"), src, c.Name, "INCONNU", args);
    }

    /// <summary>
    /// > 0 pendant l'évaluation des arguments d'un appel dont le destinataire est INCONNU : le rôle de ces arguments (variable, classe, attribut…)
    /// n'est pas déterminable ; leurs « références non résolues » seraient des erreurs de source fictives. L'appel porte déjà son propre diagnostic
    /// (IR-RES-02 / IR-RLL-02) et la routine reste PARTIELLE ; les références restent non résolues dans l'IR.
    /// </summary>
    private int _quietResolution;

    private readonly HashSet<TagDef> _aliasesInProgress = new(ReferenceEqualityComparer.Instance);

    private IrType ResolveAlias(TagDef alias, Scope declaringScope)
    {
        if (alias.AliasFor is null) return IrType.Unknown("alias sans cible (AliasFor absent)");
        if (!_aliasesInProgress.Add(alias))
        {
            Diag("ERREUR", "IR-ALI-01", $"cycle d'alias passant par « {alias.Name} »", null);
            return IrType.Unknown("cycle d'alias");
        }
        try
        {
            var expr = StParser.ParseExpression(alias.AliasFor);
            return Expr(expr, declaringScope).Type;
        }
        catch (StSyntaxException ex)
        {
            Diag("ERREUR", "IR-ALI-02", $"cible d'alias « {alias.AliasFor} » illisible : {ex.Message}", null);
            return IrType.Unknown($"cible d'alias « {alias.AliasFor} » illisible");
        }
        finally
        {
            _aliasesInProgress.Remove(alias);
        }
    }

    /// <summary>Type tableau pour une dimension déclarée (« 8 » ou « 2,3 »). « 0 » ou absent = scalaire, traité par l'appelant.</summary>
    private static IrType ArrayOf(IrType element, string dimensions) =>
        new($"ARRAY[{string.Join(',', dimensions.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries))}] OF {element.Name}", IrType.Array, null, element);

    private IrType MemberType(IrType target, string member, SrcRef src)
    {
        if (target.IsUnknown) return IrType.Unknown("cible du membre non typée");
        if (_udts.TryGetValue(target.Name, out var udt))
        {
            var m = udt.Members.FirstOrDefault(x => !x.Hidden && Cmp.Equals(x.Name, member));
            if (m is not null)
            {
                var mt = ResolveTypeName(m.DataType == "BIT" ? "BOOL" : m.DataType);
                return string.IsNullOrWhiteSpace(m.Dimension) || m.Dimension == "0" ? mt : ArrayOf(mt, m.Dimension);
            }
        }
        else if (_aois.TryGetValue(target.Name, out var aoi))
        {
            var p = aoi.Parameters.FirstOrDefault(x => Cmp.Equals(x.Name, member));
            if (p is not null && p.DataType is null && p.TagType == "Alias" && p.AliasFor is not null
                && !string.Equals(p.Usage, "InOut", StringComparison.OrdinalIgnoreCase))
                // Paramètre alias (sans DataType) : son type est celui de sa cible, résolue dans la portée de l'AOI qui le déclare.
                return ResolveAlias(p, new Scope(null, aoi.Parameters.Concat(aoi.LocalTags), $"AOI:{aoi.Name}"));
            if (p is not null && p.DataType is not null)
            {
                if (string.Equals(p.Usage, "InOut", StringComparison.OrdinalIgnoreCase))
                {
                    Diag("ERREUR", "IR-AOI-03", $"le paramètre InOut {aoi.Name}.{member} n'est pas un membre accessible de l'instance", src);
                    return IrType.Unknown("paramètre InOut non accessible comme membre");
                }
                return ResolveTypeName(p.DataType);
            }
        }
        else if (_cat.Structures.TryGetValue(target.Name, out var builtin))
        {
            if (builtin.TryGetValue(member, out var mt))
                return mt.Contains('[') ? IrType.Unknown($"membre tableau {mt} non typé en J1a") : ResolveTypeName(mt);
        }
        else
        {
            var msg = $"accès membre « .{member} » sur le type non structuré {target.Name}";
            Diag("ERREUR", "IR-TYP-04", msg, src);
            return IrType.Unknown(msg);
        }
        var err = $"membre « {member} » absent du type {target.Name}";
        Diag("ERREUR", "IR-TYP-01", err, src);
        return IrType.Unknown(err);
    }

    private IrType BinaryType(string op, IrExpr le, IrExpr re, SrcRef src)
    {
        var (l, r) = (le.Type, re.Type);
        if (l.IsUnknown || r.IsUnknown) return IrType.Unknown("opérande non typé");
        switch (op)
        {
            case "AND" or "OR" or "XOR":
                if (l.Name == "BOOL" && r.Name == "BOOL") return IrType.Bool;
                break;
            case "=" or "<>" or "<" or ">" or "<=" or ">=":
                if (Unify(le, re) is not null && (IsNumeric(l) || IsNumeric(r))) return IrType.Bool;
                if (l.Name == "BOOL" && r.Name == "BOOL") return IrType.Bool;
                break;
            case "+" or "-" or "*" or "/" or "MOD" or "**":
                if (IsNumeric(l) && IsNumeric(r) && Unify(le, re) is { } u && u.Kind != IrType.Literal) return u;
                if (l.Kind == IrType.Literal && r.Kind == IrType.Literal)
                {
                    var msg2 = $"opération {op} entre deux littéraux : évaluation constante non spécifiée en J1a";
                    Diag("AVERTISSEMENT", "IR-TYP-08", msg2, src);
                    return IrType.Unknown(msg2);
                }
                break;
        }
        var msg = $"opération {op} entre {l.Name} et {r.Name} : règle de conversion implicite non spécifiée en J1a";
        Diag("AVERTISSEMENT", "IR-TYP-05", msg, src);
        return IrType.Unknown(msg);
    }

    /// <summary>
    /// Type commun SANS conversion implicite : types concrets identiques, ou littéral représentable exactement
    /// dans le type concret de l'autre opérande (entier dans la plage du type entier ; réel fini pour REAL/LREAL ;
    /// TRUE/FALSE pour BOOL). Un littéral entier n'est jamais promu en réel.
    /// </summary>
    private static IrType? Unify(IrExpr le, IrExpr re) => Unify(le.Type, re) ?? Unify(re.Type, le);

    private static IrType? Unify(IrType concrete, IrExpr other)
    {
        var o = other.Type;
        if (concrete.Kind == IrType.Literal) return null; // l'appel symétrique traite ce cas
        if (o.Kind != IrType.Literal) return Cmp.Equals(concrete.Name, o.Name) ? concrete : null;
        switch (o.Name)
        {
            case "ANY_INT":
                if (!IntRanges.TryGetValue(concrete.Name, out var range)) return null;
                return TryIntLiteral(other, out var v) && v >= range.Min && v <= range.Max ? concrete : null;
            case "ANY_REAL":
                if (concrete.Name is not ("REAL" or "LREAL")) return null;
                return TryRealLiteral(other, concrete.Name == "REAL") ? concrete : null;
            default:
                return null;
        }
    }

    private static readonly Dictionary<string, (System.Numerics.BigInteger Min, System.Numerics.BigInteger Max)> IntRanges = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SINT"] = (sbyte.MinValue, sbyte.MaxValue), ["USINT"] = (0, byte.MaxValue),
        ["INT"] = (short.MinValue, short.MaxValue), ["UINT"] = (0, ushort.MaxValue),
        ["DINT"] = (int.MinValue, int.MaxValue), ["UDINT"] = (0, uint.MaxValue),
        ["LINT"] = (long.MinValue, long.MaxValue), ["ULINT"] = (0, ulong.MaxValue),
    };

    /// <summary>Valeur exacte d'un littéral entier (décimal ou 2#/8#/16#, « _ » autorisé), éventuellement précédé de « - ».</summary>
    internal static bool TryIntLiteral(IrExpr e, out System.Numerics.BigInteger value)
    {
        value = default;
        bool neg = false;
        if (e is IrUnary { Op: "-", Operand: var inner }) { neg = true; e = inner; }
        if (e is not IrLiteral { Type.Name: "ANY_INT" } lit) return false;
        var text = lit.Text.Replace("_", "", StringComparison.Ordinal);
        int radix = 10;
        var hash = text.IndexOf('#');
        if (hash >= 0)
        {
            if (!int.TryParse(text[..hash], System.Globalization.NumberStyles.None, CultureInfo.InvariantCulture, out radix) || radix is not (2 or 8 or 16)) return false;
            text = text[(hash + 1)..];
        }
        if (text.Length == 0) return false;
        System.Numerics.BigInteger acc = 0;
        foreach (var ch in text)
        {
            int d = ch >= '0' && ch <= '9' ? ch - '0' : ch >= 'a' && ch <= 'f' ? ch - 'a' + 10 : ch >= 'A' && ch <= 'F' ? ch - 'A' + 10 : 99;
            if (d >= radix) return false;
            acc = acc * radix + d;
        }
        value = neg ? -acc : acc;
        return true;
    }

    private static bool TryRealLiteral(IrExpr e, bool single)
    {
        if (e is IrUnary { Op: "-", Operand: var inner }) e = inner;
        if (e is not IrLiteral { Type.Name: "ANY_REAL" } lit) return false;
        if (!double.TryParse(lit.Text.Replace("_", "", StringComparison.Ordinal), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return false;
        return single ? float.IsFinite((float)d) : double.IsFinite(d);
    }

    private static readonly Dictionary<string, int> Widths = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SINT"] = 8, ["USINT"] = 8, ["INT"] = 16, ["UINT"] = 16, ["DINT"] = 32, ["UDINT"] = 32, ["LINT"] = 64, ["ULINT"] = 64,
    };

    private static int? BitWidth(string type) => Widths.TryGetValue(type, out var w) ? w : null;
    private static bool IsInteger(IrType t) => Widths.ContainsKey(t.Name) || t.Name == "ANY_INT";
    private static bool IsNumeric(IrType t) => IsInteger(t) || t.Name is "REAL" or "LREAL" or "ANY_REAL";

    private static bool IsBasedInteger(string text)
    {
        var parts = text.Split('#');
        return parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var b) && b is 2 or 8 or 16;
    }
}

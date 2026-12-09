using System.Globalization;
using Mgr.Adapters.Logix.Catalog;
using Mgr.Adapters.Logix.Source;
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
        _udts = src.DataTypes.GroupBy(d => d.Name, Cmp).ToDictionary(g => g.Key, g => g.First(), Cmp);
        _aois = src.AddOnInstructions.GroupBy(a => a.Name, Cmp).ToDictionary(g => g.Key, g => g.First(), Cmp);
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
                a.Routines.Select(r => BuildRoutine(r, scope)).ToList());
        }).ToList();

        var controllerScope = new Scope(null, _src.ControllerTags, "Controller");
        var programs = _src.Programs.Select(p =>
        {
            var scope = new Scope(controllerScope, p.Tags, $"Program:{p.Name}");
            if (p.MainRoutineName is not null && !p.Routines.Any(r => Cmp.Equals(r.Name, p.MainRoutineName)))
                Diag("ERREUR", "IR-PRG-01", $"routine principale « {p.MainRoutineName} » absente du programme {p.Name}", null);
            return new IrProgram(p.Name, p.MainRoutineName, p.Tags.Select(ToVariable).ToList(),
                p.Routines.Select(r => BuildRoutine(r, scope)).ToList());
        }).ToList();

        var tasks = _src.Tasks.Select(t =>
        {
            foreach (var sp in t.ScheduledPrograms.Where(sp => !_src.Programs.Any(p => Cmp.Equals(p.Name, sp))))
                Diag("AVERTISSEMENT", "IR-TSK-01", $"la tâche {t.Name} planifie le programme « {sp} » absent ou non analysé", null);
            return new IrTask(t.Name, t.Type, t.Attributes, t.ScheduledPrograms);
        }).ToList();

        return new IrProject(IrVersion, "Logix5000", _src.Controller.Name, _src.Controller.ProcessorType, _src.SoftwareRevision,
            types, globals, aois, programs, tasks, _diags);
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
        if (_cat.Elementary.Contains(name)) return new IrType(name.ToUpperInvariant(), IrType.Elementary);
        if (_udts.ContainsKey(name)) return new IrType(_udts[name].Name, IrType.Structure);
        if (_aois.ContainsKey(name)) return new IrType(_aois[name].Name, IrType.Aoi);
        if (_cat.Structures.ContainsKey(name)) return new IrType(name.ToUpperInvariant(), IrType.Structure);
        return IrType.Unknown($"type « {name} » absent du projet et du catalogue");
    }

    // ---------- Routines ----------

    private sealed record Scope(Scope? Parent, IEnumerable<TagDef> Vars, string ScopeName)
    {
        public (TagDef Tag, string ScopeName)? Find(string name)
        {
            var t = Vars.FirstOrDefault(v => Cmp.Equals(v.Name, name));
            if (t is not null) return (t, ScopeName);
            return Parent?.Find(name);
        }
    }

    private string _container = "";
    private string _routine = "";

    private IrRoutine BuildRoutine(RoutineDef r, Scope scope)
    {
        if (r.Type != "ST" || r.StLines is null)
            return new IrRoutine(r.Name, r.Type, "OPAQUE", $"langage {r.Type} non analysé en J1a (jalons J3–J6)", null);
        _container = r.Container;
        _routine = r.Name;
        var ast = StParser.Parse(r.StLines);
        var body = ast.Select(s => Stmt(s, scope)).ToList();
        bool partial = ContainsUnknown(body);
        return new IrRoutine(r.Name, "ST", partial ? "PARTIELLE" : "ANALYSEE",
            partial ? "contient des instructions ou des types INCONNU" : null, body);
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
        IrIndex i => Unknown(i.Target) || i.Indices.Any(Unknown),
        IrUnary u => Unknown(u.Operand),
        IrBinary b => Unknown(b.Left) || Unknown(b.Right),
        IrCall c => c.CalleeKind == "INCONNU" || c.Args.Any(Unknown),
        _ => false,
    };

    private SrcRef Ref(StPos p) => new(_container, _routine, p.Line, p.Column);

    private void Diag(string sev, string code, string msg, SrcRef? src) => _diags.Add(new IrDiagnostic(sev, code, msg, src));

    private IrStmt Stmt(StStmt s, Scope sc) => s switch
    {
        StAssign a => new IrAssign(Ref(a.Pos), Expr(a.Target, sc), Expr(a.Value, sc), a.NonRetentive),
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
                    Diag("ERREUR", "IR-RES-01", $"référence « {n.Name} » non résolue dans la portée {sc.ScopeName}", src);
                    return new IrVarRef(IrType.Unknown($"« {n.Name} » non résolu"), src, n.Name, null, null);
                }
                var (tag, scopeName) = found.Value;
                var type = tag.TagType == "Alias" ? ResolveAlias(tag, sc, 0)
                    : tag.DataType is null ? IrType.Unknown("DataType absent") : ResolveTypeName(tag.DataType);
                if (!string.IsNullOrEmpty(tag.Dimensions) && tag.Dimensions != "0")
                    type = new IrType($"ARRAY[{string.Join(',', tag.Dimensions.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries))}] OF {type.Name}", IrType.Array, null, type);
                return new IrVarRef(type, src, tag.Name, scopeName, tag.AliasFor);
            }

            case StMember m:
            {
                var target = Expr(m.Target, sc);
                return new IrMember(MemberType(target.Type, m.Member, src), src, target, m.Member);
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
                return new IrBinary(BinaryType(bin.Op, l.Type, r.Type, src), src, bin.Op, l, r);
            }

            case StCall c:
                return Call(c, sc);
        }
        return new IrLiteral(IrType.Unknown("expression non traduite"), src, e.ToString() ?? "");
    }

    private IrCall Call(StCall c, Scope sc)
    {
        var src = Ref(c.Pos);
        var args = c.Args.Select(a => Expr(a, sc)).ToList();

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

    private IrType ResolveAlias(TagDef alias, Scope sc, int depth)
    {
        if (depth > 16 || alias.AliasFor is null) return IrType.Unknown("alias non résolu (cycle ou cible absente)");
        try
        {
            var expr = StParser.ParseExpression(alias.AliasFor);
            var saved = (_container, _routine);
            var t = Expr(expr, sc).Type;
            (_container, _routine) = saved;
            return t;
        }
        catch (StSyntaxException ex)
        {
            return IrType.Unknown($"cible d'alias « {alias.AliasFor} » illisible : {ex.Message}");
        }
    }

    private IrType MemberType(IrType target, string member, SrcRef src)
    {
        if (target.IsUnknown) return IrType.Unknown("cible du membre non typée");
        if (_udts.TryGetValue(target.Name, out var udt))
        {
            var m = udt.Members.FirstOrDefault(x => !x.Hidden && Cmp.Equals(x.Name, member));
            if (m is not null) return ResolveTypeName(m.DataType == "BIT" ? "BOOL" : m.DataType);
        }
        else if (_aois.TryGetValue(target.Name, out var aoi))
        {
            var p = aoi.Parameters.FirstOrDefault(x => Cmp.Equals(x.Name, member));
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

    private IrType BinaryType(string op, IrType l, IrType r, SrcRef src)
    {
        if (l.IsUnknown || r.IsUnknown) return IrType.Unknown("opérande non typé");
        switch (op)
        {
            case "AND" or "OR" or "XOR":
                if (l.Name == "BOOL" && r.Name == "BOOL") return IrType.Bool;
                break;
            case "=" or "<>" or "<" or ">" or "<=" or ">=":
                if (Unify(l, r) is not null || (l.Name == "BOOL" && r.Name == "BOOL")) return IrType.Bool;
                break;
            case "+" or "-" or "*" or "/" or "MOD" or "**":
                if (IsNumeric(l) && IsNumeric(r) && Unify(l, r) is { } u) return u;
                break;
        }
        var msg = $"opération {op} entre {l.Name} et {r.Name} : règle de conversion implicite non spécifiée en J1a";
        Diag("AVERTISSEMENT", "IR-TYP-05", msg, src);
        return IrType.Unknown(msg);
    }

    /// <summary>Type commun sans conversion implicite : types identiques, ou littéral compatible avec un type concret.</summary>
    private static IrType? Unify(IrType l, IrType r)
    {
        if (l.Name == r.Name && l.Kind != IrType.Literal) return l;
        if (l.Kind == IrType.Literal && r.Kind == IrType.Literal) return l.Name == r.Name ? l : null;
        var (lit, con) = l.Kind == IrType.Literal ? (l, r) : r.Kind == IrType.Literal ? (r, l) : (null!, null!);
        if (lit is null) return null;
        if (lit.Name == "ANY_INT" && IsNumeric(con)) return con;
        if (lit.Name == "ANY_REAL" && con.Name is "REAL" or "LREAL") return con;
        return null;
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

using System.Text;
using Mgr.Adapters.Logix.Import;
using Mgr.Adapters.Logix.Source;
using Mgr.Core.Adapters;
using Mgr.Core.Inventory;
using Mgr.Core.Ir;
using Inv = Mgr.Core.Inventory.Inventory;

namespace Mgr.Adapters.Logix;

/// <summary>Adaptateur source Studio 5000 / RSLogix 5000 — format L5X.</summary>
public sealed class LogixL5xAdapter : ISourceAdapter
{
    public AdapterCapabilities Capabilities { get; } = new(
        Family: "Logix5000",
        AdapterVersion: "0.1.0-j1a",
        Formats: ["L5X"],
        AnalysedLanguages: ["ST", "RLL", "FBD", "SFC (graphe seulement)"],
        OpaqueLanguages: [],
        QualificationLevel: "importable (fichiers synthétiques uniquement ; aucun export réel Studio 5000 testé)");

    public bool CanRead(ReadOnlySpan<byte> head)
    {
        var text = Encoding.UTF8.GetString(head);
        return text.Contains("<RSLogix5000Content", StringComparison.Ordinal);
    }

    public AdapterImportResult Import(byte[] content, string displayPath)
    {
        var source = L5xImporter.Load(content, displayPath);
        var ir = IrBuilder.Build(source);
        return new AdapterImportResult(ir, BuildInventory(source, ir), LogixAccessAnalyzer.Analyze(ir));
    }

    internal static Inv BuildInventory(SourceProject src, IrProject ir)
    {
        var e = new List<InventoryEntry>();
        static string O(XmlOrigin o) => $"{o.Path}:{o.Line}:{o.Column}";

        e.Add(new("Controleur", src.Controller.Name, InventoryStatus.Analysed, null, O(src.Controller.Origin)));
        foreach (var d in src.DataTypes)
        {
            var unknownMembers = ir.Types.First(t => t.Name == d.Name).Fields.Where(f => f.Type.IsUnknown).Select(f => f.Name).ToList();
            e.Add(new("UDT", d.Name, unknownMembers.Count == 0 ? InventoryStatus.Analysed : InventoryStatus.Partial,
                unknownMembers.Count == 0 ? null : "membres de type inconnu : " + string.Join(", ", unknownMembers), O(d.Origin)));
        }
        foreach (var a in src.AddOnInstructions)
        {
            var irA = ir.Aois.First(x => x.Name == a.Name);
            bool partial = irA.Routines.Any(r => r.Status != "ANALYSEE") || irA.Parameters.Concat(irA.Locals).Any(v => v.Type.IsUnknown);
            e.Add(new("AOI", a.Name, partial ? InventoryStatus.Partial : InventoryStatus.Analysed,
                partial ? "routine ou paramètre non entièrement analysé" : null, O(a.Origin)));
            AddRoutines(e, a.Routines, irA.Routines);
        }
        foreach (var t in src.ControllerTags)
            e.Add(TagEntry(t, ir.Globals.First(g => g.Name == t.Name)));
        foreach (var p in src.Programs)
        {
            var irP = ir.Programs.First(x => x.Name == p.Name);
            e.Add(new("Programme", p.Name, irP.Routines.All(r => r.Status == "ANALYSEE") ? InventoryStatus.Analysed : InventoryStatus.Partial,
                irP.Routines.All(r => r.Status == "ANALYSEE") ? null : "au moins une routine non entièrement analysée", O(p.Origin)));
            foreach (var t in p.Tags) e.Add(TagEntry(t, irP.Variables.First(v => v.Name == t.Name)));
            AddRoutines(e, p.Routines, irP.Routines);
        }
        foreach (var t in src.Tasks)
            e.Add(new("Tache", t.Name, InventoryStatus.Partial, "paramètres lus et vérifiés (type, période, priorité, watchdog) ; modèle d'exécution (préemption, cycle) non construit (couche c)", O(t.Origin)));
        foreach (var o in src.OtherElements)
            e.Add(new(o.ElementName, o.Name ?? "", o.Category switch
            {
                L5xImporter.CategoryOpaque => InventoryStatus.Opaque,
                L5xImporter.CategoryOutOfScope => InventoryStatus.OutOfScope,
                _ => InventoryStatus.Unknown,
            }, o.Reason, O(o.Origin)));

        return new Inv(e, CollectInstructions(ir));

        static InventoryEntry TagEntry(TagDef t, IrVariable v) => new(
            t.TagType == "Alias" ? "Alias" : t.Scope.StartsWith("AOI:", StringComparison.Ordinal) ? "ParametreAOI" : "Tag",
            $"{t.Scope}/{t.Name}",
            v.Type.IsUnknown && t.TagType != "Alias" ? InventoryStatus.Partial : InventoryStatus.Analysed,
            v.Type.IsUnknown && t.TagType != "Alias" ? v.Type.Reason : null,
            $"{t.Origin.Path}:{t.Origin.Line}:{t.Origin.Column}");
    }

    private static void AddRoutines(List<InventoryEntry> e, IReadOnlyList<RoutineDef> src, IReadOnlyList<IrRoutine> ir)
    {
        foreach (var r in src)
        {
            var x = ir.First(i => i.Name == r.Name);
            var status = x.Status switch
            {
                "ANALYSEE" => InventoryStatus.Analysed,
                "PARTIELLE" => InventoryStatus.Partial,
                _ => InventoryStatus.Opaque,
            };
            e.Add(new("Routine", $"{r.Container}/{r.Name}", status, x.Reason, $"{r.Origin.Path}:{r.Origin.Line}:{r.Origin.Column}"));
        }
    }

    private static List<InstructionUsage> CollectInstructions(IrProject ir)
    {
        var counts = new Dictionary<(string, string), int>();
        void Visit(IrExpr x)
        {
            switch (x)
            {
                case IrCall c:
                    counts[(c.Callee, c.CalleeKind)] = counts.GetValueOrDefault((c.Callee, c.CalleeKind)) + 1;
                    foreach (var a in c.Args) Visit(a);
                    break;
                case IrMember m: Visit(m.Target); break;
                case IrBit b: Visit(b.Target); break;
                case IrIndex i: Visit(i.Target); foreach (var k in i.Indices) Visit(k); break;
                case IrUnary u: Visit(u.Operand); break;
                case IrBinary b: Visit(b.Left); Visit(b.Right); break;
            }
        }
        void VisitS(IEnumerable<IrStmt>? stmts)
        {
            if (stmts is null) return;
            foreach (var s in stmts)
            {
                switch (s)
                {
                    case IrAssign a: Visit(a.Target); Visit(a.Value); break;
                    case IrCallStmt c: Visit(c.Call); break;
                    case IrIf i: foreach (var b in i.Branches) { Visit(b.Condition); VisitS(b.Body); } VisitS(i.Else); break;
                    case IrCase c: Visit(c.Selector); foreach (var b in c.Branches) VisitS(b.Body); VisitS(c.Else); break;
                    case IrFor f: Visit(f.Variable); Visit(f.From); Visit(f.To); if (f.By is not null) Visit(f.By); VisitS(f.Body); break;
                    case IrWhile w: Visit(w.Condition); VisitS(w.Body); break;
                    case IrRepeat r: VisitS(r.Body); Visit(r.Until); break;
                }
            }
        }
        void VisitR(IEnumerable<IrRllNode> nodes)
        {
            foreach (var n in nodes)
            {
                if (n is IrRllInstr i)
                {
                    counts[(i.Name, i.Kind)] = counts.GetValueOrDefault((i.Name, i.Kind)) + 1;
                    foreach (var o in i.Operands) Visit(o);
                }
                else if (n is IrRllBranch b) foreach (var leg in b.Legs) VisitR(leg);
            }
        }
        foreach (var r in ir.Aois.SelectMany(a => a.Routines).Concat(ir.Programs.SelectMany(p => p.Routines)))
        {
            VisitS(r.Body);
            if (r.Rungs is not null) foreach (var rg in r.Rungs) if (rg.Elements is not null) VisitR(rg.Elements);
            if (r.Sheets is not null)
                foreach (var n in r.Sheets.SelectMany(sh => sh.Nodes))
                {
                    if (n is { Kind: "BLOC", BlockType: not null }) counts[(n.BlockType, n.BlockKind!)] = counts.GetValueOrDefault((n.BlockType, n.BlockKind!)) + 1;
                    if (n.Operand is not null) Visit(n.Operand);
                }
        }
        return counts.OrderBy(k => k.Key.Item1, StringComparer.Ordinal)
            .Select(k => new InstructionUsage(k.Key.Item1, k.Key.Item2, k.Value,
                k.Key.Item2 == "INCONNU" ? "INCONNU" : "NON_QUALIFIEE"))
            .ToList();
    }
}

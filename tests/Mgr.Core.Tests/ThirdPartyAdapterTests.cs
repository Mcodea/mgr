using System.Text;
using Mgr.Adapters.Logix;
using Mgr.Core.Adapters;
using Mgr.Core.Equivalence;
using Mgr.Core.Import;
using Mgr.Core.Inventory;
using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

/// <summary>
/// EX-ARC-04 : adaptateur tiers FICTIF aux caractéristiques réellement différentes de Logix
/// (adressage absolu %MW/%M, types WORD/BIT sans catalogue de structures, ordonnancement en microsecondes,
/// pas de langage ST/RLL/FBD/SFC). Il est défini ICI, dans les tests : le noyau n'en sait rien (R-09).
/// Format inventé « TINYPLC/1 » — ce n'est PAS un format industriel réel.
/// </summary>
[Trait("Exigence", "EX-ARC-04")]
[Trait("Exigence", "EX-ARC-03")]
[Trait("Exigence", "R-09")]
public class ThirdPartyAdapterTests
{
    private sealed class TinyAdapter : ISourceAdapter
    {
        public AdapterCapabilities Capabilities { get; } =
            new("TinyPLC", "0.1", ["TINYPLC/1"], ["TINY"], [], "fictif — non qualifié");

        public bool CanRead(ReadOnlySpan<byte> head) => Encoding.ASCII.GetString(head).StartsWith("TINYPLC/1", StringComparison.Ordinal);

        public AdapterImportResult Import(byte[] content, string displayPath)
        {
            var lines = Encoding.ASCII.GetString(content).Split('\n');
            var vars = new List<IrVariable>();
            var types = new Dictionary<string, IrType>(StringComparer.Ordinal);
            var body = new List<IrStmt>();
            var tasks = new List<IrTask>();
            var diags = new List<IrDiagnostic>();
            var entries = new List<InventoryEntry>();
            var facts = new List<AccessFact>();
            var unspecified = 0;

            SrcRef At(int n) => new("Program:MAIN", "R", n, 1);
            IrType T(string name) => name is "WORD" or "BIT" ? new IrType(name, IrType.Elementary) : IrType.Unknown($"type « {name} » inconnu de l'adaptateur");

            for (var i = 1; i < lines.Length; i++)
            {
                var n = i + 1;
                var p = lines[i].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0) continue;
                switch (p[0])
                {
                    case "VAR" when p.Length == 4:
                        var ty = T(p[2]);
                        vars.Add(new IrVariable(p[3], "Global", "TAG", ty, null, null, "adresse " + p[1], false));
                        types[p[3]] = ty;
                        entries.Add(new InventoryEntry("VARIABLE", p[3], "ANALYSE", null, "TINYPLC"));
                        break;
                    case "SCAN" when p.Length == 3 && p[2].EndsWith("US", StringComparison.Ordinal)
                                      && long.TryParse(p[2][..^2], out var us) && us > 0:
                        int? ms = us % 1000 == 0 ? (int)(us / 1000) : null;   // jamais d'arrondi
                        if (ms is null)
                            diags.Add(new("ERREUR", "TINY-02", $"période {us} µs non multiple de 1 ms : non représentable sans arrondi", At(n)));
                        tasks.Add(new IrTask(p[1], "PERIODIC", new Dictionary<string, string> { ["PeriodUs"] = us.ToString() }, ["MAIN"], RateMs: ms));
                        break;
                    case "LET" when p.Length == 4 && p[2] == "=":
                        if (!types.TryGetValue(p[1], out var tt))
                        {
                            diags.Add(new("ERREUR", "TINY-01", $"variable « {p[1]} » non déclarée", At(n)));
                            body.Add(new IrUnknownStmt(At(n), lines[i].Trim(), "variable cible non déclarée"));
                            break;
                        }
                        facts.Add(new AccessFact($"Global/{p[1]}", p[1], AccessKind.Write, At(n), "LET : cible"));
                        IrExpr value;
                        if (long.TryParse(p[3], out var lit))
                        {
                            var max = tt.Name == "BIT" ? 1 : 65535;
                            if (lit < 0 || lit > max)
                                diags.Add(new("ERREUR", "TINY-03", $"littéral {lit} hors de la plage de {tt.Name}", At(n)));
                            value = new IrLiteral(IrType.AnyInt, At(n), p[3]);
                        }
                        else if (types.TryGetValue(p[3], out var st))
                        {
                            facts.Add(new AccessFact($"Global/{p[3]}", p[3], AccessKind.Read, At(n), "LET : source"));
                            value = new IrVarRef(st, At(n), p[3], "Global", null);
                        }
                        else
                        {
                            diags.Add(new("ERREUR", "TINY-01", $"« {p[3]} » ni littéral ni variable déclarée", At(n)));
                            body.Add(new IrUnknownStmt(At(n), lines[i].Trim(), "valeur inconnue"));
                            break;
                        }
                        body.Add(new IrAssign(At(n), new IrVarRef(tt, At(n), p[1], "Global", null), value, false));
                        break;
                    default:
                        // R-08 : rien n'est ignoré en silence.
                        entries.Add(new InventoryEntry("LIGNE", $"ligne {n}", "INCONNU", "ligne non reconnue : " + lines[i].Trim(), "TINYPLC"));
                        unspecified++;
                        break;
                }
            }

            var routine = new IrRoutine("R", "TINY", diags.Count == 0 && unspecified == 0 ? "ANALYSEE" : "PARTIELLE", null, body);
            var ir = new IrProject("0.1", "TinyPLC", "tiny", null, null, [], vars, [],
                [new IrProgram("MAIN", "R", [], [routine])], tasks, diags);
            var acc = new AccessAnalysis(facts, unspecified > 0 ? [new UnspecifiedUse("TINY:LIGNE_INCONNUE", unspecified)] : [], 0);
            return new AdapterImportResult(ir, new Inventory.Inventory(entries, []), acc);
        }
    }

    private static ImportOutcome Imp(string text) =>
        new ImportService([new LogixL5xAdapter(), new TinyAdapter()]).Import(Encoding.ASCII.GetBytes(text), "t.tiny");

    private const string Good = "TINYPLC/1\nVAR %MW1 WORD compteur\nVAR %M5 BIT marche\nSCAN main 50000US\nLET compteur = 5\nLET marche = compteur\n";

    [Fact]
    public void Le_noyau_choisit_l_adaptateur_tiers_par_capacites_a_cote_de_Logix()
    {
        var o = Imp(Good);
        Assert.Equal("TinyPLC", o.Adapter.Family);
        Assert.Equal("TinyPLC", o.Ir.SourceFamily);
        Assert.Equal(50, o.Ir.Tasks.Single().RateMs);           // 50000 µs → 50 ms exacts
        Assert.Contains(o.Ir.Globals, v => v.Name == "compteur" && v.Usage == "adresse %MW1");
        Assert.Equal("ANALYSEE", o.Ir.Programs[0].Routines[0].Status);
    }

    [Fact]
    public void Le_contrat_d_equivalence_se_construit_sans_aucune_connaissance_de_la_source()
    {
        var c1 = EquivalenceContractBuilder.Build(Imp(Good));
        var c2 = EquivalenceContractBuilder.Build(Imp(Good));
        Assert.Equal(c1.Hash, c2.Hash);
        Assert.True(EquivalenceContractBuilder.VerifyHash(c1));
        Assert.Equal("TinyPLC", c1.Identity.SourceFamily);
        var compteur = c1.Variables.Single(v => v.Name == "compteur");
        Assert.Equal((1, 1), (compteur.Reads, compteur.Writes));          // LET marche = compteur ; LET compteur = 5
        Assert.False(c1.UnconditionalVerdictAllowed);
        Assert.All(c1.Items.Where(i => i.Status != ItemStatus.Derived), i => Assert.Null(i.Value));
    }

    [Fact]
    public void Periode_non_multiple_de_1_ms_jamais_arrondie()
    {
        var o = Imp("TINYPLC/1\nSCAN t 1500US\n");
        Assert.Null(o.Ir.Tasks.Single().RateMs);
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "TINY-02");
    }

    [Fact]
    public void Litteral_hors_plage_et_ligne_inconnue_sont_signales_jamais_ignores()
    {
        var o = Imp("TINYPLC/1\nVAR %M1 BIT b\nLET b = 2\nFOO bar\nLET z = 1\n");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "TINY-03");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "TINY-01");
        Assert.Contains(o.Inventory.Entries, e => e.Status == "INCONNU" && e.Reason!.Contains("FOO bar"));
        Assert.Equal("PARTIELLE", o.Ir.Programs[0].Routines[0].Status);
        var c = EquivalenceContractBuilder.Build(o);
        Assert.Contains(c.Items, i => i.Id == "EQV-ACC-01" && i.Basis.Contains("TINY:LIGNE_INCONNUE"));
        Assert.Contains(c.Items, i => i.Id == "EQV-COV-01");
    }

    [Fact]
    public void Un_fichier_L5X_n_est_pas_capte_par_l_adaptateur_tiers_et_inversement()
    {
        var svc = new ImportService([new LogixL5xAdapter(), new TinyAdapter()]);
        Assert.Equal("Logix5000", svc.ImportFile(TestData.CorpusSt).Adapter.Family);
        Assert.Equal("TinyPLC", svc.Import(Encoding.ASCII.GetBytes(Good), "x").Adapter.Family);
    }
}

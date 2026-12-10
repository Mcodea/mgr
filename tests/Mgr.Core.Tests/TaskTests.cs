using Mgr.Adapters.Logix;
using Mgr.Core.Import;

namespace Mgr.Core.Tests;

[Trait("Exigence", "EX-IR-04")]
[Trait("Exigence", "R-08")]
public class TaskTests
{
    private static ImportOutcome Imp(string tasksXml, string programs = "P1,P2") => new ImportService([new LogixL5xAdapter()]).Import(
        TestData.L5x("<Programs>" + string.Join("", programs.Split(',').Select(p => $"<Program Name=\"{p}\"/>")) + $"</Programs><Tasks>{tasksXml}</Tasks>"), "t.L5X");

    private static int _n;

    private static string Task(string attrs, params string[] programs) =>
        $"<Task Name=\"T{Interlocked.Increment(ref _n)}\" {attrs}><ScheduledPrograms>{string.Concat(programs.Select(p => $"<ScheduledProgram Name=\"{p}\"/>"))}</ScheduledPrograms></Task>";

    private static string[] Codes(ImportOutcome o) => o.Ir.Diagnostics.Select(d => d.Code).ToArray();

    [Fact]
    public void Parametres_valides_lus_exactement_sans_valeur_par_defaut()
    {
        var o = Imp(Task("Type=\"PERIODIC\" Rate=\"100\" Priority=\"10\" Watchdog=\"500\" InhibitTask=\"false\"", "P1") +
                    Task("Type=\"CONTINUOUS\" Priority=\"15\"", "P2"));
        Assert.Empty(o.Ir.Diagnostics);
        var p = o.Ir.Tasks[0];
        Assert.Equal((100, 10, 500, false), (p.RateMs, p.Priority, p.WatchdogMs, p.Inhibited));
        var c = o.Ir.Tasks[1];
        Assert.Equal((null, 15, null, null), (c.RateMs, c.Priority, c.WatchdogMs, c.Inhibited));   // absents : null, jamais 0 ni valeur inventée
    }

    [Theory]
    [InlineData("Type=\"PERIODIC\" Priority=\"10\"", "IR-TSK-05")]                 // période absente
    [InlineData("Type=\"PERIODIC\" Rate=\"abc\" Priority=\"10\"", "IR-TSK-02")]    // période illisible
    [InlineData("Type=\"PERIODIC\" Rate=\"0\" Priority=\"10\"", "IR-TSK-03")]      // période nulle
    [InlineData("Type=\"PERIODIC\" Rate=\"10\" Priority=\"16\"", "IR-TSK-03")]     // priorité hors 1..15
    [InlineData("Type=\"PERIODIC\" Rate=\"10\" Priority=\"0\"", "IR-TSK-03")]
    [InlineData("Type=\"PERIODIC\" Rate=\"10\" Priority=\"-1\"", "IR-TSK-02")]
    [InlineData("Type=\"PERIODIC\" Rate=\"10\" Watchdog=\"x\"", "IR-TSK-02")]
    [InlineData("Type=\"PERIODIC\" Rate=\"10\" InhibitTask=\"peut-etre\"", "IR-TSK-02")]
    [InlineData("Type=\"AUTRE\" Rate=\"10\"", "IR-TSK-04")]
    [InlineData("Rate=\"10\"", "IR-TSK-04")]
    public void Parametres_invalides_signales(string attrs, string code)
    {
        var o = Imp(Task(attrs, "P1"));
        Assert.Contains(code, Codes(o));
    }

    [Fact]
    public void Deux_taches_continues_signalees()
    {
        var o = Imp("<Task Name=\"A\" Type=\"CONTINUOUS\" Priority=\"5\"/><Task Name=\"B\" Type=\"CONTINUOUS\" Priority=\"6\"/>");
        Assert.Contains("IR-TSK-08", Codes(o));
    }

    [Fact]
    public void Programme_planifie_deux_fois_ou_inexistant_signale()
    {
        var o = Imp("<Task Name=\"A\" Type=\"CONTINUOUS\" Priority=\"5\"><ScheduledPrograms><ScheduledProgram Name=\"P1\"/><ScheduledProgram Name=\"P1\"/><ScheduledProgram Name=\"Nul\"/></ScheduledPrograms></Task>" +
                    "<Task Name=\"B\" Type=\"PERIODIC\" Rate=\"5\" Priority=\"6\"><ScheduledPrograms><ScheduledProgram Name=\"P1\"/></ScheduledPrograms></Task>");
        Assert.Equal(2, Codes(o).Count(c => c == "IR-TSK-07"));
        Assert.Contains("IR-TSK-01", Codes(o));
    }

    [Fact]
    public void Tache_evenementielle_signalee_comme_non_modelisee()
    {
        var o = Imp("<Task Name=\"E\" Type=\"EVENT\" Priority=\"3\"><EventInfo EventTrigger=\"Axis Home\"/></Task>");
        Assert.Contains("IR-TSK-06", Codes(o));
        Assert.Contains(o.Inventory.Entries, e => e.Kind == "EventInfo" && e.Status == "OPAQUE");
    }

    [Fact]
    public void Corpus_ST_tache_lue_et_sans_diagnostic_de_tache()
    {
        var o = new ImportService([new LogixL5xAdapter()]).ImportFile(TestData.CorpusSt);
        var t = Assert.Single(o.Ir.Tasks);
        Assert.Equal((100, 10, 500, false), (t.RateMs, t.Priority, t.WatchdogMs, t.Inhibited));
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code.StartsWith("IR-TSK", StringComparison.Ordinal));
        // Le modèle d'exécution n'étant pas construit, la tâche reste PARTIELLE dans l'inventaire.
        Assert.Contains(o.Inventory.Entries, e => e.Kind == "Tache" && e.Status == "ANALYSE_PARTIELLE" && e.Reason!.Contains("non construit"));
    }
}

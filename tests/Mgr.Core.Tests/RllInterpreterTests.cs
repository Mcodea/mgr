using Mgr.Adapters.Logix;
using Mgr.Core.Exec;
using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

/// <summary>
/// Exécution ladder (XIC, XIO, OTE, OTL, OTU) sur l'IR ; actions d'exécution relues dans 1756-RM018B p. 83-89
/// (tableaux « Condition/State / Action Taken »). Le reste du ladder n'est pas modélisé (Unsupported).
/// </summary>
[Trait("Exigence", "EX-EQV-05")]
[Trait("Exigence", "R-08")]
public class RllInterpreterTests
{
    private static string Tag(string n, string t = "BOOL") => TestData.Tag(n, t);

    private static IrRoutine Routine(string tags, params string[] rungs)
    {
        var rs = string.Concat(rungs.Select((r, i) => $"<Rung Number=\"{i}\" Type=\"N\"><Text><![CDATA[{r}]]></Text></Rung>"));
        byte[] b = TestData.L5x($"<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>{tags}</Tags><Routines><Routine Name=\"R\" Type=\"RLL\"><RLLContent>{rs}</RLLContent></Routine></Routines></Program></Programs>");
        return new ImportService([new LogixL5xAdapter()]).Import(b, "t.L5X").Ir.Programs.Single().Routines.Single();
    }

    private static bool B(IrInterpreter it, string k) => ((BoolValue)it.State.Get(k)!).V;
    private static void Set(IrInterpreter it, string k, bool v) => it.State.Set(k, new BoolValue(v));

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    public void Xic_xio_ote_table_de_verite(bool a, bool b, bool expected)
    {
        var r = Routine(Tag("a") + Tag("b") + Tag("o"), "XIC(a)XIO(b)OTE(o);");
        var it = new IrInterpreter();
        Set(it, "a", a); Set(it, "b", b);
        var res = it.Run(r);
        Assert.Equal(RunStatus.Completed, res.Status);
        Assert.Equal(expected, B(it, "o"));
    }

    [Fact]
    public void Ote_efface_le_bit_quand_le_rung_est_faux()
    {
        var r = Routine(Tag("a") + Tag("o"), "XIC(a)OTE(o);");
        var it = new IrInterpreter();
        Set(it, "a", true); it.Run(r);
        Assert.True(B(it, "o"));
        Set(it, "a", false); it.Run(r);
        Assert.False(B(it, "o"));
    }

    [Fact]
    public void Otl_et_otu_ne_changent_rien_quand_le_rung_est_faux()
    {
        var r = Routine(Tag("a") + Tag("l") + Tag("u"), "XIC(a)OTL(l)OTU(u);");
        var it = new IrInterpreter();
        Set(it, "l", false); Set(it, "u", true); Set(it, "a", false);
        it.Run(r);
        Assert.False(B(it, "l")); Assert.True(B(it, "u"));
        Set(it, "a", true); it.Run(r);
        Assert.True(B(it, "l")); Assert.False(B(it, "u"));
        Set(it, "a", false); it.Run(r); // verrouillage conservé
        Assert.True(B(it, "l"));
    }

    [Fact]
    public void Branches_en_parallele_ou_logique_et_hypothese_d_ordre()
    {
        var r = Routine(Tag("a") + Tag("b") + Tag("c") + Tag("o"), "[XIC(a),XIC(b)XIC(c)]OTE(o);");
        foreach ((bool a, bool b, bool c, bool exp) in new[] { (false, false, false, false), (true, false, false, true), (false, true, false, false), (false, true, true, true) })
        {
            var it = new IrInterpreter();
            Set(it, "a", a); Set(it, "b", b); Set(it, "c", c);
            var res = it.Run(r);
            Assert.Equal(exp, B(it, "o"));
            Assert.Contains("ORDRE_D_EXECUTION_DES_JAMBES_DE_BRANCHE_NON_VERIFIE", res.Assumptions);
        }
    }

    [Fact]
    public void Branche_apres_une_entree_fausse_herite_de_la_condition_du_rung()
    {
        var r = Routine(Tag("a") + Tag("b") + Tag("c") + Tag("o"), "XIC(a)[XIC(b),XIC(c)]OTE(o);");
        var it = new IrInterpreter();
        Set(it, "a", false); Set(it, "b", true); Set(it, "c", true);
        it.Run(r);
        Assert.False(B(it, "o"));
        Set(it, "a", true); it.Run(r);
        Assert.True(B(it, "o"));
    }

    [Fact]
    public void Prescan_efface_ote_et_ne_touche_ni_otl_ni_otu_postscan_idem()
    {
        var r = Routine(Tag("a") + Tag("e") + Tag("l") + Tag("u"), "XIC(a)OTE(e)OTL(l)OTU(u);");
        foreach (var mode in new[] { ScanMode.Prescan, ScanMode.Postscan })
        {
            var it = new IrInterpreter();
            Set(it, "a", true); Set(it, "e", true); Set(it, "l", false); Set(it, "u", true);
            var res = it.Run(r, mode);
            Assert.Equal(RunStatus.Completed, res.Status);
            Assert.False(B(it, "e"));
            Assert.False(B(it, "l"));
            Assert.True(B(it, "u"));
        }
    }

    [Fact]
    public void Instruction_non_modelisee_inconnue_ou_rung_non_analyse_arrete_l_execution()
    {
        var it = new IrInterpreter();
        var ton = Routine(Tag("a") + TestData.Tag("T", "TIMER"), "XIC(a)TON(T,?,?);");
        Assert.Equal(RunStatus.Unsupported, it.Run(ton).Status);
        var mov = Routine(Tag("a") + TestData.Tag("x", "DINT") + TestData.Tag("y", "DINT"), "XIC(a)MOV(x,y);");
        var res = it.Run(mov);
        Assert.Equal(RunStatus.Unsupported, res.Status);
        Assert.Contains("MOV", res.Message);
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine(Tag("a"), "XIC(a"), ScanMode.Normal).Status);
    }

    [Fact]
    public void Operande_non_booleen_ou_non_resolu_non_pris_en_charge()
    {
        var it = new IrInterpreter();
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine(TestData.Tag("x", "DINT"), "XIC(x);")).Status);
        Assert.Equal(RunStatus.Unsupported, it.Run(Routine("", "XIC(ghost);")).Status);
    }

    [Fact]
    public void Prescan_non_modelise_hors_ladder()
    {
        var it = new IrInterpreter();
        var st = new IrRoutine("R", "ST", "ANALYSEE", null, []);
        Assert.Equal(RunStatus.Unsupported, it.Run(st, ScanMode.Prescan).Status);
    }
}

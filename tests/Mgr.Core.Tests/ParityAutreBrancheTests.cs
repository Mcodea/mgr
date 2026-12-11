using System.Text;
using Mgr.Adapters.Logix;
using Mgr.Core.Equivalence;
using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

/// <summary>
/// Parité fonctionnelle : cas de référence croisée de l'autre branche (J1a, CrossReferenceTests) rejoués sur l'IR et
/// <see cref="LogixAccessAnalyzer"/>. Les écarts de représentation sont voulus (pas de « CallArgument » : le sens des
/// opérandes d'instruction n'est jamais deviné, il est déclaré non spécifié).
/// </summary>
[Trait("Exigence", "R-08")]
public class ParityAutreBrancheTests
{
    private const string MotorUdt =
        "<DataTypes><DataType Name=\"MotorData\"><Members>" +
        "<Member Name=\"Speed\" DataType=\"DINT\" Dimension=\"0\" Hidden=\"false\"/>" +
        "<Member Name=\"Running\" DataType=\"BOOL\" Dimension=\"0\" Hidden=\"false\"/>" +
        "</Members></DataType></DataTypes>";

    private static string Tag(string n, string t, string d = "") => TestData.Tag(n, t, d);

    private static ImportOutcome Imp(string tags, string st)
    {
        var sb = new StringBuilder();
        string[] lines = st.Split('\n');
        for (int i = 0; i < lines.Length; i++) sb.Append($"<Line Number=\"{i}\"><![CDATA[{lines[i]}]]></Line>\n");
        byte[] b = TestData.L5x(MotorUdt + $"<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>{tags}</Tags><Routines><Routine Name=\"R\" Type=\"ST\"><STContent>\n{sb}</STContent></Routine></Routines></Program></Programs>");
        return new ImportService([new LogixL5xAdapter()]).Import(b, "t.L5X");
    }

    private static AccessAnalysis A(ImportOutcome o) => LogixAccessAnalyzer.Analyze(o.Ir);

    [Fact]
    public void Lectures_et_ecritures_resolues_dans_l_ordre()
    {
        var a = A(Imp(Tag("Start", "BOOL") + Tag("Counter", "DINT") + Tag("Motor1", "MotorData"),
            "IF Start THEN Counter := Counter + 1; Motor1.Running := TRUE; END_IF;"));
        Assert.Equal(0, a.UnresolvedReferences);
        Assert.Equal(new[] { "Counter:ECRITURE", "Counter:LECTURE", "Motor1.Running:ECRITURE", "Start:LECTURE" },
            a.Facts.Select(f => $"{f.Path}:{f.Access}").Distinct().Order().ToArray());
    }

    [Fact]
    public void Racine_inconnue_et_membre_inconnu_non_resolus()
    {
        Assert.True(A(Imp("", "Ghost := 1;")).UnresolvedReferences > 0);
        var o = Imp(Tag("Motor1", "MotorData"), "Motor1.Nope := 1;");
        Assert.True(A(o).UnresolvedReferences > 0 || o.Ir.Diagnostics.Any(d => d.Severity == "ERREUR"));
    }

    [Fact]
    public void Tableaux_indices_et_bits()
    {
        var a = A(Imp(Tag("Arr", "DINT", "10") + Tag("i", "DINT") + Tag("Flag", "BOOL"), "Arr[i] := Arr[2] + 1; Flag := i.3;"));
        Assert.Equal(0, a.UnresolvedReferences);
        Assert.Contains(a.Facts, f => f.Path == "i" && f.Access == AccessKind.Read);
        Assert.Contains(a.Facts, f => f.Path == "Arr[*]" && f.Access == AccessKind.Write);
        Assert.Contains(a.Facts, f => f.Path == "Arr[*]" && f.Access == AccessKind.Read);
        Assert.Contains(a.Facts, f => f.Path == "Flag" && f.Access == AccessKind.Write);
        Assert.Contains(a.Facts, f => f.Path.StartsWith("i", StringComparison.Ordinal) && f.Path != "i" && f.Access == AccessKind.Read);
    }

    [Fact]
    public void Argument_d_instruction_sens_non_specifie_et_membre_lu()
    {
        var a = A(Imp(Tag("MyTimer", "TIMER") + Tag("Out", "BOOL"), "TONR(MyTimer); Out := MyTimer.DN;"));
        Assert.Contains(a.Unspecified, u => u.Element.Contains("TONR", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(a.Facts, f => f.Path == "MyTimer.DN" && f.Access == AccessKind.Read);
        Assert.DoesNotContain(a.Facts, f => f.Path == "MyTimer" && f.Access == AccessKind.Write);
    }

    [Fact]
    public void Instruction_non_analysee_et_le_reste_continue()
    {
        var o = Imp(Tag("b", "DINT"), "a := ; b := 1;");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-ST-01");
        Assert.Contains(A(o).Facts, f => f.Path == "b" && f.Access == AccessKind.Write);
    }

    [Fact]
    public void Noms_insensibles_a_la_casse()
    {
        var o = Imp(Tag("StartCmd", "BOOL") + Tag("x", "BOOL"), "x := startcmd;");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Severity == "ERREUR");
        Assert.Equal(0, A(o).UnresolvedReferences);
    }

    [Fact]
    public void Membres_COUNTER_et_FBD_TIMER_types_du_catalogue_ecart_CD_documente()
    {
        var o = Imp(Tag("C", "COUNTER") + Tag("T", "FBD_TIMER") + Tag("Out", "BOOL"), "Out := C.DN; T.PRE := 500; T.TimerEnable := TRUE; Out := C.CD;");
        var types = o.Ir.Programs.Single().Routines.Single().Body!.OfType<IrAssign>().Select(x => x.Target.Type.Name + "/" + x.Value.Type.Name).ToArray();
        Assert.Equal(["BOOL/BOOL", "DINT/ANY_INT", "BOOL/BOOL", "BOOL/BOOL"], types);
        // ÉCART DOCUMENTÉ avec l'autre branche : elle laissait COUNTER.CD « non relevé » ; le catalogue courant (logix-types.json) le déclare BOOL.
        // Sa provenance doit être rattachée au manuel avant qualification (docs/INTERPRETE_ST.md, parité).
    }
}

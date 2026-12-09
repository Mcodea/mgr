using System.Text;
using Mgr.Core.Ir;
using Mgr.Core.St;

namespace Mgr.Core.Tests;

public class CrossReferenceTests
{
    private static string SamplePath => Path.Combine(AppContext.BaseDirectory, "corpus", "demo_st.L5X");

    private const string MotorUdt =
        "<DataTypes><DataType Name=\"MotorData\"><Members>" +
        "<Member Name=\"Speed\" DataType=\"DINT\" Dimension=\"0\" Hidden=\"false\"/>" +
        "<Member Name=\"Running\" DataType=\"BOOL\" Dimension=\"0\" Hidden=\"false\"/>" +
        "</Members></DataType></DataTypes>";

    private static string Tag(string name, string type, string? dims = null) =>
        $"<Tag Name=\"{name}\" TagType=\"Base\" DataType=\"{type}\"" + (dims is null ? "" : $" Dimensions=\"{dims}\"") + "/>";

    private static CrossReferenceResult Xref(string controllerTags, string st)
    {
        string xml =
            "<RSLogixProject><Controller Name=\"C\">" + MotorUdt +
            "<Tags>" + controllerTags + "</Tags>" +
            "<Programs><Program Name=\"P\"><Routines><Routine Name=\"R\" Type=\"ST\"><STContent/></Routine></Routines></Program></Programs>" +
            "</Controller></RSLogixProject>";
        Inventory inv = L5xImporter.Import(new MemoryStream(Encoding.UTF8.GetBytes(xml))).Inventory;
        RoutineInfo routine = inv.Programs[0].Routines[0];
        SymbolScope scope = SymbolScope.ForRoutine(inv, routine);
        return CrossReferencer.Analyze(StParser.ParseText(st).Statements, scope);
    }

    private static Inventory Sample()
    {
        using var fs = File.OpenRead(SamplePath);
        return L5xImporter.Import(fs).Inventory;
    }

    [Fact]
    public void Tags_types_utilisateur_et_parametres_aoi_extraits()
    {
        Inventory inv = Sample();

        Assert.Equal(new[] { "StartCmd", "Motor1" }, inv.ControllerTags!.Select(t => t.Name).ToArray());
        Assert.Equal(new[] { "BOOL", "MotorData" }, inv.ControllerTags!.Select(t => t.DataType).ToArray());

        TagInfo counter = Assert.Single(inv.Programs[0].Tags!);
        Assert.Equal("Counter", counter.Name);
        Assert.Equal("DINT", counter.DataType);

        UdtInfo udt = Assert.Single(inv.UserTypes!);
        Assert.Equal("MotorData", udt.Name);
        Assert.Equal(new[] { "Speed", "Running" }, udt.Members.Select(m => m.Name).ToArray());

        AoiInfo aoi = inv.AddOnInstructions[0];
        Assert.Equal(new[] { "InValue", "OutValue" }, aoi.Parameters!.Select(p => p.Name).ToArray());
        Assert.Equal("Input", aoi.Parameters![0].Usage);
        Assert.Equal("REAL", aoi.Parameters![1].DataType);
    }

    [Fact]
    public void Echantillon_lectures_et_ecritures_de_la_routine_principale()
    {
        Inventory inv = Sample();
        RoutineInfo main = inv.Programs[0].Routines.Single(r => r.Name == "MainRoutine");
        SymbolScope scope = SymbolScope.ForRoutine(inv, main);

        CrossReferenceResult result = CrossReferencer.Analyze(StParser.Parse(main.StLines!).Statements, scope);

        Assert.Empty(result.Unanalyzed);
        Assert.Equal(
            new[] { "StartCmd:Read", "Counter:Write", "Counter:Read", "Motor1.Running:Write" },
            result.Accesses.Select(a => $"{a.Path}:{a.Kind}").ToArray());
        Assert.All(result.Accesses, a => Assert.Equal(Resolution.Resolved, a.Resolution));
        Assert.Equal("DINT", result.Accesses[1].DataType);
        Assert.Equal("BOOL", result.Accesses[3].DataType);
        Assert.Equal(new SourcePos(1, 5), result.Accesses[1].Pos);
    }

    [Fact]
    public void Racine_inconnue_reste_non_resolue()
    {
        CrossReferenceResult r = Xref("", "Ghost := 1;");
        SymbolAccess a = Assert.Single(r.Accesses);
        Assert.Equal(AccessKind.Write, a.Kind);
        Assert.Equal(Resolution.UnknownRoot, a.Resolution);
        Assert.Null(a.DataType);
    }

    [Fact]
    public void Membre_inconnu_d_un_type_utilisateur_signale()
    {
        CrossReferenceResult r = Xref(Tag("Motor1", "MotorData"), "Motor1.Nope := 1;");
        SymbolAccess a = Assert.Single(r.Accesses);
        Assert.Equal("Motor1.Nope", a.Path);
        Assert.Equal(Resolution.UnknownMember, a.Resolution);
    }

    [Fact]
    public void Tableaux_indices_et_acces_aux_bits()
    {
        CrossReferenceResult r = Xref(
            Tag("Arr", "DINT", "10") + Tag("i", "DINT") + Tag("Flag", "BOOL"),
            "Arr[i] := Arr[2] + 1; Flag := i.3;");

        Assert.Empty(r.Unanalyzed);
        Assert.Contains(r.Accesses, a => a.Path == "i" && a.Kind == AccessKind.Read && a.Resolution == Resolution.Resolved);
        Assert.Contains(r.Accesses, a => a.Path == "Arr[*]" && a.Kind == AccessKind.Write && a.DataType == "DINT" && a.Resolution == Resolution.Resolved);
        Assert.Contains(r.Accesses, a => a.Path == "Arr[2]" && a.Kind == AccessKind.Read && a.DataType == "DINT");
        Assert.Contains(r.Accesses, a => a.Path == "Flag" && a.Kind == AccessKind.Write && a.DataType == "BOOL");
        Assert.Contains(r.Accesses, a => a.Path == "i.3" && a.Kind == AccessKind.Read && a.DataType == "BOOL" && a.Resolution == Resolution.Resolved);
    }

    [Fact]
    public void Argument_d_appel_en_instruction_sens_non_deduit()
    {
        CrossReferenceResult r = Xref(Tag("MyTimer", "TIMER") + Tag("Out", "BOOL"), "TONR(MyTimer); Out := MyTimer.DN;");

        SymbolAccess arg = r.Accesses.Single(a => a.Path == "MyTimer");
        Assert.Equal(AccessKind.CallArgument, arg.Kind);
        Assert.Equal("TIMER", arg.DataType);
        Assert.Equal(Resolution.Resolved, arg.Resolution);

        SymbolAccess done = r.Accesses.Single(a => a.Path == "MyTimer.DN");
        Assert.Equal(AccessKind.Read, done.Kind);
        Assert.Equal("BOOL", done.DataType);
    }

    [Fact]
    public void Instruction_non_analysee_retournee_et_le_reste_continue()
    {
        CrossReferenceResult r = Xref("", "a := ; b := 1;");
        UnparsedStmt bad = Assert.Single(r.Unanalyzed);
        Assert.Equal("a := ;", bad.Text);
        Assert.Contains(r.Accesses, a => a.Path == "b" && a.Kind == AccessKind.Write);
    }

    [Fact]
    public void Portee_d_une_aoi_ne_voit_pas_les_tags_du_controleur()
    {
        Inventory inv = Sample();
        RoutineInfo logic = inv.AddOnInstructions[0].Routines[0];
        SymbolScope scope = SymbolScope.ForRoutine(inv, logic);

        CrossReferenceResult r = CrossReferencer.Analyze(
            StParser.ParseText("OutValue := InValue * 2.0; x := StartCmd;").Statements, scope);

        Assert.Contains(r.Accesses, a => a.Path == "OutValue" && a.Kind == AccessKind.Write && a.DataType == "REAL" && a.Resolution == Resolution.Resolved);
        Assert.Contains(r.Accesses, a => a.Path == "InValue" && a.Kind == AccessKind.Read && a.DataType == "REAL");
        Assert.Contains(r.Accesses, a => a.Path == "StartCmd" && a.Resolution == Resolution.UnknownRoot);
    }

    [Fact]
    public void Structure_counter_connue_et_membre_non_releve_reste_non_analyse()
    {
        CrossReferenceResult r = Xref(Tag("C", "COUNTER") + Tag("Out", "BOOL"), "Out := C.DN; Out := C.CD;");
        SymbolAccess dn = r.Accesses.Single(a => a.Path == "C.DN");
        Assert.Equal("BOOL", dn.DataType);
        Assert.Equal(Resolution.Resolved, dn.Resolution);

        // CD (CTD) n'a pas été relevé dans la documentation : non analysé, et surtout pas « inconnu ».
        SymbolAccess cd = r.Accesses.Single(a => a.Path == "C.CD");
        Assert.Equal(Resolution.UnanalyzedType, cd.Resolution);
    }

    [Fact]
    public void Structure_fbd_timer_membres_documentes_pour_rtor_en_st()
    {
        CrossReferenceResult r = Xref(Tag("T", "FBD_TIMER"), "T.PRE := 500; T.TimerEnable := TRUE;");
        Assert.Contains(r.Accesses, a => a.Path == "T.PRE" && a.Kind == AccessKind.Write && a.DataType == "DINT" && a.Resolution == Resolution.Resolved);
        Assert.Contains(r.Accesses, a => a.Path == "T.TimerEnable" && a.Kind == AccessKind.Write && a.DataType == "BOOL" && a.Resolution == Resolution.Resolved);
    }

    [Fact]
    public void Noms_de_tags_insensibles_a_la_casse()
    {
        CrossReferenceResult r = Xref(Tag("StartCmd", "BOOL") + Tag("x", "BOOL"), "x := startcmd;");
        SymbolAccess read = r.Accesses.Single(a => a.Kind == AccessKind.Read);
        Assert.Equal(Resolution.Resolved, read.Resolution);
        Assert.Equal("BOOL", read.DataType);
    }
}

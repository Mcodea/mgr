using Mgr.Adapters.Logix;
using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

[Trait("Exigence", "EX-IR-01")]
[Trait("Exigence", "EX-IR-04")]
[Trait("Exigence", "R-08")]
public class IrBuilderTests
{
    private static ImportOutcome Imp(byte[] l5x) => new ImportService([new LogixL5xAdapter()]).Import(l5x, "t.L5X");
    private static IReadOnlyList<IrStmt> Body(ImportOutcome o) => o.Ir.Programs.Single().Routines.Single().Body!;

    [Fact]
    public void Typage_membres_UDT_BIT_alias_et_conversion_du_corpus()
    {
        var o = new ImportService([new LogixL5xAdapter()]).ImportFile(TestData.CorpusSt);
        var udt = o.Ir.Types.Single();
        var defaut = udt.Fields.Single(f => f.Name == "Defaut");
        Assert.Equal("BOOL", defaut.Type.Name);
        Assert.Equal(1, defaut.BitOf);
        Assert.Equal("ZZZZZZZZZZUDT_Pompe0", defaut.BitHost);

        var body = o.Ir.Programs.Single().Routines.Single().Body!;
        var ifStmt = body.OfType<IrIf>().Last();
        var cmp = Assert.IsType<IrBinary>(Assert.IsType<IrBinary>(ifStmt.Branches[0].Condition).Right);
        var alias = Assert.IsType<IrVarRef>(cmp.Left);
        Assert.Equal("Debit_P101", alias.Name);
        Assert.Equal("P101.Debit", alias.AliasFor);
        Assert.Equal("REAL", alias.Type.Name);
        Assert.Equal("Controller", alias.Declaration);

        var aoiBody = o.Ir.Aois.Single().Routines.Single().Body!;
        var assign = Assert.IsType<IrAssign>(Assert.Single(aoiBody));
        var mul = Assert.IsType<IrBinary>(assign.Value);
        Assert.Equal("REAL", mul.Type.Name);
        Assert.Equal("CONVERSION", Assert.IsType<IrCall>(mul.Left).CalleeKind);
        Assert.Equal("AOI:AOI_Echelle", Assert.IsType<IrVarRef>(mul.Right).Declaration);
    }

    [Fact]
    public void Reference_non_resolue_donne_INCONNU_et_routine_partielle()
    {
        var o = Imp(TestData.StProgram(TestData.Tag("a", "DINT"), "a := b + 1;"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-RES-01" && d.Message.Contains("« b »"));
        Assert.Equal("PARTIELLE", o.Ir.Programs.Single().Routines.Single().Status);
        Assert.Contains(o.Inventory.Entries, e => e.Name == "Program:P/R" && e.Status == "ANALYSE_PARTIELLE");
    }

    [Fact]
    public void Types_mixtes_non_convertis_implicitement()
    {
        var o = Imp(TestData.StProgram(TestData.Tag("i", "DINT") + TestData.Tag("r", "REAL"), "r := i + r;"));
        var add = Assert.IsType<IrBinary>(Assert.IsType<IrAssign>(Body(o)[0]).Value);
        Assert.True(add.Type.IsUnknown);
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-TYP-05");
    }

    [Fact]
    public void Litteral_entier_adopte_le_type_concret()
    {
        var o = Imp(TestData.StProgram(TestData.Tag("i", "INT"), "i := i * 2;"));
        Assert.Equal("INT", Assert.IsType<IrBinary>(Assert.IsType<IrAssign>(Body(o)[0]).Value).Type.Name);
        Assert.Empty(o.Ir.Diagnostics);
    }

    [Fact]
    public void Acces_bit_hors_plage_et_membre_absent_signales()
    {
        var o = Imp(TestData.StProgram(TestData.Tag("w", "INT") + TestData.Tag("t", "TIMER"), "w.16 := 1;", "w.15 := t.XX;"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-TYP-03");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-TYP-01" && d.Message.Contains("XX"));
        var ok = Assert.IsType<IrAssign>(Body(o)[1]);
        Assert.Equal("BOOL", ok.Target.Type.Name);
    }

    [Fact]
    public void Tableaux_indexes_et_nombre_d_indices_verifie()
    {
        var o = Imp(TestData.StProgram(TestData.Tag("tab", "REAL", "10") + TestData.Tag("m", "DINT", "3 4") + TestData.Tag("x", "REAL"),
            "x := tab[2];", "x := m[1];"));
        Assert.Equal("REAL", Assert.IsType<IrAssign>(Body(o)[0]).Value.Type.Name);
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-TYP-06");
    }

    [Fact]
    public void Fonction_inconnue_et_type_inconnu_signales()
    {
        var o = Imp(TestData.StProgram(TestData.Tag("z", "TYPE_ABSENT"), "FOO(z);"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-RES-02");
        Assert.True(o.Ir.Programs.Single().Variables.Single().Type.IsUnknown);
        Assert.Contains(o.Inventory.Instructions, i => i.Name == "FOO" && i.SemanticStatus == "INCONNU");
    }

    [Fact]
    public void Erreur_syntaxe_ST_devient_instruction_INCONNU_dans_IR()
    {
        var o = Imp(TestData.StProgram(TestData.Tag("a", "DINT"), "a := ;", "a := 1;"));
        Assert.IsType<IrUnknownStmt>(Body(o)[0]);
        Assert.IsType<IrAssign>(Body(o)[1]);
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-ST-01" && d.Src!.Line == 0);
    }

    [Fact]
    public void Portee_programme_masque_la_portee_controleur()
    {
        var bytes = TestData.L5x(
            "<Tags>" + TestData.Tag("v", "REAL") + "</Tags>" +
            "<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>" + TestData.Tag("v", "DINT") + "</Tags>" +
            "<Routines><Routine Name=\"R\" Type=\"ST\"><STContent><Line Number=\"0\"><![CDATA[v := 1;]]></Line></STContent></Routine></Routines></Program></Programs>");
        var a = Assert.IsType<IrAssign>(Body(Imp(bytes))[0]);
        var v = Assert.IsType<IrVarRef>(a.Target);
        Assert.Equal("DINT", v.Type.Name);
        Assert.Equal("Program:P", v.Declaration);
    }

    [Fact]
    public void Appel_AOI_avec_mauvais_nombre_d_arguments_signale()
    {
        var corpus = File.ReadAllText(TestData.CorpusSt).Replace("AOI_Echelle(Echelle_1, Capteur_Brut, P101.Debit);", "AOI_Echelle(Echelle_1, Capteur_Brut);");
        var o = Imp(System.Text.Encoding.UTF8.GetBytes(corpus));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-AOI-01");
    }

    [Theory]
    [InlineData("SINT", "s := 127;", true)]
    [InlineData("SINT", "s := 128;", false)]
    [InlineData("SINT", "s := -128;", true)]
    [InlineData("SINT", "s := -129;", false)]
    [InlineData("USINT", "s := 16#FF;", true)]
    [InlineData("USINT", "s := 16#100;", false)]
    [InlineData("DINT", "s := 2#1010_1010;", true)]
    [InlineData("REAL", "s := 1;", false)]      // entier jamais promu implicitement en réel
    [InlineData("REAL", "s := 1.0;", true)]
    [InlineData("REAL", "s := 1.0e39;", false)] // hors plage de REAL (simple précision)
    [InlineData("LREAL", "s := 1.0e39;", true)]
    [InlineData("BOOL", "s := 1;", false)]      // entier → BOOL : conversion non spécifiée
    [InlineData("BOOL", "s := TRUE;", true)]
    [InlineData("DINT", "s := s + 1;", true)]
    [InlineData("INT", "s := s + 40000;", false)]
    public void Typage_strict_des_litteraux(string type, string line, bool clean)
    {
        var o = Imp(TestData.StProgram(TestData.Tag("s", type), line));
        Assert.Equal(clean, o.Ir.Diagnostics.Count == 0);
        Assert.Equal(clean ? "ANALYSEE" : "PARTIELLE", o.Ir.Programs.Single().Routines.Single().Status);
    }

    [Fact]
    public void Alias_resolu_dans_sa_portee_de_declaration_et_cycle_detecte()
    {
        var bytes = TestData.L5x(
            "<Tags>" + TestData.Tag("Cible", "REAL") +
            "<Tag Name=\"A\" TagType=\"Alias\" AliasFor=\"Cible\"/>" +
            "<Tag Name=\"C1\" TagType=\"Alias\" AliasFor=\"C2\"/><Tag Name=\"C2\" TagType=\"Alias\" AliasFor=\"C1\"/></Tags>" +
            "<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>" + TestData.Tag("Cible", "DINT") + TestData.Tag("r", "REAL") + "</Tags>" +
            "<Routines><Routine Name=\"R\" Type=\"ST\"><STContent><Line Number=\"0\"><![CDATA[r := A;]]></Line><Line Number=\"1\"><![CDATA[r := C1;]]></Line></STContent></Routine></Routines></Program></Programs>");
        var o = Imp(bytes);
        // « A » est déclaré au niveau contrôleur : sa cible est le « Cible » REAL du contrôleur, pas le DINT du programme.
        Assert.Equal("REAL", Assert.IsType<IrAssign>(Body(o)[0]).Value.Type.Name);
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-ALI-01");
        Assert.True(Assert.IsType<IrAssign>(Body(o)[1]).Value.Type.IsUnknown);
    }

    [Fact]
    public void Numeros_de_ligne_ST_incoherents_signales()
    {
        var bytes = TestData.L5x("<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Routines><Routine Name=\"R\" Type=\"ST\"><STContent>" +
            "<Line Number=\"1\"><![CDATA[;]]></Line><Line Number=\"0\"><![CDATA[;]]></Line><Line Number=\"x\"><![CDATA[;]]></Line></STContent></Routine></Routines></Program></Programs>");
        var o = Imp(bytes);
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-ST-02");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-ST-03");
        Assert.Equal("PARTIELLE", o.Ir.Programs.Single().Routines.Single().Status);
    }

    [Fact]
    public void Routine_principale_absente_signalee()
    {
        var bytes = TestData.L5x("<Programs><Program Name=\"P\" MainRoutineName=\"Absente\"/></Programs>");
        Assert.Contains(Imp(bytes).Ir.Diagnostics, d => d.Code == "IR-PRG-01");
    }
}

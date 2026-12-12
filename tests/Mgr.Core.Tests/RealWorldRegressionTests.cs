using Mgr.Adapters.Logix;
using Mgr.Core.Import;

namespace Mgr.Core.Tests;

/// <summary>
/// Régressions issues d'un import de fichiers L5X RÉELS (bibliothèque publique sous licence MIT, non copiée dans ce dépôt).
/// Les cas ci-dessous sont des REPRODUCTIONS MINIMALES FICTIVES de constructions observées dans ces exports ; aucun contenu réel n'est reproduit.
/// </summary>
[Trait("Exigence", "EX-IMP-01")]
[Trait("Exigence", "EX-IR-01")]
public class RealWorldRegressionTests
{
    private static ImportOutcome Imp(byte[] b) => new ImportService([new LogixL5xAdapter()]).Import(b, "t.L5X");

    private const string Udt =
        "<DataTypes><DataType Name=\"U_Obj\" Family=\"NoFamily\" Class=\"User\"><Members>" +
        "<Member Name=\"Data\" DataType=\"SINT\" Dimension=\"8\" Radix=\"Decimal\" Hidden=\"false\" ExternalAccess=\"Read/Write\"/>" +
        "<Member Name=\"Un\" DataType=\"SINT\" Dimension=\"0\" Radix=\"Decimal\" Hidden=\"false\" ExternalAccess=\"Read/Write\"/>" +
        "</Members></DataType></DataTypes>";

    private static byte[] WithUdt(string line)
    {
        var lines = $"<Line Number=\"0\"><![CDATA[{line}]]></Line>";
        return TestData.L5x(Udt +
            "<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>" + TestData.Tag("o", "U_Obj") + TestData.Tag("b", "SINT") +
            "</Tags><Routines><Routine Name=\"R\" Type=\"ST\"><STContent>" + lines + "</STContent></Routine></Routines></Program></Programs>");
    }

    [Fact]
    public void Membre_d_UDT_avec_Dimension_est_un_tableau_et_s_indexe_sans_erreur()
    {
        var o = Imp(WithUdt("b := o.Data[3];"));
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Severity == "ERREUR");
        Assert.Equal("ANALYSEE", o.Ir.Programs[0].Routines[0].Status);
    }

    [Fact]
    public void Membre_d_UDT_tableau_reste_controle_nombre_d_indices_et_membre_scalaire_non_indexable()
    {
        Assert.Contains(Imp(WithUdt("b := o.Data[1,2];")).Ir.Diagnostics, d => d.Code == "IR-TYP-06");
        Assert.Contains(Imp(WithUdt("b := o.Un[1];")).Ir.Diagnostics, d => d.Code == "IR-TYP-06");
        // Le membre tableau utilisé sans indice dans une affectation scalaire n'est pas accepté silencieusement.
        Assert.Contains(Imp(WithUdt("b := o.Data;")).Ir.Diagnostics, d => d.Code == "IR-TYP-09" && d.Severity == "ERREUR");
    }

    private static byte[] WithAoi(string line, string aliasTarget = "Inp.1")
    {
        const string aoi =
            "<AddOnInstructionDefinitions><AddOnInstructionDefinition Name=\"A1\" Revision=\"1.0\"><Parameters>" +
            "<Parameter Name=\"Inp\" TagType=\"Base\" DataType=\"DINT\" Usage=\"Input\" Required=\"false\" Visible=\"true\"/>" +
            "<Parameter Name=\"Inp_Bit\" TagType=\"Alias\" Usage=\"Input\" AliasFor=\"@T@\" Required=\"false\" Visible=\"false\"/>" +
            "</Parameters><LocalTags/><Routines><Routine Name=\"Logic\" Type=\"ST\"><STContent><Line Number=\"0\"><![CDATA[]]></Line></STContent></Routine></Routines>" +
            "</AddOnInstructionDefinition></AddOnInstructionDefinitions>";
        return TestData.L5x(aoi.Replace("@T@", aliasTarget) +
            "<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>" + TestData.Tag("i", "A1") + TestData.Tag("f", "BOOL") +
            "</Tags><Routines><Routine Name=\"R\" Type=\"ST\"><STContent><Line Number=\"0\"><![CDATA[" + line + "]]></Line></STContent></Routine></Routines></Program></Programs>");
    }

    [Fact]
    public void Parametre_AOI_alias_sans_DataType_prend_le_type_de_sa_cible()
    {
        var o = Imp(WithAoi("f := i.Inp_Bit;"));
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Severity == "ERREUR");
        // Le type dérivé est vraiment BOOL : lu dans un contexte numérique il ne passe pas inaperçu.
        Assert.Contains(o.Ir.Programs[0].Routines[0].Body!.OfType<Mgr.Core.Ir.IrAssign>(), a => a.Value.Type.Name == "BOOL");
    }

    [Fact]
    public void Parametre_AOI_alias_vers_cible_inexistante_reste_signale()
    {
        var o = Imp(WithAoi("f := i.Inp_Bit;", "Absent.1"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Severity == "ERREUR");
        Assert.NotEqual("ANALYSEE", o.Ir.Programs[0].Routines[0].Status);
    }

    [Fact]
    public void Membre_vraiment_absent_d_une_AOI_reste_une_erreur()
    {
        Assert.Contains(Imp(WithAoi("f := i.Inexistant;")).Ir.Diagnostics, d => d.Code == "IR-TYP-01");
    }
}

[Trait("Exigence", "EX-IMP-01")]
[Trait("Exigence", "EX-IR-01")]
public class RealWorldFbdRegressionTests
{
    private static ImportOutcome Imp(string sheet) => new ImportService([new LogixL5xAdapter()]).Import(
        TestData.L5x("<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>" + TestData.Tag("a", "BOOL") + TestData.Tag("b", "BOOL") + TestData.Tag("c", "BOOL") +
        "</Tags><Routines><Routine Name=\"R\" Type=\"FBD\"><FBDContent><Sheet Number=\"1\">" + sheet + "</Sheet></FBDContent></Routine></Routines></Program></Programs>"), "t.L5X");

    // Élément <Function Type="…" ID="…"/> avec fils ToParam, tel qu'observé dans des exports réels (types ici FICTIFS).
    private const string WithFunction =
        "<IRef ID=\"0\" X=\"1\" Y=\"1\" Operand=\"a\"/><IRef ID=\"1\" X=\"1\" Y=\"2\" Operand=\"b\"/><ORef ID=\"3\" X=\"9\" Y=\"1\" Operand=\"c\"/>" +
        "<Function Type=\"FONC_FICTIVE\" ID=\"2\" X=\"5\" Y=\"1\"/>" +
        "<Wire FromID=\"0\" ToID=\"2\" ToParam=\"In1\"/><Wire FromID=\"1\" ToID=\"2\" ToParam=\"In2\"/><Wire FromID=\"2\" ToID=\"3\"/>";

    [Fact]
    public void Element_Function_est_lu_comme_noeud_les_fils_ne_pointent_plus_dans_le_vide()
    {
        var o = Imp(WithFunction);
        var sheet = o.Ir.Programs[0].Routines[0].Sheets!.Single();
        Assert.Contains(sheet.Nodes, n => n.Kind == "FONCTION" && n.Id == "2" && n.BlockType == "FONC_FICTIVE");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code == "IR-FBD-05" || d.Code == "IR-FBD-06");
        Assert.Equal(3, sheet.Wires.Count);
        // Sa sémantique est inconnue : erreur explicite, routine jamais ANALYSEE, et l'élément n'est pas dans l'inventaire INCONNU brut.
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-FBD-02" && d.Severity == "ERREUR" && d.Message.Contains("FONC_FICTIVE"));
        Assert.Equal("PARTIELLE", o.Ir.Programs[0].Routines[0].Status);
        Assert.DoesNotContain(o.Inventory.Entries, e => e.Kind == "Function" && e.Status == "INCONNU");
        // L'accès aux variables reste certain pour les références, la fonction est « non spécifiée ».
        Assert.Contains(o.Accesses!.Unspecified, u => u.Element == "FBD:FONCTION:FONC_FICTIVE");
        Assert.Equal(1, o.Accesses.Facts.Count(f => f.Variable == "Program:P/a" && f.Access == "LECTURE"));
    }

    [Fact]
    public void Fil_vers_un_identifiant_inexistant_reste_une_erreur()
    {
        var o = Imp(WithFunction.Replace("ToID=\"3\"", "ToID=\"99\""));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-FBD-05" && d.Message.Contains("99"));
    }
}

[Trait("Exigence", "EX-IMP-01")]
[Trait("Exigence", "EX-IR-01")]
public class ColonTagTests
{
    private static Mgr.Core.Import.ImportOutcome St(params string[] lines) =>
        new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]).Import(
            TestData.StProgram(TestData.Tag("x", "DINT") + TestData.Tag("b", "BOOL"), lines), "t.L5X");

    [Fact]
    public void Tag_de_module_et_bit_d_etat_sont_lus_comme_references_non_resolues_pas_comme_erreur_de_syntaxe()
    {
        var o = St("b := Mod1:I.Data.0;", "b := Rack:4:I.3;", "b := S:FS;");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code == "IR-ST-01");
        Assert.Equal(3, o.Ir.Diagnostics.Count(d => d.Code == "IR-RES-04" && d.Severity == "ERREUR"));
        Assert.Equal("PARTIELLE", o.Ir.Programs[0].Routines[0].Status);
        Assert.Equal(3, o.Accesses!.UnresolvedReferences);
    }

    [Fact]
    public void Affectation_et_etiquette_ne_sont_pas_confondues_avec_une_adresse_a_deux_points()
    {
        var o = St("x:=1;", "x := 2;", "CASE x OF", "1: b := TRUE;", "END_CASE;");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code is "IR-ST-01" or "IR-RES-04");
        // Un suffixe qui n'est pas I/O/C n'est pas une adresse de module : reste une erreur, jamais acceptée.
        Assert.Contains(St("b := Mod1:Z;").Ir.Diagnostics, d => d.Code == "IR-ST-01");
    }

    [Fact]
    public void Un_tag_de_module_declare_dans_le_projet_est_resolu_normalement()
    {
        var o = new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]).Import(
            TestData.L5x("<Tags>" + TestData.Tag("Mod1:I", "DINT") + "</Tags><Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>" + TestData.Tag("x", "DINT") +
                "</Tags><Routines><Routine Name=\"R\" Type=\"ST\"><STContent><Line Number=\"0\"><![CDATA[x := Mod1:I;]]></Line></STContent></Routine></Routines></Program></Programs>"), "t.L5X");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Severity == "ERREUR");
    }
}

/// <summary>Contrôle de non-perte, indépendant du parseur : instructions de l'IR == « ; » du source (hors commentaires/chaînes).</summary>
[Trait("Exigence", "EX-IR-01")]
[Trait("Exigence", "EX-IMP-01")]
public class StatementCountInvariantTests
{
    private static string Strip(string t)
    {
        var o = new System.Text.StringBuilder(); int i = 0;
        while (i < t.Length)
        {
            if (t.AsSpan(i).StartsWith("//")) { while (i < t.Length && t[i] != '\n') i++; }
            else if (t.AsSpan(i).StartsWith("(*")) { var j = t.IndexOf("*)", i + 2, StringComparison.Ordinal); i = j < 0 ? t.Length : j + 2; }
            else if (t.AsSpan(i).StartsWith("/*")) { var j = t.IndexOf("*/", i + 2, StringComparison.Ordinal); i = j < 0 ? t.Length : j + 2; }
            else if (t[i] is '\'' or '"') { var q = t[i++]; while (i < t.Length && t[i] != q) { if (t[i] == '$') i++; i++; } i++; }
            else o.Append(t[i++]);
        }
        return o.ToString();
    }

    private static int Count(IEnumerable<Mgr.Core.Ir.IrStmt>? s) => s is null ? 0 : s.Sum(x => 1 + x switch
    {
        Mgr.Core.Ir.IrIf i => i.Branches.Sum(b => Count(b.Body)) + Count(i.Else),
        Mgr.Core.Ir.IrCase c => c.Branches.Sum(b => Count(b.Body)) + Count(c.Else),
        Mgr.Core.Ir.IrFor f => Count(f.Body),
        Mgr.Core.Ir.IrWhile w => Count(w.Body),
        Mgr.Core.Ir.IrRepeat r => Count(r.Body),
        _ => 0,
    });

    [Fact]
    public void Corpus_ST_aucune_instruction_perdue_ni_inventee()
    {
        var path = TestData.CorpusSt;
        var o = new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]).ImportFile(path);
        var doc = System.Xml.Linq.XDocument.Load(path);
        var sources = doc.Descendants("Routine").Where(r => (string?)r.Attribute("Type") == "ST")
            .ToDictionary(r => (string)r.Attribute("Name")! + "@" + (string)(r.Ancestors().First(a => a.Name == "Program" || a.Name == "AddOnInstructionDefinition").Attribute("Name")!));
        int checkedCount = 0;
        foreach (var r in o.Ir.Programs.SelectMany(p => p.Routines.Select(x => (Owner: p.Name, R: x)))
                     .Concat(o.Ir.Aois.SelectMany(a => a.Routines.Select(x => (Owner: a.Name, R: x)))))
        {
            if (r.R.Language != "ST" || r.R.Body is null) continue;
            var text = string.Join("\n", sources[r.R.Name + "@" + r.Owner].Descendants("Line").Select(l => l.Value));
            var semis = Strip(text).Count(c => c == ';');
            Assert.Equal(semis, Count(r.R.Body));
            checkedCount++;
        }
        Assert.True(checkedCount > 0 && checkedCount == sources.Count, $"toutes les routines ST du source doivent être contrôlées ({checkedCount} sur {sources.Count})");
    }
}

[Trait("Exigence", "EX-IMP-01")]
[Trait("Exigence", "EX-IR-01")]
public class DynamicBitAndUnknownCallTests
{
    private static Mgr.Core.Import.ImportOutcome St(string tags, params string[] lines) =>
        new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]).Import(TestData.StProgram(tags, lines), "t.L5X");

    private static string Tags => TestData.Tag("w", "DINT") + TestData.Tag("i", "DINT") + TestData.Tag("b", "BOOL") + TestData.Tag("r", "REAL");

    [Fact]
    public void Acces_dynamique_a_un_bit_est_lu_en_lecture_et_en_ecriture()
    {
        var o = St(Tags, "b := w.[i];", "w.[i] := b;", "IF w.[i + 1] THEN", "b := TRUE;", "END_IF;");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Severity == "ERREUR");
        Assert.Equal("ANALYSEE", o.Ir.Programs[0].Routines[0].Status);
        var a = o.Accesses!;
        Assert.Equal(1, a.Facts.Count(f => f.Variable == "Program:P/w" && f.Access == "ECRITURE" && f.Path == "w.[*]"));
        Assert.True(a.Facts.Count(f => f.Variable == "Program:P/i" && f.Access == "LECTURE") >= 3);   // l'indice est une lecture, partout
    }

    [Fact]
    public void Acces_dynamique_controle_le_type_de_la_cible_et_celui_de_l_indice()
    {
        Assert.Contains(St(Tags, "b := r.[i];").Ir.Diagnostics, d => d.Code == "IR-TYP-03" && d.Severity == "ERREUR");   // REAL : pas de bits
        Assert.Contains(St(Tags, "b := w.[r];").Ir.Diagnostics, d => d.Code == "IR-TYP-03" && d.Severity == "ERREUR");   // indice REAL
    }

    [Fact]
    public void Arguments_d_un_appel_inconnu_ne_produisent_pas_de_fausses_erreurs_de_reference()
    {
        var o = St(Tags, "FONCTION_INCONNUE(MotCle, AutreMot, w);");
        Assert.Single(o.Ir.Diagnostics, d => d.Code == "IR-RES-02");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code is "IR-RES-01" or "IR-RES-04");
        Assert.Equal("PARTIELLE", o.Ir.Programs[0].Routines[0].Status);
        // En revanche, une référence non résolue hors appel inconnu reste une erreur.
        Assert.Contains(St(Tags, "b := MotCle;").Ir.Diagnostics, d => d.Code == "IR-RES-01");
        // Et dans un appel connu (conversion), elle reste une erreur aussi.
        Assert.Contains(St(Tags, "r := DINT_TO_REAL(MotCle);").Ir.Diagnostics, d => d.Code == "IR-RES-01");
    }

    [Fact]
    public void Operandes_d_une_instruction_RLL_inconnue_ne_produisent_pas_de_fausses_erreurs_de_reference()
    {
        static Mgr.Core.Import.ImportOutcome Rll(string rung) => new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]).Import(
            TestData.L5x("<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>" + TestData.Tag("b", "BOOL") +
                "</Tags><Routines><Routine Name=\"R\" Type=\"RLL\"><RLLContent><Rung Number=\"0\" Type=\"N\"><Text><![CDATA[" + rung + "]]></Text></Rung></RLLContent></Routine></Routines></Program></Programs>"), "t.L5X");
        var o = Rll("XIC(b)INSTR_INCONNUE(MotCle,AutreMot);");
        Assert.Single(o.Ir.Diagnostics, d => d.Code == "IR-RLL-02");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code is "IR-RES-01" or "IR-RES-04");
        Assert.NotEqual("ANALYSEE", o.Ir.Programs[0].Routines[0].Status);
        // Instruction connue : une référence non résolue reste une erreur.
        Assert.Contains(Rll("XIC(MotCle)OTE(b);").Ir.Diagnostics, d => d.Code == "IR-RES-01");
    }
}


[Trait("Exigence", "EX-IMP-01")]
[Trait("Exigence", "EX-IR-01")]
public class OmittedArgsAndQualifiedPathTests
{
    private static Mgr.Core.Import.ImportOutcome St(params string[] lines) =>
        new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]).Import(
            TestData.StProgram(TestData.Tag("x", "DINT") + TestData.Tag("y", "DINT") + TestData.Tag("r", "REAL"), lines), "t.L5X");

    private static Mgr.Core.Ir.IrCall CallOf(Mgr.Core.Import.ImportOutcome o) =>
        ((Mgr.Core.Ir.IrCallStmt)o.Ir.Programs[0].Routines[0].Body![0]).Call;

    [Theory]
    [InlineData("F(x, , y);", "ANY,OMIS,ANY")]
    [InlineData("F(, x);", "OMIS,ANY")]
    [InlineData("F(x, );", "ANY,OMIS")]
    [InlineData("F(x, , );", "ANY,OMIS,OMIS")]
    [InlineData("F();", "")]
    public void Arguments_omis_sont_conserves_en_position_et_en_nombre(string line, string shape)
    {
        var o = St(line);
        var got = string.Join(",", CallOf(o).Args.Select(a => a is Mgr.Core.Ir.IrOmitted ? "OMIS" : "ANY"));
        Assert.Equal(shape, got);
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code == "IR-ST-01");   // plus d'erreur de syntaxe
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-RES-02");        // l'appel inconnu reste signalé
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code == "IR-ST-04");   // pas de double signalement pour un appelé inconnu
    }

    [Fact]
    public void Argument_omis_vers_un_appele_connu_est_une_erreur_explicite()
    {
        var o = St("r := DINT_TO_REAL();".Replace("()", "(,)"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-ST-04" && d.Severity == "ERREUR");
        Assert.NotEqual("ANALYSEE", o.Ir.Programs[0].Routines[0].Status);
    }

    [Fact]
    public void Chemin_prefixe_par_antislash_est_lu_non_interprete_et_signale()
    {
        var o = St("x := \\Prog_A.Tag_B[1];");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code is "IR-ST-01");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-RES-05" && d.Severity == "ERREUR" && d.Message.Contains("\\Prog_A"));
        Assert.Equal("PARTIELLE", o.Ir.Programs[0].Routines[0].Status);
        // Un antislash seul ou suivi d'un chiffre n'est pas un chemin : erreur lexicale conservée.
        Assert.Contains(St("x := \\1;").Ir.Diagnostics, d => d.Code == "IR-ST-01");
    }
}

public class RegionDirectiveTests
{
    private static Mgr.Core.Import.ImportOutcome St(params string[] lines) =>
        new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]).Import(
            TestData.StProgram(TestData.Tag("x", "DINT"), lines), "t.L5X");

    [Fact]
    public void Region_et_endregion_en_debut_de_ligne_sont_des_marqueurs_de_repli_sans_effet()
    {
        var o = St("#region Init", "x := 1;", "  #ENDREGION", "x := 2;");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code is "IR-ST-01");
        Assert.Equal("ANALYSEE", o.Ir.Programs[0].Routines[0].Status);
    }

    [Fact]
    public void Dieze_ailleurs_qu_en_directive_de_repli_reste_une_erreur()
    {
        Assert.Contains(St("x := 1; #region").Ir.Diagnostics, d => d.Code == "IR-ST-01");
        Assert.Contains(St("#regions", "x := 1;").Ir.Diagnostics, d => d.Code == "IR-ST-01");
        Assert.Contains(St("#pragma", "x := 1;").Ir.Diagnostics, d => d.Code == "IR-ST-01");
    }
}

/// <summary>Catalogue d'instructions documenté par Rockwell 1756-RM014 (tables Neutral Text Format, ladder p. 211-222, ST p. 291-300).</summary>
public class CatalogueRm014Tests
{
    private static Mgr.Core.Import.ImportOutcome Rll(string rung) => new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]).Import(
        TestData.L5x("<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>" + TestData.Tag("a", "DINT") + TestData.Tag("b", "DINT") + TestData.Tag("c", "DINT") + TestData.Tag("d", "DINT") +
            "</Tags><Routines><Routine Name=\"R\" Type=\"RLL\"><RLLContent><Rung Number=\"0\" Type=\"N\"><Text><![CDATA[" + rung + "]]></Text></Rung></RLLContent></Routine></Routines></Program></Programs>"), "t.L5X");

    private static Mgr.Core.Import.ImportOutcome St(params string[] lines) => new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]).Import(
        TestData.StProgram(TestData.Tag("a", "DINT") + TestData.Tag("b", "DINT") + TestData.Tag("c", "DINT") + TestData.Tag("d", "DINT"), lines), "t.L5X");

    [Fact]
    public void Instruction_ladder_documentee_est_connue_avec_arite_verifiee()
    {
        Assert.DoesNotContain(Rll("MSO(a,b);").Ir.Diagnostics, d => d.Code is "IR-RLL-02" or "IR-RLL-03");
        Assert.Contains(Rll("MSO(a);").Ir.Diagnostics, d => d.Code == "IR-RLL-03" && d.Severity == "AVERTISSEMENT" && d.Message.Contains("RM014"));
        Assert.Contains(Rll("ZZZ(a);").Ir.Diagnostics, d => d.Code == "IR-RLL-02");   // absent du manuel : toujours inconnu
    }

    [Fact]
    public void Instruction_ST_documentee_est_connue_avec_arite_verifiee_et_type_de_retour_non_suppose()
    {
        Assert.DoesNotContain(St("GSV(a,b,c,d);").Ir.Diagnostics, d => d.Code is "IR-RES-02" or "IR-ST-05");
        Assert.Contains(St("GSV(a,b);").Ir.Diagnostics, d => d.Code == "IR-ST-05" && d.Severity == "AVERTISSEMENT" && d.Message.Contains("RM014"));
        Assert.Contains(St("ZZZ(a);").Ir.Diagnostics, d => d.Code == "IR-RES-02");
        // Un opérateur ST (ADD : « dest := a + b ») n'est pas un appel : ADD(...) reste inconnu en ST.
        Assert.Contains(St("a := ADD(b, c);").Ir.Diagnostics, d => d.Code == "IR-RES-02");
    }

    [Fact]
    public void Le_catalogue_cure_est_coherent_avec_le_manuel_pour_les_instructions_a_arite_fixe()
    {
        var cat = Mgr.Adapters.Logix.Catalog.TypeCatalog.Logix;
        Assert.True(cat.DocRll.Count > 150 && cat.DocSt.Count > 100);
        foreach (var (name, info) in cat.RllInstructions)
        {
            if (name is "JSR" or "SBR" or "RET") continue;
            Assert.True(cat.DocRll.TryGetValue(name, out var d), $"{name} absent des tables RM014");
            Assert.Equal(d!.Operands, info.MinArity);
            Assert.Equal(d.Operands, info.MaxArity);
        }
    }
}

public class CatalogueBlocsFbdRm014Tests
{
    [Fact]
    public void Blocs_FBD_documentes_par_le_manuel_sont_connus_et_un_bloc_absent_du_manuel_reste_inconnu()
    {
        var cat = Mgr.Adapters.Logix.Catalog.TypeCatalog.Logix;
        Assert.True(cat.DocFbd.Count >= 80);
        Assert.Contains("PIDE", cat.DocFbd.Keys);
        Assert.Contains("RTOR", cat.DocFbd.Keys);                 // coquille du manuel (guillemet manquant) : le nom est retenu, les broches sont illisibles
        Assert.Null(cat.DocFbd["RTOR"].DefaultPins);
        string Imp(string type) => string.Join(",", new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]).Import(
            TestData.L5x("<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Routines><Routine Name=\"R\" Type=\"FBD\"><FBDContent><Sheet Number=\"0\"><Block Type=\"" + type + "\" ID=\"0\"/></Sheet></FBDContent></Routine></Routines></Program></Programs>"), "t.L5X")
            .Ir.Diagnostics.Where(d => d.Code == "IR-FBD-02").Select(d => d.Code));
        Assert.Equal("", Imp("PIDE"));
        Assert.Equal("", Imp("SNEG"));
        Assert.Equal("IR-FBD-02", Imp("ZZZ"));
    }
}

public class RenommagesV36Tests
{
    private static readonly (string Old, string New)[] Pairs =
    [
        ("ACS", "ACOS"), ("ASN", "ASIN"), ("ATN", "ATAN"), ("TOD", "TO_BCD"), ("FRD", "BCD_TO"), ("EQU", "EQ"), ("GRT", "GT"), ("GEQ", "GE"),
        ("LEQ", "LE"), ("LES", "LT"), ("LIM", "LIMIT"), ("MOV", "MOVE"), ("NEQ", "NE"), ("SQR", "SQRT"), ("TRN", "TRUNC"), ("XPY", "EXPT"),
    ];

    private static Mgr.Core.Import.ImportOutcome Rll(string rung, string revision = "36.00")
    {
        var bytes = TestData.L5x("<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>" + TestData.Tag("a", "DINT") + TestData.Tag("b", "DINT") +
            "</Tags><Routines><Routine Name=\"R\" Type=\"RLL\"><RLLContent><Rung Number=\"0\" Type=\"N\"><Text><![CDATA[" + rung + "]]></Text></Rung></RLLContent></Routine></Routines></Program></Programs>");
        var text = System.Text.Encoding.UTF8.GetString(bytes).Replace("SoftwareRevision=\"33.00\"", $"SoftwareRevision=\"{revision}\"");
        return new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]).Import(System.Text.Encoding.UTF8.GetBytes(text), "t.L5X");
    }

    [Fact]
    public void Les_16_paires_documentees_sont_au_catalogue_et_leurs_anciens_noms_sont_documentes_par_RM014()
    {
        var cat = Mgr.Adapters.Logix.Catalog.TypeCatalog.Logix;
        Assert.Equal(16, cat.RenamedOldToNew.Count);
        Assert.Equal(36, cat.RenameVersion);
        foreach (var (o, n) in Pairs)
        {
            Assert.Equal(n, cat.RenamedOldToNew[o]);
            Assert.Equal(o, cat.RllRenamedV36[n]);
            Assert.True(cat.DocRll.ContainsKey(o) || cat.RllInstructions.ContainsKey(o), $"{o} : ancien nom absent des tables RM014");
        }
    }

    [Fact]
    public void Anciens_et_nouveaux_mnemoniques_sont_reconnus_avec_la_meme_arite_et_gardent_leur_nom_d_origine()
    {
        var cat = Mgr.Adapters.Logix.Catalog.TypeCatalog.Logix;
        foreach (var (o, n) in Pairs)
        {
            int arity = cat.RllInstructions.TryGetValue(o, out var ci) ? ci.MinArity : cat.DocRll[o].Operands!.Value;
            var args = string.Join(",", Enumerable.Repeat("a", arity));
            foreach (var (name, rev) in new[] { (o, "35.00"), (n, "36.00") })
            {
                var ir = Rll($"{name}({args});", rev).Ir;
                Assert.DoesNotContain(ir.Diagnostics, d => d.Code is "IR-RLL-02" or "IR-RLL-03" or "IR-RLL-10");
                var instr = ir.Programs[0].Routines[0].Rungs![0].Elements!.OfType<Mgr.Core.Ir.IrRllInstr>().Single();
                Assert.Equal(name, instr.Name);                                   // mnémonique d'origine préservé
            }
            Assert.Contains(Rll($"{n}();").Ir.Diagnostics, d => d.Code == "IR-RLL-03" || arity == 0);   // arité de l'ancien nom appliquée au nouveau
            Assert.Equal(cat.SemanticIdentity(o), cat.SemanticIdentity(n));       // identité interne commune (hypothèse, non vérifiée sémantiquement)
        }
    }

    [Fact]
    public void Incoherence_mnemonique_version_signalee_en_avertissement_sans_rejet()
    {
        var recent = Rll("MOVE(a,b);", "33.00").Ir.Diagnostics;
        Assert.Contains(recent, d => d.Code == "IR-RLL-10" && d.Severity == "AVERTISSEMENT");
        var ancien = Rll("MOV(a,b);", "37.00").Ir.Diagnostics;
        Assert.Contains(ancien, d => d.Code == "IR-RLL-10" && d.Severity == "AVERTISSEMENT" && d.Message.Contains("MOVE"));
        Assert.DoesNotContain(Rll("MOVE(a,b);", "36.00").Ir.Diagnostics, d => d.Code == "IR-RLL-10");
        Assert.DoesNotContain(Rll("MOV(a,b);", "35.00").Ir.Diagnostics, d => d.Code == "IR-RLL-10");
        Assert.DoesNotContain(Rll("MOVE(a,b);", "inconnue").Ir.Diagnostics, d => d.Code == "IR-RLL-10");   // version illisible : rien de supposé
        Assert.DoesNotContain(recent, d => d.Code == "IR-RLL-02");
    }

    [Fact]
    public void Un_nom_hors_table_reste_inconnu_et_aucune_equivalence_semantique_n_est_affirmee()
    {
        Assert.Contains(Rll("GREATER(a,b);").Ir.Diagnostics, d => d.Code == "IR-RLL-02");
        var cat = Mgr.Adapters.Logix.Catalog.TypeCatalog.Logix;
        Assert.DoesNotContain("MOVE", cat.RllInstructions.Keys);              // pas copié comme entrée curée : alias seulement
        Assert.Equal("ZZZ", cat.SemanticIdentity("zzz"));
    }
}

public class RenommagesV36FbdTests
{
    private static Mgr.Core.Ir.IrFbdNode Block(string type, string revision)
    {
        var bytes = TestData.L5x("<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Routines><Routine Name=\"R\" Type=\"FBD\"><FBDContent><Sheet Number=\"0\"><Block Type=\"" + type + "\" ID=\"0\"/></Sheet></FBDContent></Routine></Routines></Program></Programs>");
        var text = System.Text.Encoding.UTF8.GetString(bytes).Replace("SoftwareRevision=\"33.00\"", $"SoftwareRevision=\"{revision}\"");
        var o = new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]).Import(System.Text.Encoding.UTF8.GetBytes(text), "t.L5X");
        BlockDiags = o.Ir.Diagnostics.Select(d => d.Code).ToArray();
        return o.Ir.Programs[0].Routines[0].Sheets![0].Nodes[0];
    }
    private static string[] BlockDiags = [];

    [Fact]
    public void Nouveau_nom_de_bloc_FBD_connu_par_analogie_avec_version_controlee_et_nom_d_origine_conserve()
    {
        var n = Block("LIMIT", "36.00");
        Assert.Equal("LIMIT", n.BlockType);
        Assert.Equal("INSTRUCTION", n.BlockKind);
        Assert.DoesNotContain("IR-FBD-02", BlockDiags);
        Assert.DoesNotContain("IR-FBD-12", BlockDiags);
        Block("LIMIT", "33.00");
        Assert.Contains("IR-FBD-12", BlockDiags);
        Block("ZZZ", "36.00");
        Assert.Contains("IR-FBD-02", BlockDiags);
    }
}

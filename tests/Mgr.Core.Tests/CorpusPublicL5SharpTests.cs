using Mgr.Adapters.Logix;
using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

/// <summary>
/// Non-régression issue de la confrontation avec deux exports publics (SFC et FBD, licence MIT, voir docs/REFERENCES_RM014.md).
/// Les fixtures ci-dessous sont ÉCRITES À LA MAIN d'après les structures observées ; aucun fichier tiers n'est copié.
/// Reconnaissance syntaxique uniquement : aucune sémantique d'exécution ni qualification fonctionnelle n'est affirmée.
/// </summary>
[Trait("Exigence", "R-08")]
[Trait("Exigence", "EX-IR-04")]
public class CorpusPublicL5SharpTests
{
    private static ImportOutcome Imp(byte[] l5x) => new ImportService([new LogixL5xAdapter()]).Import(l5x, "t.L5X");
    private static byte[] Prog(string tags, string routine) => TestData.L5x(
        $"<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>{tags}</Tags><Routines>{routine}</Routines></Program></Programs>");
    private static string[] Codes(ImportOutcome o) => o.Ir.Diagnostics.Select(d => d.Code).ToArray();
    private const string Tags = "<Tag Name=\"A\" TagType=\"Base\" DataType=\"BOOL\"/><Tag Name=\"B\" TagType=\"Base\" DataType=\"BOOL\"/><Tag Name=\"RA\" TagType=\"Base\" DataType=\"REAL\" Dimensions=\"4\"/>";

    private static ImportOutcome Sfc(string cond) => Imp(Prog(Tags,
        "<Routine Name=\"R\" Type=\"SFC\"><SFCContent><Step ID=\"0\" InitialStep=\"true\"/><Transition ID=\"1\"><Condition><STContent>" + cond + "</STContent></Condition></Transition><DirectedLink FromID=\"0\" ToID=\"1\" Show=\"true\"/></SFCContent></Routine>"));

    private static ImportOutcome Fbd(string sheet, string extraRoutines = "") => Imp(Prog(Tags,
        "<Routine Name=\"R\" Type=\"FBD\"><FBDContent><Sheet Number=\"1\">" + sheet + "</Sheet></FBDContent></Routine>" + extraRoutines));

    [Fact]
    public void Sfc_condition_affectation_conserve_instruction_et_acces_avec_erreur()
    {
        var o = Sfc("<Line Number=\"0\"><![CDATA[A := B;]]></Line>");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-SFC-08" && d.Severity == "ERREUR" && d.Message.Contains(":="));
        var r = o.Ir.Programs.Single().Routines.Single();
        Assert.Equal("PARTIELLE", r.Status);
        var json = System.Text.Json.JsonSerializer.Serialize(r, ImportWriter.Json);
        Assert.Contains("\"A\"", json); // l'écriture n'est pas perdue
        Assert.Contains("\"B\"", json);
    }

    [Fact]
    public void Sfc_condition_vide_est_un_avertissement_pas_une_erreur()
    {
        var o = Sfc("<Line Number=\"0\"><![CDATA[]]></Line>");
        var d = Assert.Single(o.Ir.Diagnostics, x => x.Code == "IR-SFC-08");
        Assert.Equal("AVERTISSEMENT", d.Severity);
    }

    [Fact]
    public void Fbd_tableau_storagearray_et_fonction_suffixe_F_sont_des_avertissements()
    {
        var o = Fbd("<Block Type=\"DEDT\" ID=\"1\" X=\"0\" Y=\"0\"><Array Name=\"StorageArray\" Operand=\"RA\"/></Block><Function Type=\"BNOT__F\" ID=\"2\" X=\"0\" Y=\"0\"/>");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Severity == "ERREUR" && (d.Code == "IR-FBD-09" || d.Code == "IR-FBD-02"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-FBD-09" && d.Severity == "AVERTISSEMENT");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-FBD-02" && d.Severity == "AVERTISSEMENT" && d.Message.Contains("__F"));
    }

    [Fact]
    public void Fbd_fonction_suffixe_F_dune_base_non_documentee_reste_une_erreur()
    {
        var o = Fbd("<Function Type=\"ZZZ__F\" ID=\"2\" X=\"0\" Y=\"0\"/>");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-FBD-02" && d.Severity == "ERREUR");
    }

    [Fact]
    public void Fbd_operande_vide_avertissement_et_broches_JSR_issues_des_listes_In_Ret()
    {
        var o = Fbd("<IRef ID=\"0\" X=\"0\" Y=\"0\" Operand=\"\"/><JSR ID=\"1\" X=\"0\" Y=\"0\" Routine=\"S\" In=\"pIn\" Ret=\"pRet\"/><ORef ID=\"2\" X=\"0\" Y=\"0\" Operand=\"A\"/>"
            + "<Wire FromID=\"0\" ToID=\"1\" ToParam=\"pIn\"/><Wire FromID=\"1\" FromParam=\"pRet\" ToID=\"2\"/>",
            "<Routine Name=\"S\" Type=\"FBD\"><FBDContent/></Routine>");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-FBD-04" && d.Severity == "AVERTISSEMENT");
        Assert.DoesNotContain("IR-FBD-06", Codes(o));
        Assert.DoesNotContain("IR-FBD-07", Codes(o));
    }

    [Fact]
    public void Fbd_broche_JSR_absente_des_listes_In_Ret_est_signalee()
    {
        var o = Fbd("<IRef ID=\"0\" X=\"0\" Y=\"0\" Operand=\"A\"/><JSR ID=\"1\" X=\"0\" Y=\"0\" Routine=\"S\" In=\"pIn\" Ret=\"pRet\"/><Wire FromID=\"0\" ToID=\"1\" ToParam=\"autre\"/>",
            "<Routine Name=\"S\" Type=\"FBD\"><FBDContent/></Routine>");
        Assert.Contains("IR-FBD-07", Codes(o));
    }

    [Fact]
    public void Fbd_TextBox_et_Attachment_modelises_et_fils_avant_textbox_acceptes()
    {
        var o = Fbd("<IRef ID=\"0\" X=\"0\" Y=\"0\" Operand=\"A\"/><ORef ID=\"1\" X=\"0\" Y=\"0\" Operand=\"B\"/><Wire FromID=\"0\" ToID=\"1\"/>"
            + "<TextBox ID=\"2\" X=\"0\" Y=\"0\" Width=\"10\"><Text><![CDATA[note]]></Text></TextBox><TextBox ID=\"3\" X=\"0\" Y=\"0\" Width=\"10\"><Text><![CDATA[]]></Text></TextBox>"
            + "<Attachment FromID=\"2\" ToID=\"0\"/>");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Severity == "ERREUR");
        var sh = o.Ir.Programs.Single().Routines.Single().Sheets!.Single();
        Assert.Equal(2, sh.Nodes.Count(n => n.Kind == "ZONE_TEXTE"));
        Assert.Contains(sh.Wires, w => w.Kind == "ATTACHEMENT");
        Assert.Contains(sh.Nodes, n => n.Kind == "ZONE_TEXTE" && n.Args!.Any(a => a.Raw == "note"));
    }

    [Fact]
    public void Attachment_vers_element_inexistant_est_signale()
    {
        var o = Fbd("<IRef ID=\"0\" X=\"0\" Y=\"0\" Operand=\"A\"/><Attachment FromID=\"9\" ToID=\"0\"/>");
        Assert.Contains("IR-FBD-05", Codes(o));
    }

    [Fact]
    public void Routine_RLL_sans_contenu_est_analysee_comme_vide_et_stub_Reference_est_opaque_avec_raison()
    {
        var o = Imp(Prog(Tags, "<Routine Name=\"R\" Type=\"RLL\"/><Routine Name=\"Stub\" Use=\"Reference\"/>"));
        var rs = o.Ir.Programs.Single().Routines;
        Assert.Equal("ANALYSEE", rs.Single(r => r.Name == "R").Status);
        var stub = rs.Single(r => r.Name == "Stub");
        Assert.Equal("OPAQUE", stub.Status);
        Assert.Contains("Use=\"Reference\"", stub.Reason);
    }
}

public class DeclarationsTypesProduitTests
{
    private static ImportOutcome Imp(string dataTypes) => new ImportService([new LogixL5xAdapter()]).Import(TestData.L5x(
        "<DataTypes>" + dataTypes + "</DataTypes><Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags><Tag Name=\"T\" TagType=\"Base\" DataType=\"BOOL\"/></Tags><Routines><Routine Name=\"R\" Type=\"ST\"><STContent><Line Number=\"0\"><![CDATA[T := TRUE;]]></Line></STContent></Routine></Routines></Program></Programs>"), "t.L5X");

    [Fact]
    public void Declaration_ProductDefined_dun_type_catalogue_nest_pas_un_doublon()
    {
        var o = Imp("<DataType Name=\"BOOL\" Family=\"NoFamily\" Class=\"ProductDefined\"/>");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code == "IR-DUP-02");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-DUP-03" && d.Severity == "AVERTISSEMENT" && d.Message.Contains("BOOL"));
    }

    [Fact]
    public void Type_utilisateur_homonyme_dun_type_catalogue_reste_une_erreur()
    {
        var o = Imp("<DataType Name=\"BOOL\" Family=\"NoFamily\" Class=\"User\"/>");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-DUP-02" && d.Severity == "ERREUR");
    }
}

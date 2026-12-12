using System.Text;
using Mgr.Adapters.Logix;
using Mgr.Adapters.Logix.Import;
using Mgr.Core.Equivalence;
using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

[Trait("Exigence", "EX-IR-04")]
[Trait("Exigence", "EX-SCO-03")]
[Trait("Exigence", "R-08")]
public class SfcTests
{
    public static string CorpusSfc => Path.Combine(TestData.RepoRoot, "corpus", "synthetique", "j6-sfc", "Projet_SFC_Fictif.L5X");

    private static ImportOutcome Imp(byte[] l5x) => new ImportService([new LogixL5xAdapter()]).Import(l5x, "t.L5X");

    private static byte[] Sfc(string tags, string contentXml) => TestData.L5x(
        $"<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>{tags}</Tags><Routines><Routine Name=\"R\" Type=\"SFC\"><SFCContent>{contentXml}</SFCContent></Routine></Routines></Program></Programs>");

    private static string[] Codes(ImportOutcome o) => o.Ir.Diagnostics.Select(d => d.Code).ToArray();
    private const string Tags = "<Tag Name=\"S1\" TagType=\"Base\" DataType=\"BOOL\"/><Tag Name=\"S2\" TagType=\"Base\" DataType=\"BOOL\"/><Tag Name=\"T1\" TagType=\"Base\" DataType=\"BOOL\"/>";

    [Fact]
    public void Corpus_SFC_resultat_exact()
    {
        var o = new ImportService([new LogixL5xAdapter()]).ImportFile(CorpusSfc);
        var r = Assert.Single(o.Ir.Programs).Routines.Single();
        Assert.Equal("SFC", r.Language);
        Assert.Equal("PARTIELLE", r.Status);                       // jamais ANALYSEE : actions et conditions non modélisées
        Assert.Contains("sémantique d'exécution", r.Reason);
        Assert.Contains("non qualifié sur Studio 5000", r.Reason);
        Assert.Equal(6, r.Sfc!.Elements.Count);
        Assert.Equal(6, r.Sfc.Links.Count);
        Assert.Equal(3, r.Sfc.Elements.Count(e => e.Kind == "ETAPE"));
        Assert.Equal(3, r.Sfc.Elements.Count(e => e.Kind == "TRANSITION"));
        Assert.Equal("0", Assert.Single(r.Sfc.Elements, e => e.Initial == true).Id);
        // Seuls diagnostics attendus : le type SFC_STEP n'est pas dans le catalogue (non vérifié) → opérandes d'étape de type INCONNU.
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code.StartsWith("IR-SFC", StringComparison.Ordinal));
        Assert.All(r.Sfc.Elements.Where(e => e.Kind == "ETAPE"), e => Assert.True(e.Operand!.Type.IsUnknown));
        Assert.All(r.Sfc.Elements.Where(e => e.Kind == "TRANSITION"), e => Assert.Equal("BOOL", e.Operand!.Type.Name));
    }

    [Fact]
    public void Etape_initiale_absente_ou_multiple_signalee()
    {
        var none = Imp(Sfc(Tags, "<Step ID=\"0\" Operand=\"S1\"/>"));
        Assert.Contains(none.Ir.Diagnostics, d => d.Code == "IR-SFC-03" && d.Message.Contains("0 étape"));
        var two = Imp(Sfc(Tags, "<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\"/><Step ID=\"1\" Operand=\"S2\" InitialStep=\"true\"/>"));
        Assert.Contains(two.Ir.Diagnostics, d => d.Code == "IR-SFC-03" && d.Message.Contains("2 étape"));
    }

    [Fact]
    public void ID_duplique_lien_pendant_et_lien_incomplet_signales()
    {
        var o = Imp(Sfc(Tags,
            "<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\"/><Transition ID=\"0\" Operand=\"T1\"/><Step Operand=\"S2\"/>" +
            "<DirectedLink FromID=\"0\" ToID=\"9\"/><DirectedLink FromID=\"0\"/>"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-SFC-01" && d.Message.Contains("dupliqué"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-SFC-01" && d.Message.Contains("sans attribut ID"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-SFC-02" && d.Message.Contains("destination 9 absente"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-SFC-02" && d.Message.Contains("sans FromID ou sans ToID"));
    }

    [Fact]
    public void Operande_absent_illisible_ou_non_resolu_signale()
    {
        var o = Imp(Sfc(Tags,
            "<Step ID=\"0\" InitialStep=\"true\"/><Step ID=\"1\" Operand=\"?\"/><Transition ID=\"2\" Operand=\"absent\"/>"));
        Assert.Equal(2, Codes(o).Count(c => c == "IR-SFC-04"));
        Assert.Contains("IR-RES-01", Codes(o));
    }

    [Fact]
    public void Branche_valeurs_reconnues_et_jambes_rattachees()
    {
        var ok = Imp(Sfc(Tags, "<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\"/><Branch ID=\"1\" BranchType=\"Selection\" BranchFlow=\"Diverge\"><Leg ID=\"2\"/><Leg ID=\"3\"/></Branch>"));
        Assert.DoesNotContain("IR-SFC-05", Codes(ok));
        var sfc = ok.Ir.Programs.Single().Routines.Single().Sfc!;
        Assert.Equal(["2", "3"], sfc.Elements.Where(e => e.Kind == "JAMBE").Select(e => e.Id).ToArray());
        Assert.All(sfc.Elements.Where(e => e.Kind == "JAMBE"), e => Assert.Equal("1", e.ParentId));

        var bad = Imp(Sfc(Tags, "<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\"/><Branch ID=\"1\" BranchType=\"Parallele\"/>"));
        Assert.Equal(2, Codes(bad).Count(c => c == "IR-SFC-05"));   // BranchType inconnu + BranchFlow absent
    }

    [Fact]
    public void Corpus_SFC_un_element_injecte_n_est_jamais_perdu()
    {
        var original = System.Xml.Linq.XDocument.Load(CorpusSfc, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        int count = original.Root!.DescendantsAndSelf().Count();
        Assert.True(count > 20, $"corpus trop petit pour un test d'injection significatif ({count} éléments)");
        for (int i = 0; i < count; i++)
        {
            var doc = new System.Xml.Linq.XDocument(original);
            var target = doc.Root!.DescendantsAndSelf().ElementAt(i);
            target.Add(new System.Xml.Linq.XElement("ZzInjecte", new System.Xml.Linq.XAttribute("Name", "inj")));
            var src = L5xImporter.Load(Encoding.UTF8.GetBytes(doc.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)), "inj");
            bool reported = src.OtherElements.Any(o => o.Raw.Contains("ZzInjecte", StringComparison.Ordinal));
            bool preserved = src.ControllerTags.Concat(src.Programs.SelectMany(p => p.Tags))
                    .Any(t => t.Data.Any(d => d.Raw.Contains("ZzInjecte", StringComparison.Ordinal)))
                || src.Programs.SelectMany(p => p.Routines).Any(r => r.RawContent?.Contains("ZzInjecte", StringComparison.Ordinal) == true);
            Assert.True(reported || preserved, $"élément injecté perdu sous <{target.Name.LocalName}> (position {i})");
        }
    }

    [Fact]
    public void Attributs_SFC_conserves_integralement_et_langage_inconnu_reste_opaque()
    {
        var src = L5xImporter.Load(File.ReadAllBytes(CorpusSfc), "c");
        var step = src.Programs.Single().Routines.Single().SfcElements!.First(e => e.Kind == "Step");
        Assert.Equal("Attente", step.Attributes["Operand"]);
        Assert.Equal("true", step.Attributes["InitialStep"]);

        var o = Imp(TestData.L5x("<Programs><Program Name=\"P\"><Routines><Routine Name=\"X\" Type=\"LANGAGE_INCONNU\"/></Routines></Program></Programs>"));
        Assert.Equal("OPAQUE", o.Ir.Programs.Single().Routines.Single().Status);
    }

    // ---- Structure documentée : Rockwell 1756-RM014, chap. 11, p. 256-276 (fixture écrite à la main, structure identique à l'exemple p. 276, noms fictifs) ----

    private const string DocTags = Tags + "<Tag Name=\"TempTag\" TagType=\"Base\" DataType=\"DINT\"/><Tag Name=\"X1\" TagType=\"Base\" DataType=\"DINT\"/>";

    private const string DocSfc =
        "<Step ID=\"0\" X=\"240\" Y=\"360\" Operand=\"S1\" HideDesc=\"false\" DescX=\"298\" DescY=\"345\" DescWidth=\"0\" InitialStep=\"true\" PresetUsesExpr=\"false\" LimitHighUsesExpr=\"false\" LimitLowUsesExpr=\"false\" ShowActions=\"true\">" +
        "<Action ID=\"1\" Operand=\"T1\" Qualifier=\"NonStored\" IsBoolean=\"false\" PresetUsesExpr=\"false\"><Body><STContent><Line Number=\"0\"><![CDATA[X1 := TempTag + 1;]]></Line></STContent></Body></Action>" +
        "<Action ID=\"2\" Operand=\"T1\" Qualifier=\"Pulse\" IsBoolean=\"true\" PresetUsesExpr=\"false\"/>" +
        "<Action ID=\"3\" Operand=\"T1\" Qualifier=\"SL\" IsBoolean=\"false\" PresetUsesExpr=\"true\"><Preset><STContent><Line Number=\"0\"><![CDATA[TempTag * 2;]]></Line></STContent></Preset></Action>" +
        "</Step>" +
        "<Transition ID=\"4\" X=\"240\" Y=\"480\" Operand=\"S2\" HideDesc=\"false\" DescX=\"275\" DescY=\"465\" DescWidth=\"0\"><Condition><STContent><Line Number=\"0\"><![CDATA[TempTag > 0]]></Line></STContent></Condition></Transition>" +
        "<DirectedLink FromID=\"0\" ToID=\"4\" Show=\"true\"/>" +
        "<TextBox ID=\"5\" X=\"560\" Y=\"340\" Width=\"0\"><Text><![CDATA[ note ]]></Text></TextBox>" +
        "<Attachment FromID=\"5\" ToID=\"0\"/>";

    private static (ImportOutcome O, IrSfc Sfc) Doc(string content, string tags = DocTags)
    {
        var o = Imp(Sfc(tags, content));
        return (o, o.Ir.Programs.Single().Routines.Single().Sfc!);
    }

    [Fact]
    public void Structure_documentee_RM014_est_lue_sans_rien_laisser_inconnu()
    {
        var (o, sfc) = Doc(DocSfc);
        Assert.DoesNotContain(o.Inventory.Entries, e => e.Status == "INCONNU");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code.StartsWith("IR-SFC", StringComparison.Ordinal));
        var step = sfc.Elements.Single(e => e.Kind == "ETAPE");
        Assert.Equal("240", step.Attributes!["X"]);                         // attributs préservés
        Assert.Equal("N,P,SL", string.Join(",", step.Parts!.Where(p => p.Role == "ACTION").Select(p => p.Qualifier)));
        var a1 = step.Parts!.First(p => p.Role == "ACTION");
        Assert.Single(a1.Children!.Single(c => c.Role == "CORPS").Body!);   // corps ST lu
        var a3 = step.Parts!.Last(p => p.Role == "ACTION");
        Assert.NotNull(a3.Children!.Single(c => c.Role == "PRESET").Expr);  // préréglage déclaré expression : lu
        var tr = sfc.Elements.Single(e => e.Kind == "TRANSITION");
        var cond = tr.Parts!.Single(p => p.Role == "CONDITION").Expr!;
        Assert.Equal("BOOL", cond.Type.Name);
        Assert.Equal("note", sfc.Elements.Single(e => e.Kind == "ZONE_TEXTE").Parts!.Single().Text!.Trim());
        Assert.Contains(sfc.Links, l => l.Kind == "ATTACHEMENT" && l.FromId == "5" && l.ToId == "0");
        Assert.Contains(sfc.Links, l => l.Kind == "LIEN" && l.FromId == "0" && l.ToId == "4");
        Assert.Equal("PARTIELLE", o.Ir.Programs.Single().Routines.Single().Status);
    }

    [Fact]
    public void Le_nom_de_balise_non_documente_Tran_n_est_pas_lu_il_est_inventorie_INCONNU()
    {
        // RM014 documente <Transition> (p. 256, 276) ; « Tran » n'est que la valeur du préfixe TransitionName.
        var (o, sfc) = Doc("<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\"/><Tran ID=\"1\" Operand=\"S2\"/>");
        Assert.DoesNotContain(sfc.Elements, e => e.Kind == "TRANSITION");
        Assert.Contains(o.Inventory.Entries, e => e.Status == "INCONNU" && e.Kind == "Tran");
    }

    [Fact]
    public void Booleens_true_false_et_Yes_No_acceptes_autre_valeur_en_erreur()
    {
        Assert.DoesNotContain("IR-SFC-06", Codes(Imp(Sfc(Tags, "<Step ID=\"0\" Operand=\"S1\" InitialStep=\"Yes\"/><Step ID=\"1\" Operand=\"S2\" InitialStep=\"No\"/>"))));
        var o = Imp(Sfc(Tags, "<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\"/><Step ID=\"1\" Operand=\"S2\" InitialStep=\"peut-etre\"/>"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-SFC-06" && d.Severity == "ERREUR");
    }

    [Fact]
    public void Qualifiant_inconnu_ou_absent_jamais_devine()
    {
        string Act(string q) => "<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\"><Action ID=\"1\" Operand=\"T1\"" + q + "/></Step>";
        var (_, ok) = Doc(Act(" Qualifier=\"P1\""));
        Assert.Equal("P1", ok.Elements.Single().Parts!.Single().Qualifier);
        var (o2, w) = Doc(Act(" Qualifier=\"Stored\""));
        Assert.Null(w.Elements.Single().Parts!.Single().Qualifier);
        Assert.Equal("Stored", w.Elements.Single().Parts!.Single().Attributes["Qualifier"]);
        Assert.Contains(o2.Ir.Diagnostics, d => d.Code == "IR-SFC-07" && d.Severity == "AVERTISSEMENT");
        var (o3, _) = Doc(Act(""));
        Assert.Contains(o3.Ir.Diagnostics, d => d.Code == "IR-SFC-07" && d.Severity == "ERREUR");
    }

    [Fact]
    public void Condition_illisible_ou_non_booleenne_signalee_et_prereglage_non_expression_garde_en_texte()
    {
        var (o, _) = Doc("<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\"/><Transition ID=\"1\" Operand=\"S2\"><Condition><STContent><Line Number=\"0\"><![CDATA[TempTag > ;]]></Line></STContent></Condition></Transition>");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-SFC-08" && d.Severity == "ERREUR");
        var (o2, _) = Doc("<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\"/><Transition ID=\"1\" Operand=\"S2\"><Condition><STContent><Line Number=\"0\"><![CDATA[TempTag + 1]]></Line></STContent></Condition></Transition>");
        Assert.Contains(o2.Ir.Diagnostics, d => d.Code == "IR-SFC-08" && d.Severity == "AVERTISSEMENT");
        var (_, s3) = Doc("<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\" PresetUsesExpr=\"false\"><Preset><STContent><Line Number=\"0\"><![CDATA[5000]]></Line></STContent></Preset></Step>");
        var p = s3.Elements.Single().Parts!.Single();
        Assert.Equal("5000", p.Text);
        Assert.Null(p.Expr);
    }

    [Fact]
    public void Plusieurs_etapes_initiales_restent_une_erreur_sans_choisir_a_la_place_de_l_importeur_constructeur()
    {
        // RM014 p. 263 : l'import Studio 5000 retient la dernière étape initiale. Ici aucune étape n'est choisie : erreur IR-SFC-03.
        var (o, _) = Doc("<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\"/><Step ID=\"1\" Operand=\"S2\" InitialStep=\"true\"/>");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-SFC-03");
    }

    [Fact]
    public void Ordre_des_blocs_non_conforme_au_manuel_signale_et_zone_de_texte_directe_acceptee()
    {
        var (o, sfc) = Doc("<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\"/><DirectedLink FromID=\"0\" ToID=\"1\"/><Stop ID=\"1\" Operand=\"S2\"/><TextBox ID=\"2\" X=\"1\" Y=\"1\"><![CDATA[direct]]></TextBox>");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-SFC-09");
        Assert.Equal("direct", sfc.Elements.Single(e => e.Kind == "ZONE_TEXTE").Parts!.Single().Text);
    }

    [Fact]
    public void Conditions_et_corps_d_action_alimentent_l_analyse_des_acces()
    {
        var (o, _) = Doc(DocSfc);
        var a = o.Accesses!;
        Assert.Contains(a.Facts, f => f.Variable.EndsWith("/TempTag") && f.Access == AccessKind.Read);
        Assert.Contains(a.Facts, f => f.Variable.EndsWith("/X1") && f.Access == AccessKind.Write);
    }

    [Fact]
    public void Variable_lue_uniquement_dans_une_condition_ou_un_preset_est_vue_par_l_analyse()
    {
        var tags = DocTags + "<Tag Name=\"OnlyCond\" TagType=\"Base\" DataType=\"BOOL\"/><Tag Name=\"OnlyPre\" TagType=\"Base\" DataType=\"DINT\"/>";
        var (o, _) = Doc(
            "<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\" PresetUsesExpr=\"true\"><Preset><STContent><Line Number=\"0\"><![CDATA[OnlyPre]]></Line></STContent></Preset></Step>" +
            "<Transition ID=\"1\" Operand=\"S2\"><Condition><STContent><Line Number=\"0\"><![CDATA[OnlyCond]]></Line></STContent></Condition></Transition>", tags);
        Assert.Contains(o.Accesses!.Facts, f => f.Variable.EndsWith("/OnlyCond") && f.Access == AccessKind.Read);
        Assert.Contains(o.Accesses!.Facts, f => f.Variable.EndsWith("/OnlyPre") && f.Access == AccessKind.Read);
    }
}

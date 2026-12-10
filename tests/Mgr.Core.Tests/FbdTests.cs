using System.Text;
using Mgr.Adapters.Logix;
using Mgr.Adapters.Logix.Import;
using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

[Trait("Exigence", "EX-IR-04")]
[Trait("Exigence", "EX-SCO-03")]
[Trait("Exigence", "R-08")]
public class FbdTests
{
    public static string CorpusFbd => Path.Combine(TestData.RepoRoot, "corpus", "synthetique", "j5-fbd", "Projet_FBD_Fictif.L5X");

    private static ImportOutcome Imp(byte[] l5x) => new ImportService([new LogixL5xAdapter()]).Import(l5x, "t.L5X");

    private static byte[] Fbd(string tags, string sheetsXml) => TestData.L5x(
        $"<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>{tags}</Tags><Routines><Routine Name=\"R\" Type=\"FBD\"><FBDContent>{sheetsXml}</FBDContent></Routine></Routines></Program></Programs>");

    private static IrRoutine R(ImportOutcome o) => o.Ir.Programs.Single().Routines.Single();
    private static string[] Codes(ImportOutcome o) => o.Ir.Diagnostics.Select(d => d.Code).ToArray();

    [Fact]
    public void Corpus_FBD_resultat_exact()
    {
        var o = new ImportService([new LogixL5xAdapter()]).ImportFile(CorpusFbd);
        Assert.Empty(o.Ir.Diagnostics);
        var r = Assert.Single(o.Ir.Programs).Routines.Single();
        Assert.Equal("FBD", r.Language);
        // Jamais « ANALYSEE » : l'ordre d'évaluation FBD n'est pas modélisé.
        Assert.Equal("PARTIELLE", r.Status);
        Assert.Contains("ordre d'évaluation non modélisé", r.Reason);
        Assert.Equal(2, r.Sheets!.Count);
        var s1 = r.Sheets[0];
        // 4 nœuds de logique + 1 zone de texte : TextBox est désormais modélisé (kind ZONE_TEXTE) au lieu d'être conservé opaque ; la logique n'a pas changé.
        Assert.Equal(5, s1.Nodes.Count);
        Assert.Equal(4, s1.Nodes.Count(n => n.Kind != "ZONE_TEXTE"));
        Assert.Equal("Temporisation de démarrage", s1.Nodes.Single(n => n.Kind == "ZONE_TEXTE").Args!.Single().Raw);
        Assert.Equal(3, s1.Wires.Count);
        var tonr = s1.Nodes.Single(n => n.Kind == "BLOC");
        Assert.Equal("TONR", tonr.BlockType);
        Assert.Equal("INSTRUCTION", tonr.BlockKind);
        Assert.Equal("FBD_TIMER", tonr.Operand!.Type.Name);
        Assert.Equal("BOOL", s1.Nodes.Single(n => n.Id == "0").Operand!.Type.Name);
        Assert.Equal("ANY_INT", s1.Nodes.Single(n => n.Id == "1").Operand!.Type.Name);
        // Le TextBox est désormais modélisé (ZONE_TEXTE, texte conservé) : plus d'entrée OPAQUE, mais aucune perte (texte vérifié ci-dessus).
        Assert.DoesNotContain(o.Inventory.Entries, e => e.Kind == "TextBox" && e.Status == "OPAQUE");
        Assert.Contains(o.Inventory.Instructions, i => i.Name == "TONR");
        Assert.Contains(o.Inventory.Instructions, i => i.Name == "ADD");
    }

    [Fact]
    public void Bloc_inconnu_identifiant_duplique_fil_pendant_et_broche_manquante_signales()
    {
        var o = Imp(Fbd(TestData.Tag("a", "BOOL"),
            """
            <Sheet Number="1">
              <IRef ID="0" Operand="a"/><IRef ID="0" Operand="a"/>
              <Block Type="BLOC_INCONNU" ID="1"/>
              <Block Type="BAND" ID="2"/>
              <Wire FromID="0" ToID="2"/>
              <Wire FromID="0" ToID="9" ToParam="x"/>
              <Wire FromID="0"/>
            </Sheet>
            """));
        var c = Codes(o);
        Assert.Contains("IR-FBD-02", c);   // bloc inconnu
        Assert.Contains("IR-FBD-03", c);   // ID dupliqué
        Assert.Contains("IR-FBD-05", c);   // fil vers ID absent / sans ToID
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-FBD-05" && d.Message.Contains("destination 9 absente"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-FBD-05" && d.Message.Contains("sans FromID ou sans ToID"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-FBD-03" && d.Message.Contains("dupliqué"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-FBD-06" && d.Message.Contains("broche non précisée"));
        Assert.Contains("IR-FBD-06", c);   // broche non précisée sur un bloc
        Assert.Equal("PARTIELLE", R(o).Status);
    }

    [Fact]
    public void Broche_inexistante_signalee_seulement_quand_elle_est_demontrable()
    {
        var o = Imp(Fbd(TestData.Tag("t", "FBD_TIMER") + TestData.Tag("a", "BOOL"),
            """
            <Sheet Number="1">
              <IRef ID="0" Operand="a"/>
              <Block Type="TONR" ID="1" Operand="t"/>
              <Block Type="ADD" ID="2"/>
              <Wire FromID="0" ToID="1" ToParam="TimerEnable"/>
              <Wire FromID="0" ToID="1" ToParam="BrocheFausse"/>
              <Wire FromID="0" ToID="2" ToParam="BrocheQuelconque"/>
            </Sheet>
            """));
        var errs = o.Ir.Diagnostics.Where(d => d.Code == "IR-FBD-07").ToList();
        Assert.Single(errs);                       // TONR (structure connue) : démontrable
        Assert.Contains("BrocheFausse", errs[0].Message);  // ADD : non vérifié, pas de faux diagnostic
    }

    [Fact]
    public void Appel_d_AOI_en_FBD_verifie_ses_broches()
    {
        var aoi = "<AddOnInstructionDefinitions><AddOnInstructionDefinition Name=\"AOI_X\"><Parameters>" +
                  "<Parameter Name=\"Ent\" TagType=\"Base\" DataType=\"BOOL\" Usage=\"Input\" Required=\"true\" Visible=\"true\"/>" +
                  "</Parameters><Routines/></AddOnInstructionDefinition></AddOnInstructionDefinitions>";
        var bytes = TestData.L5x(aoi + "<Tags>" + TestData.Tag("i", "AOI_X") + TestData.Tag("a", "BOOL") + "</Tags>" +
            "<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Routines><Routine Name=\"R\" Type=\"FBD\"><FBDContent><Sheet Number=\"1\">" +
            "<IRef ID=\"0\" Operand=\"a\"/><Block Type=\"AOI_X\" ID=\"1\" Operand=\"i\"/>" +
            "<Wire FromID=\"0\" ToID=\"1\" ToParam=\"Ent\"/><Wire FromID=\"0\" ToID=\"1\" ToParam=\"Nul\"/>" +
            "</Sheet></FBDContent></Routine></Routines></Program></Programs>");
        var o = Imp(bytes);
        var errs = o.Ir.Diagnostics.Where(d => d.Code == "IR-FBD-07").ToList();
        Assert.Single(errs);
        Assert.Contains("Nul", errs[0].Message);
    }

    [Fact]
    public void Operande_non_resolu_ou_absent_signale()
    {
        var o = Imp(Fbd(TestData.Tag("a", "BOOL"),
            """
            <Sheet Number="1">
              <IRef ID="0" Operand="absent"/><IRef ID="1"/><ORef ID="2" Operand="?"/>
            </Sheet>
            """));
        var c = Codes(o);
        Assert.Contains("IR-RES-01", c);
        Assert.Equal(2, c.Count(x => x == "IR-FBD-04"));   // opérande absent + « ? » illisible
    }

    [Fact]
    public void Numeros_de_feuille_verifies_et_element_sans_ID_signale()
    {
        var o = Imp(Fbd("", "<Sheet Number=\"2\"><IRef Operand=\"5\"/></Sheet><Sheet Number=\"2\"/>"));
        Assert.Contains("IR-FBD-01", Codes(o));
        Assert.Contains("IR-FBD-03", Codes(o));
    }

    [Fact]
    public void Element_inconnu_dans_une_feuille_est_inventorie()
    {
        var o = Imp(Fbd("", "<Sheet Number=\"1\"><Bizarre ID=\"7\"/></Sheet><Autre/>"));
        Assert.Contains(o.Inventory.Entries, e => e.Kind == "Bizarre" && e.Status == "INCONNU");
        Assert.Contains(o.Inventory.Entries, e => e.Kind == "Autre" && e.Status == "INCONNU");
    }

    [Fact]
    public void Corpus_FBD_un_element_injecte_n_est_jamais_perdu()
    {
        var original = System.Xml.Linq.XDocument.Load(CorpusFbd, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        int count = original.Root!.DescendantsAndSelf().Count();
        Assert.True(count > 30);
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
    public void Attributs_des_elements_FBD_conserves_integralement()
    {
        var src = L5xImporter.Load(File.ReadAllBytes(CorpusFbd), "c");
        var sheet = src.Programs.Single().Routines.Single().Sheets![0];
        var block = sheet.Elements.Single(e => e.Kind == "Block");
        Assert.Equal("140", block.Attributes["X"]);
        Assert.Equal("TONR", block.Attributes["Type"]);
        Assert.Equal(3, sheet.Elements.Count(e => e.Kind == "Wire"));
    }

    // ---- Éléments documentés : Rockwell 1756-RM014 chap. 10 (p. 223-241) ----

    private const string FTags = "<Tag Name=\"a\" TagType=\"Base\" DataType=\"BOOL\"/><Tag Name=\"b\" TagType=\"Base\" DataType=\"BOOL\"/><Tag Name=\"arr\" TagType=\"Base\" DataType=\"DINT\" Dimensions=\"4\"/>";
    private static string Sheet(string inner, string name = "") => $"<Sheet Number=\"1\">{(name.Length > 0 ? $"<Description><![CDATA[{name}]]></Description>" : "")}{inner}</Sheet>";

    [Fact]
    public void Fil_de_retroaction_nom_de_feuille_et_broches_In_Out_documentes_sont_lus_sans_inconnu()
    {
        var o = Imp(Fbd(FTags, Sheet(
            "<IRef ID=\"0\" Operand=\"a\"/><ORef ID=\"1\" Operand=\"b\"/><Wire FromID=\"0\" FromParam=\"In\" ToID=\"1\" ToParam=\"Out\"/><FeedbackWire FromID=\"0\" ToID=\"1\"/>", "Mise à l'échelle")));
        Assert.DoesNotContain(o.Inventory.Entries, e => e.Status == "INCONNU");
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Code.StartsWith("IR-FBD", StringComparison.Ordinal));
        var sh = R(o).Sheets!.Single();
        Assert.Equal("Mise à l'échelle", sh.Name);
        Assert.Equal([false, true], sh.Wires.Select(w => w.Feedback).ToArray());
    }

    [Fact]
    public void Broche_non_documentee_sur_une_reference_reste_une_erreur()
    {
        var o = Imp(Fbd(FTags, Sheet("<IRef ID=\"0\" Operand=\"a\"/><ORef ID=\"1\" Operand=\"b\"/><Wire FromID=\"0\" FromParam=\"Autre\" ToID=\"1\"/>")));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-FBD-06");
    }

    [Fact]
    public void Tableaux_de_bloc_requis_et_non_prevus_verifies_selon_le_manuel()
    {
        string Blk(string arrays) => Sheet($"<Block Type=\"DEDT\" ID=\"0\" Operand=\"a\">{arrays}</Block>");
        var ok = Imp(Fbd(FTags, Blk("<Array Name=\"Storage\" Operand=\"arr\"/>")));
        Assert.DoesNotContain("IR-FBD-09", Codes(ok));
        Assert.Equal("Storage", R(ok).Sheets!.Single().Nodes.Single().Args!.Single().Name);
        Assert.Contains("IR-FBD-09", Codes(Imp(Fbd(FTags, Blk("")))));                                           // requis absent
        Assert.Contains("IR-FBD-09", Codes(Imp(Fbd(FTags, Blk("<Array Name=\"Storage\" Operand=\"arr\"/><Array Name=\"Zzz\" Operand=\"arr\"/>")))));  // non prévu
    }

    [Fact]
    public void JSR_SBR_RET_et_instruction_Add_On_sont_lus_et_verifies()
    {
        var bytes = TestData.L5x("<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>" + FTags + "</Tags><Routines>" +
            "<Routine Name=\"R\" Type=\"FBD\"><FBDContent><Sheet Number=\"1\"><JSR ID=\"0\" Routine=\"Sous\" In=\"a\" Ret=\"b\"/><JSR ID=\"1\" Routine=\"Absente\"/><AddOnInstruction Name=\"Inconnue\" ID=\"2\" Operand=\"a\"/></Sheet></FBDContent></Routine>" +
            "<Routine Name=\"Sous\" Type=\"ST\"><STContent/></Routine></Routines></Program></Programs>");
        var o = Imp(bytes);
        Assert.DoesNotContain(o.Inventory.Entries, e => e.Status == "INCONNU");
        Assert.Single(o.Ir.Diagnostics, d => d.Code == "IR-FBD-08");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-FBD-02" && d.Message.Contains("Inconnue"));
        Assert.Equal(["JSR", "JSR", "BLOC"], o.Ir.Programs.Single().Routines.Single(x => x.Name == "R").Sheets!.Single().Nodes.Select(n => n.Kind).ToArray());
    }

    [Fact]
    public void Connecteurs_de_sortie_dupliques_et_fils_places_trop_tot_signales()
    {
        var o = Imp(Fbd(FTags, Sheet("<OCon ID=\"0\" Name=\"C\"/><OCon ID=\"1\" Name=\"C\"/>")));
        Assert.Contains("IR-FBD-11", Codes(o));
        var w = Imp(Fbd(FTags, Sheet("<IRef ID=\"0\" Operand=\"a\"/><Wire FromID=\"0\" ToID=\"1\"/><ORef ID=\"1\" Operand=\"b\"/>")));
        Assert.Contains("IR-FBD-10", Codes(w));
    }
}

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
        Assert.Equal(4, s1.Nodes.Count);
        Assert.Equal(3, s1.Wires.Count);
        var tonr = s1.Nodes.Single(n => n.Kind == "BLOC");
        Assert.Equal("TONR", tonr.BlockType);
        Assert.Equal("INSTRUCTION", tonr.BlockKind);
        Assert.Equal("FBD_TIMER", tonr.Operand!.Type.Name);
        Assert.Equal("BOOL", s1.Nodes.Single(n => n.Id == "0").Operand!.Type.Name);
        Assert.Equal("ANY_INT", s1.Nodes.Single(n => n.Id == "1").Operand!.Type.Name);
        // Le TextBox est inventorié comme opaque, jamais perdu.
        Assert.Contains(o.Inventory.Entries, e => e.Kind == "TextBox" && e.Status == "OPAQUE");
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
}

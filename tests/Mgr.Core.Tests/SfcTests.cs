using System.Text;
using Mgr.Adapters.Logix;
using Mgr.Adapters.Logix.Import;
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
        Assert.Contains("actions, qualificatifs et conditions de transition non analysés", r.Reason);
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
            "<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\"/><Tran ID=\"0\" Operand=\"T1\"/><Step Operand=\"S2\"/>" +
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
            "<Step ID=\"0\" InitialStep=\"true\"/><Step ID=\"1\" Operand=\"?\"/><Tran ID=\"2\" Operand=\"absent\"/>"));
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
    public void Corps_d_action_et_conditions_sont_inventories_inconnus_avec_leur_contenu_jamais_perdus()
    {
        var o = Imp(Sfc(Tags,
            "<Step ID=\"0\" Operand=\"S1\" InitialStep=\"true\"><Action ID=\"5\"><Body><STContent><Line Number=\"0\"><![CDATA[x := 1;]]></Line></STContent></Body></Action></Step>" +
            "<Tran ID=\"1\" Operand=\"T1\"><Condition><STContent><Line Number=\"0\"><![CDATA[T1;]]></Line></STContent></Condition></Tran>"));
        var unknown = o.Inventory.Entries.Where(e => e.Status == "INCONNU").Select(e => e.Kind).OrderBy(k => k).ToArray();
        Assert.Equal(["Action", "Condition"], unknown);
        Assert.Contains(o.Inventory.Entries.Where(e => e.Kind == "Action"), e => e.Reason!.Contains("Step"));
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
}

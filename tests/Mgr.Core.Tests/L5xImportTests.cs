using System.Text;
using Mgr.Adapters.Logix;
using Mgr.Adapters.Logix.Import;
using Mgr.Core.Hashing;
using Mgr.Core.Import;
using Mgr.Core.Inventory;

namespace Mgr.Core.Tests;

[Trait("Exigence", "EX-IMP-01")]
[Trait("Exigence", "EX-IMP-02")]
[Trait("Exigence", "EX-NOR-03")]
[Trait("Exigence", "R-08")]
public class L5xImportTests
{
    private static ImportOutcome ImportCorpus() => new ImportService([new LogixL5xAdapter()]).ImportFile(TestData.CorpusSt);

    [Fact]
    public void Corpus_ST_fictif_contient_programme_UDT_AOI_et_temporisateur()
    {
        var src = L5xImporter.Load(File.ReadAllBytes(TestData.CorpusSt), "corpus");
        Assert.Equal("Station_Fictive", src.Controller.Name);
        Assert.Equal("1756-L83E", src.Controller.ProcessorType);
        Assert.Equal("33.00", src.SoftwareRevision);
        var udt = Assert.Single(src.DataTypes);
        Assert.Equal("UDT_Pompe", udt.Name);
        Assert.Contains(udt.Members, m => m.Hidden && m.DataType == "SINT");
        Assert.Contains(udt.Members, m => m.Name == "Defaut" && m.DataType == "BIT" && m.BitNumber == 1);
        var aoi = Assert.Single(src.AddOnInstructions);
        Assert.Equal(4, aoi.Parameters.Count);
        Assert.Single(aoi.LocalTags);
        var prog = Assert.Single(src.Programs);
        Assert.Equal("Principal", prog.MainRoutineName);
        var routine = Assert.Single(prog.Routines);
        Assert.Equal("ST", routine.Type);
        Assert.Equal(20, routine.StLines!.Count);
        Assert.Contains(prog.Tags, t => t.DataType == "FBD_TIMER");
        Assert.Single(src.Tasks);
        Assert.Empty(src.OtherElements);
        // Attributs conservés sans perte (couche a)
        Assert.Equal("PERIODIC", src.Tasks[0].Attributes["Type"]);
        Assert.Equal("100", src.Tasks[0].Attributes["Rate"]);
    }

    [Fact]
    public void Import_corpus_resultat_exact_et_empreinte_exacte()
    {
        var o = ImportCorpus();
        Assert.Equal(Sha256File.Of(TestData.CorpusSt), o.Source.Sha256);
        Assert.Equal(new FileInfo(TestData.CorpusSt).Length, o.Source.SizeBytes);
        // « P101.Marche := 1; » (lignes 9 et 12) : conversion implicite entier → BOOL non spécifiée, signalée, jamais acceptée en silence.
        Assert.Equal(2, o.Ir.Diagnostics.Count);
        Assert.All(o.Ir.Diagnostics, d => Assert.Equal("IR-TYP-07", d.Code));
        Assert.Equal([9, 12], o.Ir.Diagnostics.Select(d => d.Src!.Line).ToArray());
        Assert.Equal("PARTIELLE", o.Ir.Programs[0].Routines[0].Status);
        Assert.Equal("ANALYSEE", o.Ir.Aois[0].Routines[0].Status);
        var partial = o.Inventory.Entries.Where(e => e.Status != InventoryStatus.Analysed).Select(e => (e.Kind, e.Status)).OrderBy(x => x.Kind).ToList();
        Assert.Equal([("Programme", InventoryStatus.Partial), ("Routine", InventoryStatus.Partial), ("Tache", InventoryStatus.Partial)], partial);
        Assert.Contains(o.Inventory.Instructions, i => i.Name == "TONR" && i.SemanticStatus == "NON_QUALIFIEE");
        Assert.Contains(o.Inventory.Instructions, i => i.Name == "AOI_Echelle" && i.Kind == "AOI");
        Assert.All(o.Inventory.Instructions, i => Assert.NotEqual("QUALIFIEE", i.SemanticStatus));
    }

    [Fact]
    public void Inventaire_couvre_tous_les_objets_du_corpus()
    {
        var o = ImportCorpus();
        var kinds = o.Inventory.Entries.GroupBy(e => e.Kind).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(1, kinds["Controleur"]);
        Assert.Equal(1, kinds["UDT"]);
        Assert.Equal(1, kinds["AOI"]);
        Assert.Equal(1, kinds["Programme"]);
        Assert.Equal(2, kinds["Routine"]);
        Assert.Equal(1, kinds["Tache"]);
        Assert.Equal(1, kinds["Alias"]);
        Assert.Equal(3 + 4, kinds["Tag"]);
    }

    [Trait("Exigence", "EX-SEC-01")]
    [Fact]
    public void DTD_et_entite_externe_refusees()
    {
        var xxe = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?>\n<!DOCTYPE r [<!ENTITY x SYSTEM \"file:///etc/passwd\">]>\n<RSLogix5000Content><Controller Name=\"&x;\"/></RSLogix5000Content>");
        var ex = Assert.Throws<ImportException>(() => new ImportService([new LogixL5xAdapter()]).Import(xxe, "xxe.L5X"));
        Assert.Contains("XML", ex.Message);
    }

    [Trait("Exigence", "EX-SEC-01")]
    [Fact]
    public void Entites_en_expansion_refusees()
    {
        var bomb = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><!DOCTYPE r [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;\">]><RSLogix5000Content>&b;</RSLogix5000Content>");
        Assert.Throws<ImportException>(() => new LogixL5xAdapter().Import(bomb, "bomb.L5X"));
    }

    [Trait("Exigence", "EX-SEC-01")]
    [Fact]
    public void Taille_maximale_respectee()
    {
        var bytes = File.ReadAllBytes(TestData.CorpusSt);
        Assert.Throws<ImportException>(() => L5xImporter.Load(bytes, "x", maxBytes: 100));
    }

    [Fact]
    public void Fichier_non_reconnu_refuse()
    {
        var ex = Assert.Throws<ImportException>(() => new ImportService([new LogixL5xAdapter()]).Import(Encoding.UTF8.GetBytes("<autre/>"), "x.xml"));
        Assert.Contains("aucun adaptateur", ex.Message);
    }

    [Fact]
    public void XML_mal_forme_refuse()
    {
        Assert.Throws<ImportException>(() => new LogixL5xAdapter().Import(Encoding.UTF8.GetBytes("<RSLogix5000Content><Controller>"), "x.L5X"));
    }

    [Trait("Exigence", "R-07")]
    [Trait("Exigence", "EX-SCO-06")]
    [Fact]
    public void Elements_non_reconnus_opaques_et_hors_perimetre_sont_inventories_jamais_ignores()
    {
        var bytes = TestData.L5x("""
            <Modules><Module Name="Local"/></Modules>
            <SafetyInfo SafetyLocked="false"/>
            <ElementInventePourLeTest Name="X"/>
            <AddOnInstructionDefinitions>
              <EncodedData Name="AOI_Protegee" EncryptionConfig="1">ZmljdGlm</EncodedData>
            </AddOnInstructionDefinitions>
            <Programs>
              <Program Name="Sec" Class="Safety" MainRoutineName="R"/>
              <Program Name="Std" MainRoutineName="L">
                <Routines>
                  <Routine Name="L" Type="LANGAGE_INCONNU"><Contenu><X/></Contenu></Routine>
                </Routines>
              </Program>
            </Programs>
            """, extraRoot: "<Autre/>\n");
        var o = new ImportService([new LogixL5xAdapter()]).Import(bytes, "t.L5X");
        var inv = o.Inventory.Entries;
        Assert.Contains(inv, e => e.Kind == "Modules" && e.Status == InventoryStatus.Opaque);
        Assert.Contains(inv, e => e.Kind == "SafetyInfo" && e.Status == InventoryStatus.OutOfScope);
        Assert.Contains(inv, e => e.Kind == "ElementInventePourLeTest" && e.Status == InventoryStatus.Unknown);
        Assert.Contains(inv, e => e.Kind == "Autre" && e.Status == InventoryStatus.Unknown);
        Assert.Contains(inv, e => e.Name == "AOI_Protegee" && e.Status == InventoryStatus.Opaque);
        Assert.Contains(inv, e => e.Name == "Sec" && e.Status == InventoryStatus.OutOfScope);
        Assert.Contains(inv, e => e.Name == "Program:Std/L" && e.Status == InventoryStatus.Opaque);
        Assert.Contains(inv, e => e.Name == "Std" && e.Status == InventoryStatus.Partial);
        Assert.Equal("OPAQUE", o.Ir.Programs.Single().Routines.Single().Status);
        Assert.Null(o.Ir.Programs.Single().Routines.Single().Body);
    }

    /// <summary>
    /// Exhaustivité (R-08) : un élément inconnu injecté sous CHAQUE élément du corpus doit être soit inventorié
    /// INCONNU, soit conservé dans un contenu brut (données de tag, contenu opaque). Jamais perdu.
    /// </summary>
    [Trait("Exigence", "EX-IR-02")]
    [Fact]
    public void Un_element_injecte_a_n_importe_quelle_position_n_est_jamais_perdu()
    {
        var original = System.Xml.Linq.XDocument.Load(TestData.CorpusSt, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        int count = original.Root!.DescendantsAndSelf().Count();
        Assert.True(count > 50);
        for (int i = 0; i < count; i++)
        {
            var doc = new System.Xml.Linq.XDocument(original);
            var target = doc.Root!.DescendantsAndSelf().ElementAt(i);
            target.Add(new System.Xml.Linq.XElement("ZzInjecte", new System.Xml.Linq.XAttribute("Name", "inj")));
            var bytes = Encoding.UTF8.GetBytes(doc.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
            var src = L5xImporter.Load(bytes, "inj");
            bool reported = src.OtherElements.Any(o => o.Raw.Contains("ZzInjecte", StringComparison.Ordinal));
            bool preservedRaw = src.ControllerTags.Concat(src.Programs.SelectMany(p => p.Tags))
                    .Concat(src.AddOnInstructions.SelectMany(a => a.Parameters.Concat(a.LocalTags)))
                    .Any(t => t.Data.Any(d => d.Raw.Contains("ZzInjecte", StringComparison.Ordinal)))
                || src.Programs.SelectMany(p => p.Routines).Concat(src.AddOnInstructions.SelectMany(a => a.Routines))
                    .Any(r => r.RawContent?.Contains("ZzInjecte", StringComparison.Ordinal) == true);
            Assert.True(reported || preservedRaw, $"élément injecté perdu sous <{target.Name.LocalName}> (position {i})");
        }
    }

    [Fact]
    public void Valeurs_initiales_et_commentaires_de_tags_conserves_bruts()
    {
        var src = L5xImporter.Load(File.ReadAllBytes(TestData.CorpusSt), "c");
        var seuil = src.ControllerTags.Single(t => t.Name == "Seuil_Debit");
        var data = Assert.Single(seuil.Data);
        Assert.Equal("Decorated", data.Format);
        Assert.Contains("Value=\"12.5\"", data.Raw);
        var gain = src.AddOnInstructions.Single().LocalTags.Single();
        Assert.Equal("DefaultData", Assert.Single(gain.Data).Element);

        var bytes = TestData.L5x("<Tags><Tag Name=\"T\" TagType=\"Base\" DataType=\"DINT\"><Comments><Comment Operand=\".0\"><![CDATA[bit zéro]]></Comment></Comments></Tag></Tags>");
        var t = L5xImporter.Load(bytes, "x").ControllerTags.Single();
        Assert.Equal(new Mgr.Adapters.Logix.Source.OperandComment(".0", "bit zéro"), Assert.Single(t.Comments));
    }

    [Fact]
    public void Doublons_de_noms_signales_et_jamais_resolus_au_premier_trouve()
    {
        var bytes = TestData.L5x(
            "<Tags>" + TestData.Tag("x", "DINT") + TestData.Tag("X", "REAL") + "</Tags>" +
            "<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Routines><Routine Name=\"R\" Type=\"ST\"><STContent><Line Number=\"0\"><![CDATA[x := 1;]]></Line></STContent></Routine></Routines></Program></Programs>");
        var o = new ImportService([new LogixL5xAdapter()]).Import(bytes, "d.L5X");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-DUP-01");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-RES-03");
        Assert.Equal("PARTIELLE", o.Ir.Programs.Single().Routines.Single().Status);
    }

    [Trait("Exigence", "EX-IR-05")]
    [Fact]
    public void Origine_XML_renseignee()
    {
        var src = L5xImporter.Load(File.ReadAllBytes(TestData.CorpusSt), "corpus.L5X");
        Assert.Equal("corpus.L5X", src.Controller.Origin.Path);
        Assert.True(src.Programs[0].Origin.Line > 1);
    }
}

[Trait("Exigence", "EX-IMP-01")]
[Trait("Exigence", "EX-IR-03")]
public class FormatRobustnessTests
{
    public static IEnumerable<object[]> Corpora() =>
        new[] { TestData.CorpusSt, RllTests.CorpusRll, FbdTests.CorpusFbd, SfcTests.CorpusSfc }.Select(p => new object[] { p });

    private static string IrJson(byte[] bytes) =>
        System.Text.Json.JsonSerializer.Serialize(
            new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]).Import(bytes, "t.L5X").Ir,
            Mgr.Core.Import.ImportWriter.Json);

    [Theory]
    [MemberData(nameof(Corpora))]
    public void Fins_de_ligne_CRLF_et_BOM_UTF8_donnent_exactement_le_meme_IR(string path)
    {
        var text = File.ReadAllText(path);
        var lf = System.Text.Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n"));
        var crlf = System.Text.Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        var bom = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(lf).ToArray();
        var reference = IrJson(lf);
        Assert.Equal(reference, IrJson(crlf));
        Assert.Equal(reference, IrJson(bom));
    }

    [Theory]
    [MemberData(nameof(Corpora))]
    public void Encodage_UTF16_declare_est_lu_ou_refuse_jamais_mal_lu(string path)
    {
        var text = File.ReadAllText(path).Replace("encoding=\"UTF-8\"", "encoding=\"UTF-16\"");
        var bytes = new byte[] { 0xFF, 0xFE }.Concat(System.Text.Encoding.Unicode.GetBytes(text)).ToArray();
        var svc = new Mgr.Core.Import.ImportService([new Mgr.Adapters.Logix.LogixL5xAdapter()]);
        try
        {
            var o = svc.Import(bytes, "t.L5X");
            Assert.Equal(IrJson(System.Text.Encoding.UTF8.GetBytes(File.ReadAllText(path))),
                System.Text.Json.JsonSerializer.Serialize(o.Ir, Mgr.Core.Import.ImportWriter.Json));
        }
        catch (Mgr.Core.Import.ImportException) { /* refus explicite acceptable */ }
    }
}

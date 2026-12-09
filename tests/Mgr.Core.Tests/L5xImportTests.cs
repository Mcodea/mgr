using System.Text;
using Mgr.Adapters.Logix;
using Mgr.Adapters.Logix.Import;
using Mgr.Core.Hashing;
using Mgr.Core.Import;
using Mgr.Core.Inventory;

namespace Mgr.Core.Tests;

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
    public void Import_corpus_produit_IR_analysee_sans_diagnostic_et_empreinte_exacte()
    {
        var o = ImportCorpus();
        Assert.Equal(Sha256File.Of(TestData.CorpusSt), o.Source.Sha256);
        Assert.Equal(new FileInfo(TestData.CorpusSt).Length, o.Source.SizeBytes);
        Assert.Empty(o.Ir.Diagnostics);
        Assert.All(o.Inventory.Entries, e => Assert.Equal(InventoryStatus.Analysed, e.Status));
        Assert.Equal("ANALYSEE", o.Ir.Programs[0].Routines[0].Status);
        Assert.Equal("ANALYSEE", o.Ir.Aois[0].Routines[0].Status);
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

    [Fact]
    public void DTD_et_entite_externe_refusees()
    {
        var xxe = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?>\n<!DOCTYPE r [<!ENTITY x SYSTEM \"file:///etc/passwd\">]>\n<RSLogix5000Content><Controller Name=\"&x;\"/></RSLogix5000Content>");
        var ex = Assert.Throws<ImportException>(() => new ImportService([new LogixL5xAdapter()]).Import(xxe, "xxe.L5X"));
        Assert.Contains("XML", ex.Message);
    }

    [Fact]
    public void Entites_en_expansion_refusees()
    {
        var bomb = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><!DOCTYPE r [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;\">]><RSLogix5000Content>&b;</RSLogix5000Content>");
        Assert.Throws<ImportException>(() => new LogixL5xAdapter().Import(bomb, "bomb.L5X"));
    }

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
                  <Routine Name="L" Type="RLL"><RLLContent><Rung Number="0" Type="N"><Text><![CDATA[XIC(a)OTE(b);]]></Text></Rung></RLLContent></Routine>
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

    [Fact]
    public void Origine_XML_renseignee()
    {
        var src = L5xImporter.Load(File.ReadAllBytes(TestData.CorpusSt), "corpus.L5X");
        Assert.Equal("corpus.L5X", src.Controller.Origin.Path);
        Assert.True(src.Programs[0].Origin.Line > 1);
    }
}

using System.Security.Cryptography;
using System.Text;
using Mgr.Adapters.Logix;
using Mgr.Core.Gen;
using Mgr.Core.Import;
using Mgr.Core.Schemas;

namespace Mgr.Core.Tests;

/// <summary>
/// XSD FICTIF (urn / espace de noms PLCopen supposé mais structure minimale écrite pour ces tests) : aucun schéma officiel dans le dépôt.
/// Seuls les garde-fous (refus sans schéma, validation locale, périmètre) sont testés — pas la conformité à la norme.
/// </summary>
[Trait("Exigence", "EX-NOR-02")]
[Trait("Exigence", "EX-IR-04")]
public class PlcopenExportTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("mgr-plc-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private const string Xsd = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" targetNamespace=\"" + PlcopenXmlExporter.Namespace + "\" xmlns=\"" + PlcopenXmlExporter.Namespace + "\" xmlns:h=\"http://www.w3.org/1999/xhtml\" elementFormDefault=\"qualified\">" +
        "<xs:element name=\"project\"><xs:complexType><xs:sequence><xs:any processContents=\"skip\" minOccurs=\"0\" maxOccurs=\"unbounded\"/></xs:sequence></xs:complexType></xs:element></xs:schema>";
    private const string XsdStrict = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" targetNamespace=\"" + PlcopenXmlExporter.Namespace + "\" xmlns=\"" + PlcopenXmlExporter.Namespace + "\" elementFormDefault=\"qualified\">" +
        "<xs:element name=\"project\"><xs:complexType><xs:sequence><xs:element name=\"zzz\"/></xs:sequence></xs:complexType></xs:element></xs:schema>";

    private ExternalSchemaStore Setup(string xsd, bool attested = true)
    {
        File.WriteAllText(Path.Combine(_dir, "p.xsd"), xsd, new UTF8Encoding(false));
        string sha = Convert.ToHexString(SHA256.HashData(new UTF8Encoding(false).GetBytes(xsd))).ToLowerInvariant();
        File.WriteAllText(Path.Combine(_dir, ExternalSchemaStore.ManifestName),
            $"[{{\"sha256\":\"{sha}\",\"document\":\"{ExternalSchemaStore.DocPlcopenXml201}\",\"rightsHeldByUser\":{(attested ? "true" : "false")}}}]");
        return ExternalSchemaStore.Load(_dir);
    }

    private static Mgr.Core.Ir.IrProject Ir() => new ImportService([new LogixL5xAdapter()]).Import(TestData.L5x(
        "<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags><Tag Name=\"x\" TagType=\"Base\" DataType=\"DINT\"/><Tag Name=\"t\" TagType=\"Base\" DataType=\"TIMER\"/></Tags>" +
        "<Routines><Routine Name=\"R\" Type=\"ST\"><STContent><Line Number=\"0\">x := x + 1;</Line></STContent></Routine>" +
        "<Routine Name=\"L\" Type=\"RLL\"><RLLContent><Rung Number=\"0\" Type=\"N\"><Text>XIC(x);</Text></Rung></RLLContent></Routine></Routines></Program></Programs>"), "t.L5X").Ir;

    [Fact]
    public void Sans_schema_attesté_aucun_fichier_n_est_emis()
    {
        var r = PlcopenXmlExporter.Export(Ir(), ExternalSchemaStore.Empty, _dir);
        Assert.Null(r.Xml); Assert.Null(r.Validation);
        Assert.Contains("refusé", Assert.Single(r.Diagnostics));
        var r2 = PlcopenXmlExporter.Export(Ir(), Setup(Xsd, attested: false), _dir);
        Assert.Null(r2.Xml);
    }

    [Fact]
    public void Avec_schema_attesté_le_fichier_est_valide_localement_et_le_perimetre_est_liste()
    {
        var r = PlcopenXmlExporter.Export(Ir(), Setup(Xsd), _dir, new DateTime(2026, 1, 1));
        Assert.NotNull(r.Xml);
        Assert.True(r.Validation!.SchemaValid);
        Assert.Contains("n'établit pas la conformité", r.Validation.Scope);
        string x = Encoding.UTF8.GetString(r.Xml!);
        Assert.Contains("pouType=\"program\"", x);
        Assert.Contains("x := x + 1;", x);
        Assert.Contains("name=\"P_R\"", x);
        Assert.DoesNotContain("P_L", x);
        Assert.Contains(r.Skipped, s => s.Contains("P.t") && s.Contains("TIMER"));
        Assert.Contains(r.Skipped, s => s.Contains("P.L") && s.Contains("RLL"));
    }

    [Fact]
    public void Un_fichier_qui_ne_valide_pas_n_est_pas_livre()
    {
        var r = PlcopenXmlExporter.Export(Ir(), Setup(XsdStrict), _dir);
        Assert.Null(r.Xml);
        Assert.False(r.Validation!.SchemaValid);
        Assert.Contains(r.Diagnostics, d => d.Contains("ne valide PAS"));
    }
}

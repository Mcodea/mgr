using System.Security.Cryptography;
using System.Text;
using Mgr.Core.Schemas;

namespace Mgr.Core.Tests;

/// <summary>
/// Schémas XSD FICTIFS écrits pour ces tests (espace de noms urn:mgr:test) : aucun schéma officiel PLCopen/IEC n'est dans le dépôt.
/// Aucune conformité normative n'est affirmée ; seul le mécanisme de chargement local est testé.
/// </summary>
[Trait("Exigence", "EX-NOR-02")]
public class ExternalSchemaStoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("mgr-xsd-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private const string Xsd = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" targetNamespace=\"urn:mgr:test\" xmlns=\"urn:mgr:test\" elementFormDefault=\"qualified\"><xs:element name=\"p\"><xs:complexType><xs:attribute name=\"n\" type=\"xs:int\" use=\"required\"/></xs:complexType></xs:element></xs:schema>";

    private string Write(string name, string content) { var p = Path.Combine(_dir, name); File.WriteAllText(p, content, new UTF8Encoding(false)); return p; }
    private static string Sha(string s) => Convert.ToHexString(SHA256.HashData(new UTF8Encoding(false).GetBytes(s))).ToLowerInvariant();

    [Fact]
    public void Sans_repertoire_ou_vide_aucune_capacite_et_validation_refusee()
    {
        Assert.Equal(SchemaCapability.Absent, ExternalSchemaStore.Load(null).Capability(ExternalSchemaStore.DocIec6113110));
        Assert.Equal(SchemaCapability.Absent, ExternalSchemaStore.Load(_dir).Capability(ExternalSchemaStore.DocPlcopenXml201));
        Assert.Throws<InvalidOperationException>(() => ExternalSchemaStore.Empty.Validate(ExternalSchemaStore.DocIec6113110, [], _dir));
    }

    [Fact]
    public void Fichier_sans_attestation_nest_attribue_a_aucun_document()
    {
        Write("a.xsd", Xsd);
        var st = ExternalSchemaStore.Load(_dir);
        Assert.Equal("urn:mgr:test", Assert.Single(st.Schemas).TargetNamespace);
        Assert.Equal(SchemaCapability.Absent, st.Capability(ExternalSchemaStore.DocIec6113110));
        Assert.Equal(SchemaCapability.Absent, st.Capability(ExternalSchemaStore.DocPlcopenXml201));
    }

    [Fact]
    public void PLCopen_2_01_et_IEC_61131_10_restent_distincts()
    {
        Write("a.xsd", Xsd);
        Write(ExternalSchemaStore.ManifestName, $"[{{\"sha256\":\"{Sha(Xsd)}\",\"document\":\"{ExternalSchemaStore.DocPlcopenXml201}\",\"rightsHeldByUser\":true}}]");
        var st = ExternalSchemaStore.Load(_dir);
        Assert.Equal(SchemaCapability.AttestedForValidation, st.Capability(ExternalSchemaStore.DocPlcopenXml201));
        Assert.Equal(SchemaCapability.Absent, st.Capability(ExternalSchemaStore.DocIec6113110));
    }

    [Fact]
    public void Attestation_sans_droits_ne_donne_pas_la_validation()
    {
        Write("a.xsd", Xsd);
        Write(ExternalSchemaStore.ManifestName, $"[{{\"sha256\":\"{Sha(Xsd)}\",\"document\":\"{ExternalSchemaStore.DocIec6113110}\",\"rightsHeldByUser\":false}}]");
        var st = ExternalSchemaStore.Load(_dir);
        Assert.Equal(SchemaCapability.PresentNonAttested, st.Capability(ExternalSchemaStore.DocIec6113110));
        Assert.Throws<InvalidOperationException>(() => st.Validate(ExternalSchemaStore.DocIec6113110, [], _dir));
    }

    [Fact]
    public void Validation_xsd_detecte_les_ecarts_et_precise_sa_portee()
    {
        Write("a.xsd", Xsd);
        Write(ExternalSchemaStore.ManifestName, $"[{{\"sha256\":\"{Sha(Xsd)}\",\"document\":\"{ExternalSchemaStore.DocPlcopenXml201}\",\"rightsHeldByUser\":true}}]");
        var st = ExternalSchemaStore.Load(_dir);
        var ok = st.Validate(ExternalSchemaStore.DocPlcopenXml201, Encoding.UTF8.GetBytes("<p xmlns=\"urn:mgr:test\" n=\"3\"/>"), _dir);
        Assert.True(ok.SchemaValid);
        Assert.Contains("n'établit pas la conformité", ok.Scope);
        var ko = st.Validate(ExternalSchemaStore.DocPlcopenXml201, Encoding.UTF8.GetBytes("<p xmlns=\"urn:mgr:test\" n=\"x\"/>"), _dir);
        Assert.False(ko.SchemaValid);
        Assert.NotEmpty(ko.Errors);
    }

    [Fact]
    public void Attestation_orpheline_et_manifeste_illisible_sont_signales()
    {
        Write("a.xsd", Xsd);
        Write(ExternalSchemaStore.ManifestName, "[{\"sha256\":\"00\",\"document\":\"x\",\"rightsHeldByUser\":true}]");
        Assert.Contains(ExternalSchemaStore.Load(_dir).Diagnostics, d => d.Contains("sans fichier correspondant"));
        Write(ExternalSchemaStore.ManifestName, "{pas du json");
        Assert.Contains(ExternalSchemaStore.Load(_dir).Diagnostics, d => d.Contains("manifeste illisible"));
    }
}

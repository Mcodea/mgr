using System.Text.Json;
using Mgr.Cli;
using Mgr.Core.Hashing;

namespace Mgr.Core.Tests;

[Trait("Exigence", "EX-ARC-01")]
[Trait("Exigence", "EX-IR-03")]
[Trait("Exigence", "EX-EVD-01")]
public sealed class CliTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mgr-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private (int Code, string Out, string Err) Run(params string[] args)
    {
        var o = new StringWriter();
        var e = new StringWriter();
        var code = Program.Run(args, o, e);
        return (code, o.ToString(), e.ToString());
    }

    [Fact]
    public void Import_ecrit_inventaire_IR_et_manifeste_coherents()
    {
        var (code, stdout, _) = Run("import", TestData.CorpusSt, "--sortie", _dir);
        Assert.Equal(Program.ExitOk, code);
        Assert.Contains(Sha256File.Of(TestData.CorpusSt), stdout);
        Assert.Contains("NON QUALIFIÉ", stdout);

        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir, "manifeste.json")));
        Assert.Equal(Sha256File.Of(TestData.CorpusSt), manifest.RootElement.GetProperty("source").GetProperty("sha256").GetString());
        foreach (var f in manifest.RootElement.GetProperty("files").EnumerateArray())
            Assert.Equal(f.GetProperty("sha256").GetString(), Sha256File.Of(Path.Combine(_dir, f.GetProperty("name").GetString()!)));

        using var ir = JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir, "ir.json")));
        Assert.Equal("Station_Fictive", ir.RootElement.GetProperty("controller").GetString());
        using var inv = JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir, "inventaire.json")));
        Assert.True(inv.RootElement.GetProperty("entries").GetArrayLength() > 10);
    }

    [Fact]
    public void Sorties_deterministes_entre_deux_executions()
    {
        var d2 = Path.Combine(_dir, "b");
        Assert.Equal(0, Run("import", TestData.CorpusSt, "--sortie", Path.Combine(_dir, "a")).Code);
        Assert.Equal(0, Run("import", TestData.CorpusSt, "--sortie", d2).Code);
        foreach (var f in new[] { "ir.json", "inventaire.json", "manifeste.json" })
            Assert.Equal(File.ReadAllBytes(Path.Combine(_dir, "a", f)), File.ReadAllBytes(Path.Combine(d2, f)));
    }

    [Fact]
    public void Codes_de_retour()
    {
        Assert.Equal(Program.ExitUsage, Run().Code);
        Assert.Equal(Program.ExitUsage, Run("inconnue").Code);
        Assert.Equal(Program.ExitUsage, Run("import").Code);
        Assert.Equal(Program.ExitImportError, Run("import", Path.Combine(_dir, "absent.L5X")).Code);
        Assert.Equal(Program.ExitOk, Run("--version").Code);
    }

    [Fact]
    public void Commande_contract_ecrit_un_brouillon_hache_non_approuve()
    {
        var (code, stdout, _) = Run("contract", TestData.CorpusSt, "--sortie", _dir);
        Assert.Equal(Program.ExitOk, code);
        Assert.Contains("BROUILLON_NON_APPROUVE", stdout);
        Assert.Contains("verdict inconditionnel autorisé : NON", stdout);
        var c = System.Text.Json.JsonSerializer.Deserialize<Mgr.Core.Equivalence.EquivalenceContract>(
            File.ReadAllText(Path.Combine(_dir, "contrat-equivalence.json")), new System.Text.Json.JsonSerializerOptions(Mgr.Core.Import.ImportWriter.Json))!;
        Assert.True(Mgr.Core.Equivalence.EquivalenceContractBuilder.VerifyHash(c));
        Assert.Equal(Mgr.Core.Hashing.Sha256File.Of(TestData.CorpusSt), c.Identity.SourceSha256);
        Assert.Equal(Program.ExitImportError, Run("contract", Path.Combine(_dir, "absent.L5X")).Code);
    }
}

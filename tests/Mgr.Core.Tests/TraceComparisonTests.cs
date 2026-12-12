using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mgr.Cli;

namespace Mgr.Core.Tests;

public sealed class TraceComparisonTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("mgr-traces-");

    private const string Source = """
        {
          "version": 1,
          "scenario": "inversion-fictive",
          "periodMs": 100,
          "origin": { "execution": "SYNTHETIQUE", "toolVersion": "jeu-source-1" },
          "cycles": [
            { "cycle": 0, "inputs": { "Demande": false }, "observables": { "Compteur": -2147483648, "Relais": true } },
            { "cycle": 1, "inputs": { "Demande": true }, "observables": { "Compteur": 2147483647, "Relais": false } }
          ]
        }
        """;

    public void Dispose() => _temp.Delete(recursive: true);

    [Fact]
    [Trait("Exigence", "EX-TST-02")]
    [Trait("Exigence", "EX-VND-04")]
    public void Traces_identiques_malgre_ordre_des_champs_et_bom_produisent_un_constat_borne()
    {
        const string reordered = """{ "Relais": true, "Compteur": -2147483648 }""";
        var target = Source.Replace("""{ "Compteur": -2147483648, "Relais": true }""", reordered)
            .Replace("jeu-source-1", "jeu-cible-1");
        var result = Compare(Source, target, targetBom: true);

        Assert.Equal(Program.ExitOk, result.Code);
        using var report = JsonDocument.Parse(result.Output);
        var data = report.RootElement;
        Assert.Equal("AUCUN_ÉCART_OBSERVÉ", data.GetProperty("status").GetString());
        Assert.False(data.TryGetProperty("firstDifference", out _));
        Assert.Equal(2, data.GetProperty("cycleCount").GetInt32());
        Assert.Equal(2, data.GetProperty("observableCount").GetInt32());
        Assert.Equal("jeu-cible-1", data.GetProperty("target").GetProperty("toolVersion").GetString());
        byte[] raw = File.ReadAllBytes(Path.Combine(_temp.FullName, "target.json"));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(raw)),
            data.GetProperty("target").GetProperty("file").GetProperty("sha256").GetString());
        Assert.Equal(result.Output, Compare(Source, target, targetBom: true).Output);
    }

    [Fact]
    [Trait("Exigence", "EX-DIA-01")]
    public void Valeur_mutante_localisee_au_premier_cycle_et_a_la_premiere_observable()
    {
        var target = Source.Replace("-2147483648", "-2147483647")
            .Replace("\"Relais\": true", "\"Relais\": false")
            .Replace("\"Compteur\": 2147483647", "\"Compteur\": 42");
        var result = Compare(Source, target);

        Assert.Equal(Program.ExitTraceDifference, result.Code);
        using var json = JsonDocument.Parse(result.Output);
        var report = json.RootElement;
        Assert.Equal("DIVERGENCE_DÉMONTRÉE", report.GetProperty("status").GetString());
        var first = report.GetProperty("firstDifference");
        Assert.Equal(0, first.GetProperty("cycle").GetInt32());
        Assert.Equal("Compteur", first.GetProperty("observable").GetString());
        Assert.Equal(int.MinValue, first.GetProperty("source").GetInt32());
        Assert.Equal(int.MinValue + 1, first.GetProperty("target").GetInt32());
        Assert.False(first.GetProperty("inputs").GetProperty("Demande").GetBoolean());
    }

    [Theory]
    [Trait("Exigence", "EX-TST-02")]
    [InlineData("inversion-fictive", "autre", "même scénario")]
    [InlineData("\"periodMs\": 100", "\"periodMs\": 200", "périodes déclarées diffèrent")]
    [InlineData("\"cycle\": 1", "\"cycle\": 2", "Numéro inattendu")]
    [InlineData("\"Demande\": true", "\"Demande\": false", "Entrée Demande différente au cycle 1")]
    [InlineData("\"Relais\": false", "\"Relais\": 0", "type différent pour Relais")]
    [InlineData("\"Compteur\": 2147483647", "\"Compteur\": 2147483648", "entier signé sur 32 bits")]
    [InlineData("\"Relais\": false", "\"Relais\": false, \"Relais\": true", "NON_EXÉCUTÉ")]
    [InlineData("inversion-fictive", @"\uD800", "NON_EXÉCUTÉ")]
    public void Traces_incomparables_ne_produisent_pas_de_verdict(string find, string replace, string diagnostic)
    {
        // La première divergence d’observable ne doit pas masquer une entrée différente plus tard.
        string target = Source.Replace("-2147483648", "-1").Replace(find, replace);
        var result = Compare(Source, target);

        Assert.Equal(Program.ExitImportError, result.Code);
        Assert.Empty(result.Output);
        Assert.Contains(diagnostic, result.Error);
    }

    [Fact]
    [Trait("Exigence", "EX-TST-02")]
    public void Trace_vide_ou_plus_courte_refusee()
    {
        using var source = JsonDocument.Parse(Source);
        var cycles = source.RootElement.GetProperty("cycles");
        foreach (var samples in new[] { "[]", "[" + cycles[0].GetRawText() + "]" })
        {
            string target = Source.Replace(cycles.GetRawText(), samples);
            var result = Compare(Source, target);
            Assert.Equal(Program.ExitImportError, result.Code);
            Assert.Empty(result.Output);
            Assert.Contains("NON_EXÉCUTÉ", result.Error);
        }
    }

    [Fact]
    public void Argument_de_chemin_vide_refuse()
    {
        Assert.Equal(Program.ExitUsage,
            Program.Run(["comparer-traces", "", "cible.json"], TextWriter.Null, TextWriter.Null));
    }

    private (int Code, string Output, string Error) Compare(string source, string target, bool targetBom = false)
    {
        string left = Path.Combine(_temp.FullName, "source.json");
        string right = Path.Combine(_temp.FullName, "target.json");
        File.WriteAllText(left, source);
        File.WriteAllText(right, target, new UTF8Encoding(encoderShouldEmitUTF8Identifier: targetBom));
        using var output = new StringWriter();
        using var error = new StringWriter();
        int code = Program.Run(["comparer-traces", left, right], output, error);
        return (code, output.ToString(), error.ToString());
    }
}

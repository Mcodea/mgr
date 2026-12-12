using System.Text.Json;
using Mgr.Cli;
using Mgr.Core.Hashing;

namespace Mgr.Core.Tests;

public sealed class StReplayTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("mgr-replay-");

    private const string Scenario = """
        {
          "version": 1, "scenario": "memoire", "periodMs": 10,
          "program": "P", "routine": "R", "initial": { "Compteur": 10 },
          "observables": ["Compteur"],
          "inputs": [{ "Demande": true, "Pas": 2 }, { "Demande": false, "Pas": 3 }, { "Demande": true, "Pas": 4 }]
        }
        """;
    private const string Logic = "IF Demande THEN Compteur := Compteur + Pas; END_IF;";
    private static readonly string Tags = TestData.Tag("Compteur", "DINT") + TestData.Tag("Pas", "DINT") + TestData.Tag("Demande", "BOOL");

    public void Dispose() => _temp.Delete(recursive: true);

    [Fact]
    [Trait("Exigence", "EX-TST-02")]
    [Trait("Exigence", "EX-VND-04")]
    public void La_trace_conserve_l_etat_entre_les_cycles_et_les_empreintes_de_rejeu()
    {
        var replay = Replay(Scenario, Logic);
        Assert.True(replay.Code == Program.ExitOk, replay.Error);
        using var report = JsonDocument.Parse(replay.Output);
        var data = report.RootElement;
        var cycles = data.GetProperty("cycles").EnumerateArray().ToArray();
        Assert.Equal([12, 12, 16], cycles.Select(c => c.GetProperty("observables").GetProperty("Compteur").GetInt32()));
        Assert.Equal([0, 1, 2], cycles.Select(c => c.GetProperty("cycle").GetInt32()));
        var origin = data.GetProperty("origin");
        Assert.Equal("INTERPRETEUR_INTERNE", origin.GetProperty("execution").GetString());
        var provenance = origin.GetProperty("replay");
        Assert.Equal(Sha256File.Of(Path.Combine(_temp.FullName, "source.L5X")), provenance.GetProperty("projectSha256").GetString());
        Assert.Equal(Sha256File.Of(Path.Combine(_temp.FullName, "scenario.json")), provenance.GetProperty("scenarioSha256").GetString());
        Assert.Equal("R", provenance.GetProperty("routine").GetString());
        Assert.Equal(replay.Output, Replay(Scenario, Logic).Output);
    }

    [Fact]
    [Trait("Exigence", "EX-DIA-01")]
    public void Une_trace_du_rejeu_est_comparable_a_un_oracle_explicite_et_revele_une_mutation()
    {
        string corpus = Path.Combine(TestData.RepoRoot, "corpus", "synthetique", "j3-traces");
        var replay = Run("rejouer-st", Path.Combine(corpus, "Inversion_Fictive.L5X"), Path.Combine(corpus, "scenario-inversion.json"));
        Assert.True(replay.Code == Program.ExitOk, replay.Error);
        string trace = Path.Combine(_temp.FullName, "rejeu.json");
        File.WriteAllText(trace, replay.Output);

        var comparison = Run("comparer-traces", trace, Path.Combine(corpus, "source.json"));
        Assert.True(comparison.Code == Program.ExitOk, comparison.Error);
        using var equal = JsonDocument.Parse(comparison.Output);
        Assert.Equal("AUCUN_ÉCART_OBSERVÉ", equal.RootElement.GetProperty("status").GetString());
        Assert.Equal("Principal", equal.RootElement.GetProperty("source").GetProperty("replay").GetProperty("routine").GetString());

        comparison = Run("comparer-traces", trace, Path.Combine(corpus, "cible-mutee.json"));
        Assert.Equal(Program.ExitTraceDifference, comparison.Code);
        using var different = JsonDocument.Parse(comparison.Output);
        var diff = different.RootElement.GetProperty("firstDifference");
        Assert.Equal(1, diff.GetProperty("cycle").GetInt32());
        Assert.Equal("Relais", diff.GetProperty("observable").GetString());
        Assert.False(diff.GetProperty("source").GetBoolean());
        Assert.True(diff.GetProperty("target").GetBoolean());
    }

    [Theory]
    [Trait("Exigence", "R-08")]
    [InlineData("\"Pas\": 4", "\"Pas\": true", "type différent pour Pas")]
    [InlineData("\"Compteur\": 10", "\"Compteur\": false", "incompatible")]
    [InlineData("\"Compteur\": 10", "\"compteur\": 10", "nom exact")]
    [InlineData("\"routine\": \"R\"", "\"routine\": \"Absente\"", "entièrement analysée")]
    [InlineData("\"initial\": { \"Compteur\": 10 }", "\"initial\": {}", "LECTURE_NON_INITIALISEE")]
    public void Un_scenario_ambigu_ou_incomplet_ne_produit_pas_de_trace(string find, string replace, string error)
    {
        var result = Replay(Scenario.Replace(find, replace), Logic);
        Assert.Equal(Program.ExitImportError, result.Code);
        Assert.Empty(result.Output);
        Assert.Contains(error, result.Error);
    }

    [Fact]
    [Trait("Exigence", "EX-QUA-02")]
    public void Une_hypothese_apres_un_cycle_reussi_invalide_egalement_le_prefixe()
    {
        const string conditional = "IF NOT Demande THEN Compteur := Compteur + Pas; END_IF;";
        var result = Replay(Scenario.Replace(", \"Pas\": 2", "").Replace(", \"Pas\": 3", "").Replace(", \"Pas\": 4", ""), conditional);
        Assert.Equal(Program.ExitImportError, result.Code);
        Assert.Empty(result.Output);
        Assert.Contains("Cycle 1", result.Error);
        Assert.Contains("LECTURE_NON_INITIALISEE:Pas", result.Error);
    }

    [Fact]
    [Trait("Exigence", "R-08")]
    public void Un_tableau_ne_peut_pas_etre_initialise_ou_observe_comme_un_scalaire()
    {
        var result = Replay(Scenario, "Relais := NOT Demande;",
            Tags.Replace(TestData.Tag("Compteur", "DINT"), TestData.Tag("Compteur", "DINT", "3")) + TestData.Tag("Relais", "BOOL"));
        Assert.Equal(Program.ExitImportError, result.Code);
        Assert.Empty(result.Output);
        Assert.Contains("Variable Compteur introuvable ou non prise en charge", result.Error);
    }

    [Theory]
    [Trait("Exigence", "R-08")]
    [InlineData("", "non vide")]
    [InlineData("<STContent><ExtensionInconnue/></STContent>", "élément inconnu")]
    public void Une_routine_vide_ou_avec_extension_inconnue_est_refusee(string content, string diagnostic)
    {
        string xml = $"<Programs><Program Name=\"P\"><Tags>{Tags}</Tags><Routines><Routine Name=\"R\" Type=\"ST\">{content}</Routine></Routines></Program></Programs>";
        var result = Replay(Scenario, TestData.L5x(xml));
        Assert.Equal(Program.ExitImportError, result.Code);
        Assert.Empty(result.Output);
        Assert.Contains(diagnostic, result.Error);
    }

    private (int Code, string Output, string Error) Replay(string scenario, string logic, string? tags = null) =>
        Replay(scenario, TestData.StProgram(tags ?? Tags, logic));

    private (int Code, string Output, string Error) Replay(string scenario, byte[] program)
    {
        var source = Path.Combine(_temp.FullName, "source.L5X");
        var input = Path.Combine(_temp.FullName, "scenario.json");
        File.WriteAllBytes(source, program);
        File.WriteAllText(input, scenario);
        return Run("rejouer-st", source, input);
    }

    private static (int Code, string Output, string Error) Run(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int code = Program.Run(args, output, error);
        return (code, output.ToString(), error.ToString());
    }
}

using System.Security.Cryptography;
using System.Text.Json;
using Mgr.Cli;

namespace Mgr.Core.Tests;

public sealed class TargetPlanTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("mgr-plan-");

    public void Dispose() => _temp.Delete(recursive: true);

    private byte[] WritePlan(string source, string folder)
    {
        string output = Path.Combine(_temp.FullName, folder);
        using var errors = new StringWriter();
        int result = Program.Run(["plan-cible", source, "--sortie", output], TextWriter.Null, errors);
        Assert.True(result == Program.ExitOk, errors.ToString());
        string file = Assert.Single(Directory.GetFiles(output, "*", SearchOption.AllDirectories));
        Assert.Equal("plan-cible.json", Path.GetFileName(file));
        return File.ReadAllBytes(file);
    }

    [Fact]
    [Trait("Exigence", "EX-IR-03")]
    [Trait("Exigence", "EX-CNV-02")]
    public void Le_plan_ST_est_reproductible_localise_les_appels_et_ne_genere_pas_de_programme()
    {
        byte[] first = WritePlan(TestData.CorpusSt, "a");
        Assert.Equal(first, WritePlan(TestData.CorpusSt, "b"));
        using var json = JsonDocument.Parse(first);
        var plan = json.RootElement;
        string digest = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(TestData.CorpusSt)));
        Assert.Equal(digest, plan.GetProperty("source").GetProperty("sha256").GetString());
        Assert.Equal("BLOQUE", plan.GetProperty("status").GetString());

        var calls = plan.GetProperty("stCalls").EnumerateArray().ToArray();
        Assert.Equal(3, calls.Length);
        Assert.All(calls, c => Assert.Equal("NON_MIGRABLE_AUTOMATIQUEMENT", c.GetProperty("status").GetString()));
        var timer = Assert.Single(calls, c => c.GetProperty("name").GetString() == "TONR");
        Assert.Equal("INSTRUCTION", timer.GetProperty("kind").GetString());
        var src = timer.GetProperty("src");
        Assert.Equal("Program:Pompage", src.GetProperty("container").GetString());
        Assert.Equal("Principal", src.GetProperty("routine").GetString());
        Assert.Equal(3, src.GetProperty("line").GetInt32());
        Assert.Equal(1, src.GetProperty("column").GetInt32());
        Assert.Contains(timer.GetProperty("sourceReferences").EnumerateArray(), r =>
            r.GetString()!.Contains("RM018B", StringComparison.Ordinal) && r.GetString()!.Contains("132", StringComparison.Ordinal));

        var aoi = Assert.Single(calls, c => c.GetProperty("name").GetString() == "AOI_Echelle");
        Assert.Equal("AOI", aoi.GetProperty("kind").GetString());
        Assert.Empty(aoi.GetProperty("sourceReferences").EnumerateArray());
        var conversion = Assert.Single(calls, c => c.GetProperty("name").GetString() == "DINT_TO_REAL");
        Assert.Equal("AOI:AOI_Echelle", conversion.GetProperty("src").GetProperty("container").GetString());
        Assert.Contains(plan.GetProperty("sourceDiagnostics").EnumerateArray(), d => d.GetProperty("code").GetString() == "IR-TYP-07");

        var structure = plan.GetProperty("sourceStructure");
        Assert.Contains(structure.GetProperty("types").EnumerateArray(), t => t.GetProperty("name").GetString() == "UDT_Pompe");
        Assert.Contains(structure.GetProperty("globals").EnumerateArray(), t => t.GetProperty("name").GetString() == "P101");
        Assert.Contains(structure.GetProperty("tasks").EnumerateArray(), t => t.GetProperty("name").GetString() == "Tache_100ms");
    }

    [Fact]
    [Trait("Exigence", "R-08")]
    public void Chaque_occurrence_inconnue_reste_localisee_meme_dans_un_indice_ou_un_argument()
    {
        string[] lines = [
            "IF ProbeCondition() THEN",
            "  T[ProbeIndex()] := ProbeOuter(ProbeInner()) + ProbeInner();",
            "END_IF;",
        ];
        string file = Path.Combine(_temp.FullName, "imbrique.L5X");
        File.WriteAllBytes(file, TestData.StProgram(TestData.Tag("T", "DINT", "4"), lines));
        using var json = JsonDocument.Parse(WritePlan(file, "nested"));
        var calls = json.RootElement.GetProperty("stCalls").EnumerateArray().ToArray();
        Assert.All(calls, c =>
        {
            Assert.Equal("INCONNU", c.GetProperty("kind").GetString());
            Assert.Equal("NON_MIGRABLE_AUTOMATIQUEMENT", c.GetProperty("status").GetString());
            Assert.Empty(c.GetProperty("sourceReferences").EnumerateArray());
        });
        var positions = calls.Select(c =>
        {
            var src = c.GetProperty("src");
            return (Name: c.GetProperty("name").GetString(), Line: src.GetProperty("line").GetInt32(), Col: src.GetProperty("column").GetInt32());
        }).OrderBy(p => p.Line).ThenBy(p => p.Col).ToArray();
        Assert.Equal([("ProbeCondition", 0, 4), ("ProbeIndex", 1, 5), ("ProbeOuter", 1, 22),
            ("ProbeInner", 1, 33), ("ProbeInner", 1, 49)], positions);
    }

    [Fact]
    [Trait("Exigence", "R-08")]
    public void Une_routine_ladder_garde_son_diagnostic_et_son_exclusion_du_parcours_ST()
    {
        string corpus = Path.Combine(TestData.RepoRoot, "corpus", "synthetique", "j4-rll", "Projet_RLL_Fictif.L5X");
        using var json = JsonDocument.Parse(WritePlan(corpus, "ladder"));
        var plan = json.RootElement;
        Assert.Equal("BLOQUE", plan.GetProperty("status").GetString());
        Assert.Empty(plan.GetProperty("stCalls").EnumerateArray());
        Assert.Contains(plan.GetProperty("sourceDiagnostics").EnumerateArray(), d => d.GetProperty("code").GetString() == "IR-RLL-09");
        var routines = Assert.Single(plan.GetProperty("sourceStructure").GetProperty("programs").EnumerateArray())
            .GetProperty("routines").EnumerateArray().ToArray();
        Assert.Equal(2, routines.Length);
        Assert.All(routines, r => Assert.Equal("RLL", r.GetProperty("language").GetString()));
        foreach (var routine in routines)
            Assert.Contains(plan.GetProperty("issues").EnumerateArray(), issue =>
                issue.GetProperty("code").GetString() == "PLAN-LANG" && issue.GetProperty("container").GetString() == "Program:Convoyeur"
                && issue.GetProperty("routine").GetString() == routine.GetProperty("name").GetString());
    }

    [Fact]
    [Trait("Exigence", "R-08")]
    public void Une_ligne_ST_illisible_est_localisee_et_conservee_dans_le_plan()
    {
        string file = Path.Combine(_temp.FullName, "partiel.L5X");
        File.WriteAllBytes(file, TestData.StProgram(TestData.Tag("x", "DINT"), "x := 1;", "x := ;", "x := 2;"));
        using var json = JsonDocument.Parse(WritePlan(file, "partiel"));
        var plan = json.RootElement;
        Assert.Equal("BLOQUE", plan.GetProperty("status").GetString());
        var issue = Assert.Single(plan.GetProperty("issues").EnumerateArray(), i => i.GetProperty("code").GetString() == "PLAN-INCONNU");
        Assert.Equal("x :=", issue.GetProperty("sourceText").GetString());
        Assert.Equal(1, issue.GetProperty("src").GetProperty("line").GetInt32());
        Assert.Equal("R", issue.GetProperty("routine").GetString());
        Assert.Contains(plan.GetProperty("sourceDiagnostics").EnumerateArray(), d => d.GetProperty("code").GetString() == "IR-ST-01");
    }

    [Fact]
    [Trait("Exigence", "EX-IR-03")]
    public void Un_lien_symbolique_utilise_comme_source_ne_peut_pas_etre_remplace_par_le_plan()
    {
        if (!OperatingSystem.IsLinux()) return;
        string original = Path.Combine(_temp.FullName, "original.L5X");
        byte[] content = File.ReadAllBytes(TestData.CorpusSt);
        File.WriteAllBytes(original, content);
        string link = Path.Combine(_temp.FullName, "plan-cible.json");
        File.CreateSymbolicLink(link, original);

        Assert.NotEqual(Program.ExitOk, Program.Run(["plan-cible", link, "--sortie", _temp.FullName], TextWriter.Null, TextWriter.Null));
        Assert.Equal(original, File.ResolveLinkTarget(link, returnFinalTarget: true)?.FullName);
        Assert.Equal(content, File.ReadAllBytes(original));
    }

    [Fact]
    [Trait("Exigence", "EX-IR-03")]
    public void La_commande_refuse_de_remplacer_la_source_par_le_plan()
    {
        string path = Path.Combine(_temp.FullName, "plan-cible.json");
        byte[] original = File.ReadAllBytes(TestData.CorpusSt);
        File.WriteAllBytes(path, original);
        Assert.NotEqual(Program.ExitOk, Program.Run(["plan-cible", path, "--sortie", _temp.FullName], TextWriter.Null, TextWriter.Null));
        Assert.Equal(original, File.ReadAllBytes(path));
    }
}

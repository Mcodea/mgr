using System.Text;
using Mgr.Core.Adapters;
using Mgr.Core.Import;
using Mgr.Core.Inventory;
using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

/// <summary>R-09 / EX-ARC-04 (amorce) : le noyau ne dépend d'aucune famille constructeur et choisit par capacités.</summary>
[Trait("Exigence", "R-09")]
[Trait("Exigence", "EX-ARC-01")]
[Trait("Exigence", "EX-ARC-03")]
[Trait("Exigence", "EX-ARC-04")]
public class ArchitectureTests
{
    [Fact]
    public void Le_noyau_ne_reference_aucun_adaptateur()
    {
        var refs = typeof(ImportService).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToList();
        Assert.DoesNotContain(refs, r => r!.StartsWith("Mgr.Adapters", StringComparison.Ordinal));
    }

    [Fact]
    public void Le_noyau_ne_contient_aucun_type_nomme_d_apres_un_constructeur()
    {
        var vendors = new[] { "Logix", "Rockwell", "Schneider", "Modicon", "L5x", "Xef", "Siemens" };
        var types = typeof(ImportService).Assembly.GetTypes().Select(t => t.FullName!);
        Assert.DoesNotContain(types, t => vendors.Any(v => t.Contains(v, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Séparation moteur de migration / moyens de vérification : l'interpréteur (Exec) et l'émetteur neutre (Gen) ne sont référencés par aucun autre dossier du noyau.</summary>
    [Fact]
    public void Le_moteur_de_migration_ne_depend_pas_des_moyens_de_verification()
    {
        string core = Path.Combine(TestData.RepoRoot, "src", "Mgr.Core");
        var offenders = Directory.EnumerateFiles(core, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}Exec{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}Gen{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("Mgr.Core.Exec", StringComparison.Ordinal))
            .ToList();
        Assert.Empty(offenders);
        string cli = Path.Combine(TestData.RepoRoot, "src", "Mgr.Adapters.Logix");
        Assert.DoesNotContain(Directory.EnumerateFiles(cli, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("obj")), f => File.ReadAllText(f).Contains("Mgr.Core.Exec", StringComparison.Ordinal));
    }

    /// <summary>Adaptateur fictif de test (pas un vrai format) : vérifie la sélection par capacités.</summary>
    private sealed class FakeAdapter(string magic) : ISourceAdapter
    {
        public AdapterCapabilities Capabilities { get; } = new("Fictif-" + magic, "0", ["FAUX"], [], [], "aucun");
        public bool CanRead(ReadOnlySpan<byte> head) => Encoding.ASCII.GetString(head).StartsWith(magic, StringComparison.Ordinal);
        public AdapterImportResult Import(byte[] content, string displayPath) =>
            new(new IrProject("0", Capabilities.Family, "c", null, null, [], [], [], [], [], []), new Inventory.Inventory([], []));
    }

    [Fact]
    public void Selection_de_l_adaptateur_par_capacite_et_refus_si_ambigu()
    {
        var svc = new ImportService([new FakeAdapter("AAA"), new FakeAdapter("BBB")]);
        Assert.Equal("Fictif-BBB", svc.Import(Encoding.ASCII.GetBytes("BBB..."), "f").Ir.SourceFamily);
        var ambiguous = new ImportService([new FakeAdapter("AA"), new FakeAdapter("A")]);
        Assert.Throws<ImportException>(() => ambiguous.Import(Encoding.ASCII.GetBytes("AAA"), "f"));
    }
}

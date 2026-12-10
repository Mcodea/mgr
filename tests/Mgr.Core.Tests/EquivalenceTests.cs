using System.Text.Json;
using Mgr.Adapters.Logix;
using Mgr.Core.Equivalence;
using Mgr.Core.Import;

namespace Mgr.Core.Tests;

[Trait("Exigence", "EX-EQV-01")]
[Trait("Exigence", "EX-EQV-05")]
[Trait("Exigence", "EX-EQV-04")]
[Trait("Exigence", "EX-VAL-06")]
public class EquivalenceTests
{
    private static ImportOutcome Corpus(string path) => new ImportService([new LogixL5xAdapter()]).ImportFile(path);
    private static ImportOutcome Imp(byte[] l5x) => new ImportService([new LogixL5xAdapter()]).Import(l5x, "t.L5X");

    private static (int Reads, int Writes) Count(AccessAnalysis a, string variable) =>
        (a.Facts.Count(f => f.Variable == variable && f.Access == AccessKind.Read), a.Facts.Count(f => f.Variable == variable && f.Access == AccessKind.Write));

    // Comptages établis À LA MAIN à partir du texte du corpus ST (et non par l'outil).
    [Theory]
    [InlineData("Program:Pompage/Compteur", 1, 2)]
    [InlineData("Program:Pompage/Demande", 2, 0)]
    [InlineData("Program:Pompage/Tempo_Demarrage", 1, 2)]
    [InlineData("Controller/P101", 5, 3)]
    [InlineData("Controller/Capteur_Brut", 1, 0)]
    [InlineData("Program:Pompage/Echelle_1", 0, 1)]
    [InlineData("AOI:AOI_Echelle/Brut", 1, 0)]
    [InlineData("AOI:AOI_Echelle/Mesure", 0, 1)]
    [InlineData("AOI:AOI_Echelle/Gain", 1, 0)]
    public void Acces_ST_du_corpus_conformes_au_comptage_manuel(string variable, int reads, int writes)
    {
        var a = Corpus(TestData.CorpusSt).Accesses!;
        Assert.Equal((reads, writes), Count(a, variable));
    }

    [Fact]
    public void Appels_d_instruction_et_d_AOI_en_statement_sont_non_specifies_jamais_devines()
    {
        var a = Corpus(TestData.CorpusSt).Accesses!;
        Assert.Contains(a.Unspecified, u => u.Element == "INSTRUCTION:TONR" && u.Occurrences == 1);
        Assert.Contains(a.Unspecified, u => u.Element == "AOI:AOI_Echelle" && u.Occurrences == 1);
        // Les arguments de ces appels ne sont pas comptés comme lus : « Capteur_Brut » n'est lu qu'à la ligne 5.
        Assert.Equal(1, Count(a, "Controller/Capteur_Brut").Reads);
    }

    [Fact]
    public void Acces_RLL_XIC_XIO_lecture_OTE_OTL_OTU_ecriture_reste_non_specifie()
    {
        var a = Corpus(RllTests.CorpusRll).Accesses!;
        Assert.Equal((2, 3), Count(a, "Controller/Moteur"));          // XIC(Moteur) ×2 ; OTE + OTL + OTU
        Assert.Equal((1, 0), Count(a, "Controller/Bouton_Marche"));
        Assert.Equal((1, 0), Count(a, "Controller/Bouton_Arret"));
        Assert.Equal((0, 0), Count(a, "Controller/Consigne"));          // MOV/GRT : rôles non spécifiés → rien de déclaré
        Assert.Contains(a.Unspecified, u => u.Element == "RLL:MOV" && u.Occurrences == 1);
        Assert.Contains(a.Unspecified, u => u.Element == "RLL:TON" && u.Occurrences == 1);
        Assert.Contains(a.Unspecified, u => u.Element == "RLL:JSR");
    }

    [Fact]
    public void Acces_FBD_IRef_lecture_ORef_ecriture_litteral_ignore()
    {
        var a = Corpus(FbdTests.CorpusFbd).Accesses!;
        Assert.Equal((1, 0), Count(a, "Controller/Demande"));
        Assert.Equal((0, 1), Count(a, "Controller/Pompe_On"));
        Assert.Equal((1, 0), Count(a, "Controller/Niveau_A"));
        Assert.Equal((0, 1), Count(a, "Controller/Niveau_Somme"));
        Assert.DoesNotContain(a.Facts, f => f.Variable.Contains("5000"));   // littéral : pas une variable
        Assert.Contains(a.Unspecified, u => u.Element == "FBD:TONR");
    }

    [Fact]
    public void Indices_de_tableau_comptent_comme_lectures_et_chemin_generique()
    {
        var o = Imp(TestData.StProgram(TestData.Tag("t", "DINT", "5") + TestData.Tag("i", "DINT"), "t[i] := 1;"));
        var a = o.Accesses!;
        Assert.Contains(a.Facts, f => f.Variable == "Program:P/t" && f.Path == "t[*]" && f.Access == AccessKind.Write);
        Assert.Contains(a.Facts, f => f.Variable == "Program:P/i" && f.Access == AccessKind.Read);
    }

    [Fact]
    public void Contrat_deterministe_hash_verifiable_et_falsification_detectee()
    {
        var c1 = EquivalenceContractBuilder.Build(Corpus(TestData.CorpusSt));
        var c2 = EquivalenceContractBuilder.Build(Corpus(TestData.CorpusSt));
        Assert.Equal(c1.Hash, c2.Hash);
        Assert.Equal(JsonSerializer.Serialize(c1), JsonSerializer.Serialize(c2));
        Assert.True(EquivalenceContractBuilder.VerifyHash(c1));
        // Falsification : changer une variable ou un élément invalide l'empreinte.
        Assert.False(EquivalenceContractBuilder.VerifyHash(c1 with { Items = c1.Items.Skip(1).ToList() }));
        Assert.False(EquivalenceContractBuilder.VerifyHash(c1 with { Variables = c1.Variables.Take(1).ToList() }));
        // L'approbation n'entre pas dans l'empreinte (elle est posée après figeage).
        Assert.True(EquivalenceContractBuilder.VerifyHash(c1 with { Approval = new ContractApproval("x", "y", "z") }));
    }

    [Fact]
    public void Le_hash_depend_du_source_et_change_si_le_source_change()
    {
        var original = File.ReadAllText(TestData.CorpusSt);
        var modified = original.Replace("Compteur := 0;", "Compteur := 1;");
        Assert.NotEqual(original, modified);
        var h1 = EquivalenceContractBuilder.Build(Imp(System.Text.Encoding.UTF8.GetBytes(original))).Hash;
        var h2 = EquivalenceContractBuilder.Build(Imp(System.Text.Encoding.UTF8.GetBytes(modified))).Hash;
        Assert.NotEqual(h1, h2);
    }

    [Fact]
    public void Aucune_valeur_inventee_brouillon_non_approuve_verdict_inconditionnel_interdit()
    {
        var c = EquivalenceContractBuilder.Build(Corpus(TestData.CorpusSt));
        Assert.Equal(EquivalenceContractBuilder.StatusDraft, c.Status);
        Assert.Contains("RELECTURE INDEPENDANTE", c.ReviewStatus);
        Assert.Null(c.Approval);
        Assert.False(c.UnconditionalVerdictAllowed);
        Assert.All(c.Items.Where(i => i.Status != ItemStatus.Derived), i => Assert.Null(i.Value));
        // Horizon et tolérances : jamais de chiffre proposé (EX-VAL-06).
        Assert.Equal(ItemStatus.ToDecide, c.Items.Single(i => i.Id == "EQV-HOR-01").Status);
        Assert.Equal(ItemStatus.ToDecide, c.Items.Single(i => i.Id == "EQV-TOL-01").Status);
        Assert.All(c.Variables, v => Assert.Equal("INCONNU", v.Role));
        // Alias : accès non rattachés à la cible, déclaré explicitement.
        var alias = c.Items.Single(i => i.Id == "EQV-ALI-01");
        Assert.Contains("Debit_P101→P101.Debit", alias.Basis);
        Assert.Equal(c.Identity.SourceSha256, Corpus(TestData.CorpusSt).Source.Sha256);
    }

    [Fact]
    public void Anomalies_du_source_et_routines_incompletes_declarees_dans_le_contrat()
    {
        var o = Imp(TestData.StProgram(TestData.Tag("a", "DINT"), "a := inconnu;"));
        var c = EquivalenceContractBuilder.Build(o);
        Assert.Contains(c.Items, i => i.Id == "EQV-SRC-01" && i.Status == ItemStatus.Undetermined);
        Assert.Contains(c.Items, i => i.Id == "EQV-COV-01" && i.Basis.Contains("PARTIELLE"));
        Assert.Contains(c.Items, i => i.Id == "EQV-REF-01");
    }

    [Fact]
    public void Contrat_independant_de_la_cible_et_du_constructeur_dans_le_noyau()
    {
        var json = JsonSerializer.Serialize(EquivalenceContractBuilder.Build(Corpus(TestData.CorpusSt)));
        foreach (var forbidden in new[] { "Modicon", "M580", "Control Expert", "XEF", "Schneider" })
            Assert.DoesNotContain(forbidden, json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Sans_analyse_d_acces_le_contrat_est_refuse()
    {
        var o = Corpus(TestData.CorpusSt) with { Accesses = null };
        Assert.Throws<InvalidOperationException>(() => EquivalenceContractBuilder.Build(o));
    }
}

[Trait("Exigence", "EX-EQV-01")]
public class AccessReliabilityTests
{
    private static ImportOutcome Imp(byte[] l5x) => new ImportService([new LogixL5xAdapter()]).Import(l5x, "t.L5X");

    [Fact]
    public void Instruction_a_valeur_de_retour_ne_declare_aucune_lecture_son_role_depend_d_un_catalogue_non_verifie()
    {
        var o = Imp(TestData.StProgram(TestData.Tag("x", "REAL") + TestData.Tag("y", "REAL"), "y := ABS(x);"));
        Assert.Equal(0, o.Accesses!.Facts.Count(f => f.Variable == "Program:P/x"));
        Assert.Contains(o.Accesses.Unspecified, u => u.Element == "INSTRUCTION:ABS");
        Assert.Equal(1, o.Accesses.Facts.Count(f => f.Variable == "Program:P/y" && f.Access == AccessKind.Write));
    }

    [Fact]
    public void Conversion_X_TO_Y_lit_ses_arguments()
    {
        var o = Imp(TestData.StProgram(TestData.Tag("x", "DINT") + TestData.Tag("y", "REAL"), "y := DINT_TO_REAL(x);"));
        Assert.Equal(1, o.Accesses!.Facts.Count(f => f.Variable == "Program:P/x" && f.Access == AccessKind.Read));
    }

    [Fact]
    public void Comptages_declares_bornes_inferieures_des_qu_une_analyse_est_incomplete_et_exacts_sinon()
    {
        var partial = EquivalenceContractBuilder.Build(Imp(TestData.StProgram(TestData.Tag("a", "DINT"), "a := inconnu;")));
        Assert.True(partial.AccessCountsAreLowerBounds);
        var exact = EquivalenceContractBuilder.Build(Imp(TestData.StProgram(TestData.Tag("a", "DINT") + TestData.Tag("b", "DINT"), "a := b;")));
        Assert.False(exact.AccessCountsAreLowerBounds);
        Assert.Equal((1, 0), (exact.Variables.Single(v => v.Name == "b").Reads, exact.Variables.Single(v => v.Name == "b").Writes));
        // Le corpus ST contient un appel d'AOI et TONR : ses comptages sont des bornes inférieures.
        Assert.True(EquivalenceContractBuilder.Build(new ImportService([new LogixL5xAdapter()]).ImportFile(TestData.CorpusSt)).AccessCountsAreLowerBounds);
    }
}

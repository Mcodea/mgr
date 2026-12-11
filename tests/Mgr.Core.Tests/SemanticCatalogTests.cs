using Mgr.Adapters.Logix.Catalog;

namespace Mgr.Core.Tests;

/// <summary>
/// Référentiel sémantique extrait des manuels Rockwell (RM018B nov. 2026, RM006Q nov. 2026, RM003Z sept. 2024).
/// Les valeurs attendues ont été relues À LA MAIN dans le texte des manuels (pages citées) : elles contrôlent l'extraction automatique.
/// Niveau : documenté par le constructeur ; aucune qualification fonctionnelle (R-12).
/// </summary>
[Trait("Exigence", "EX-IR-04")]
public class SemanticCatalogTests
{
    private static SemanticCatalog C => SemanticCatalog.Logix;

    private static string[] Effects(SemanticExecRow row, string effect) =>
        row.Actions.SelectMany(a => a.Effects ?? []).Where(e => e.Effect == effect).Select(e => e.Target).ToArray();

    [Fact]
    public void Sources_tracees_avec_empreinte_et_origine()
    {
        Assert.Equal(3, C.Sources.Count);
        Assert.All(C.Sources, s => { Assert.Equal(64, s.Sha256Pdf.Length); Assert.False(string.IsNullOrWhiteSpace(s.Origin)); });
        Assert.Contains(C.Sources, s => s.Id == "RM003Z" && s.Origin.Contains("tiers") && s.Origin.Contains("authenticité"));
        Assert.Contains(C.Sources, s => s.Id == "RM018B" && s.Edition.Contains("November 2026"));
    }

    [Fact]
    public void TON_prescan_postscan_et_etats_internes_conformes_au_manuel_RM018B_p127_130()
    {
        var ed = SemanticCatalog.Edition(C.Find("TON")!, "RM018B")!;
        Assert.Equal(127, ed.Page);
        Assert.Equal("No", ed.MathFlags);
        foreach (var cond in new[] { "Prescan", "Postscan" })
        {
            var row = Assert.Single(SemanticCatalog.ExecutionRows(ed, "Ladder Diagram", cond));
            Assert.Equal(new[] { ".EN", ".TT", ".DN" }, Effects(row, "mise_a_faux"));
            Assert.Equal(new[] { ".ACC" }, Effects(row, "mise_a_zero"));
        }
        var rungTrue = Assert.Single(SemanticCatalog.ExecutionRows(ed, "Ladder Diagram", "Rung-condition-in is true"));
        Assert.Contains(rungTrue.Actions, a => a.Code == "sortie_rung_egale_entree_rung");
        var rungFalse = Assert.Single(SemanticCatalog.ExecutionRows(ed, "Ladder Diagram", "Rung-condition-in is false"));
        Assert.Equal(new[] { ".EN", ".TT", ".DN" }, Effects(rungFalse, "mise_a_faux"));
    }

    [Fact]
    public void TON_defauts_majeurs_et_operandes_sans_role_deduit()
    {
        var ed = SemanticCatalog.Edition(C.Find("TON")!, "RM018B")!;
        Assert.Equal(2, ed.Faults.Count);
        Assert.All(ed.Faults, f => { Assert.Equal(4, f.Type); Assert.Equal(34, f.Code); });
        Assert.Contains(ed.Faults, f => f.Condition == ".PRE < 0");
        Assert.All(C.Instructions.Values.SelectMany(v => v.Editions.Values).SelectMany(e => e.Faults),
            f => Assert.True(f.Condition is not null || f.NeedsRewording == true));
        var ops = ed.Operands["Ladder Diagram"];
        Assert.Equal(new[] { "Timer", "Preset", "Accum" }, ops.Take(3).Select(o => o.Name).ToArray());
        Assert.Equal("TIMER", ops[0].Types.Single());
        // Timer / Preset / Accum : structure et pseudo-opérandes ; la description du manuel ne les classe pas en entrée ou sortie :
        // le rôle reste indéterminé (null) plutôt que deviné.
        Assert.All(ops.Where(o => o.Name is "Timer" or "Preset" or "Accum"), o => { Assert.Null(o.Role); Assert.Null(o.RoleBasis); });
    }

    [Fact]
    public void OTE_effets_conformes_au_manuel()
    {
        var ed = SemanticCatalog.Edition(C.Find("OTE")!, "RM018B")!;
        var pre = Assert.Single(SemanticCatalog.ExecutionRows(ed, "Ladder Diagram", "Prescan"));
        Assert.Equal(new[] { "data bit" }, Effects(pre, "mise_a_faux"));
        var t = Assert.Single(SemanticCatalog.ExecutionRows(ed, "Ladder Diagram", "Rung-condition-in is true"));
        Assert.Equal(new[] { "data bit" }, Effects(t, "mise_a_vrai"));
        Assert.Single(SemanticCatalog.ExecutionRows(ed, "Ladder Diagram", "Postscan"));
    }

    [Fact]
    public void Roles_FBD_depuis_la_structure_du_manuel_et_roles_ladder_par_nom_avec_base_tracee()
    {
        var ed = SemanticCatalog.Edition(C.Find("ADD")!, "RM018B")!;
        Assert.Contains(ed.Members, m => m.Name == "EnableIn" && m.Role == "entree" && m.RoleBasis == "table_manuel");
        Assert.Contains(ed.Members, m => m.Name == "Dest" && m.Role == "sortie" && m.RoleBasis == "table_manuel");
        var ladder = ed.Operands["Ladder Diagram"];
        Assert.Contains(ladder, o => o.Name == "SourceA" && o.Role == "entree" && o.RoleBasis == "nom_operande");
        Assert.Contains(ladder, o => o.Name == "Dest" && o.Role == "sortie" && o.RoleBasis == "nom_operande");
        // Tout rôle déduit porte sa base : jamais de rôle sans base.
        Assert.All(C.Instructions.Values.SelectMany(v => v.Editions.Values).SelectMany(e => e.Operands.Values.SelectMany(x => x)),
            o => Assert.Equal(o.Role is null, o.RoleBasis is null));
    }

    [Fact]
    public void Aucune_phrase_de_manuel_dans_le_referentiel_publie_D11()
    {
        using var s = typeof(SemanticCatalog).Assembly.GetManifestResourceStream("Mgr.Adapters.Logix.Catalog.logix-semantique.json")!;
        using var r = new StreamReader(s);
        string json = r.ReadToEnd();
        Assert.DoesNotContain("\"description\"", json);
        Assert.DoesNotContain("\"texte\"", json);
        // Ni phrase type du manuel dans les actions (détection de fuite par amorces usuelles).
        foreach (var amorce in new[] { "is cleared to", "bit is set", "the instruction", "The .", "Unexpected operation" })
            Assert.DoesNotContain(amorce, json, StringComparison.Ordinal);
        // Les formules conservées sont symboliques (pas de prose) : au plus quelques mots par côté.
        foreach (var a in C.Instructions.Values.SelectMany(v => v.Editions.Values).SelectMany(e => e.Execution.Values.SelectMany(x => x)).SelectMany(x => x.Actions))
            if (a.Code == "formule") Assert.DoesNotContain(" of ", a.Formula!);
    }

    [Fact]
    public void Ancien_et_nouveau_mnemonique_resolvent_la_meme_entree_documentee()
    {
        Assert.Same(C.Find("MOVE"), C.Find("MOV"));
        Assert.Same(C.Find("EQ"), C.Find("EQU"));
        Assert.Same(C.Find("SQRT"), C.Find("SQR"));
    }

    [Fact]
    public void Instruction_non_documentee_par_les_manuels_charges_est_absente_et_non_sans_effet()
    {
        Assert.Null(C.Find("XRP"));   // aucun des manuels chargés ne la documente
        Assert.Null(C.Find("MAJ"));   // mouvement : hors manuels chargés
    }

    [Fact]
    public void Differences_entre_generations_RM003Z_vs_RM018B_signalees()
    {
        // Présentes en sept. 2024 (RM003Z) mais plus documentées dans l'édition de nov. 2026 (retrait de familles de contrôleurs, voir résumé des modifications).
        foreach (var m in new[] { "ABL", "AHL", "BPT", "TPT" })
        {
            var e = C.Find(m)!;
            Assert.True(e.Editions.ContainsKey("RM003Z"), m);
            Assert.False(e.Editions.ContainsKey("RM018B"), m);
        }
        // Nouvelles en nov. 2026.
        foreach (var m in new[] { "DTOS", "LOWER" })
        {
            var e = C.Find(m)!;
            Assert.True(e.Editions.ContainsKey("RM018B"), m);
            Assert.False(e.Editions.ContainsKey("RM003Z"), m);
        }
    }

    [Fact]
    public void Controle_croise_avec_RM014_les_ecarts_sont_marques_a_relire()
    {
        var ed = SemanticCatalog.Edition(C.Find("TON")!, "RM018B")!;
        Assert.Equal("concordant", ed.CrossCheckRm014);
        var statuses = C.Instructions.Values.Select(v => SemanticCatalog.Edition(v, "RM018B")?.CrossCheckRm014).Where(s => s is not null).ToList();
        Assert.True(statuses.Count(s => s == "concordant") >= 70);
        Assert.All(statuses.Where(s => s != "concordant" && s != "non_comparable"), s => Assert.Contains("à relire", s));
    }
}

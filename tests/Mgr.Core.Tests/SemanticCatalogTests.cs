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
            Assert.Equal(new[] { ".EN", ".TT", ".DN" }, row.Actions.Where(a => a.Effect == "mise_a_faux").Select(a => a.Target).ToArray());
            var acc = Assert.Single(row.Actions, a => a.Effect == "mise_a_zero");
            Assert.Equal(".ACC", acc.Target);
        }
        var rungTrue = Assert.Single(SemanticCatalog.ExecutionRows(ed, "Ladder Diagram", "Rung-condition-in is true"));
        Assert.Contains(rungTrue.Actions, a => a.Effect == "sortie_rung_egale_entree_rung");
        var rungFalse = Assert.Single(SemanticCatalog.ExecutionRows(ed, "Ladder Diagram", "Rung-condition-in is false"));
        Assert.Equal(new[] { ".EN", ".TT", ".DN" }, rungFalse.Actions.Where(a => a.Effect == "mise_a_faux").Select(a => a.Target).ToArray());
    }

    [Fact]
    public void TON_defauts_majeurs_et_operandes_sans_role_deduit()
    {
        var ed = SemanticCatalog.Edition(C.Find("TON")!, "RM018B")!;
        Assert.Equal(2, ed.Faults.Count);
        Assert.All(ed.Faults, f => { Assert.Equal(4, f.Type); Assert.Equal(34, f.Code); });
        Assert.Contains(ed.Faults, f => f.Condition == ".PRE < 0");
        var ops = ed.Operands["Ladder Diagram"];
        Assert.Equal(new[] { "Timer", "Preset", "Accum" }, ops.Take(3).Select(o => o.Name).ToArray());
        Assert.Equal("TIMER", ops[0].Types.Single());
        // Le manuel ne donne pas de rôle lecture/écriture pour le ladder : il ne doit JAMAIS être déduit ici.
        Assert.All(ops, o => Assert.Null(o.Role));
    }

    [Fact]
    public void OTE_effets_conformes_au_manuel()
    {
        var ed = SemanticCatalog.Edition(C.Find("OTE")!, "RM018B")!;
        var pre = Assert.Single(SemanticCatalog.ExecutionRows(ed, "Ladder Diagram", "Prescan"));
        Assert.Contains(pre.Actions, a => a.Effect == "mise_a_faux" && a.Target == "data bit");
        var t = Assert.Single(SemanticCatalog.ExecutionRows(ed, "Ladder Diagram", "Rung-condition-in is true"));
        Assert.Contains(t.Actions, a => a.Effect == "mise_a_vrai" && a.Target == "data bit");
        Assert.Single(SemanticCatalog.ExecutionRows(ed, "Ladder Diagram", "Postscan"));
    }

    [Fact]
    public void Roles_explicites_seulement_pour_les_tables_entree_sortie_des_blocs_FBD()
    {
        var ed = SemanticCatalog.Edition(C.Find("ADD")!, "RM018B")!;
        Assert.Contains(ed.Members, m => m.Name == "EnableIn" && m.Role == "entree");
        Assert.Contains(ed.Members, m => m.Name == "Dest" && m.Role == "sortie");
        Assert.All(ed.Operands["Ladder Diagram"], o => Assert.Null(o.Role));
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

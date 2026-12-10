using System.Text;
using Mgr.Adapters.Logix;
using Mgr.Adapters.Logix.Rll;
using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

[Trait("Exigence", "EX-IR-04")]
[Trait("Exigence", "EX-SCO-03")]
[Trait("Exigence", "R-08")]
public class RllTests
{
    public static string CorpusRll => Path.Combine(TestData.RepoRoot, "corpus", "synthetique", "j4-rll", "Projet_RLL_Fictif.L5X");

    private static ImportOutcome Imp(byte[] l5x) => new ImportService([new LogixL5xAdapter()]).Import(l5x, "t.L5X");

    private static byte[] Rll(string tags, params string[] rungs)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < rungs.Length; i++) sb.Append($"<Rung Number=\"{i}\" Type=\"N\"><Text><![CDATA[{rungs[i]}]]></Text></Rung>");
        return TestData.L5x($"<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>{tags}</Tags><Routines><Routine Name=\"R\" Type=\"RLL\"><RLLContent>{sb}</RLLContent></Routine><Routine Name=\"S\" Type=\"RLL\"><RLLContent><Rung Number=\"0\" Type=\"N\"><Text>NOP();</Text></Rung></RLLContent></Routine></Routines></Program></Programs>");
    }

    private static string B(string n) => TestData.Tag(n, "BOOL");

    // ---------- analyseur ----------

    [Fact]
    public void Sequence_simple()
    {
        var n = RllParser.Parse("XIC(a)XIO(b)OTE(c);");
        Assert.Equal(["XIC", "XIO", "OTE"], n.Cast<RllInstr>().Select(i => i.Name).ToArray());
        Assert.Equal("a", ((RllInstr)n[0]).Operands[0].Text);
        Assert.Equal(5, ((RllInstr)n[0]).Operands[0].Column);
    }

    [Fact]
    public void Branche_parallele_et_jambe_vide()
    {
        var n = RllParser.Parse("[XIC(a),XIC(b) ,]OTE(c);");
        var br = Assert.IsType<RllBranch>(n[0]);
        Assert.Equal(3, br.Legs.Count);
        Assert.Single(br.Legs[0]);
        Assert.Empty(br.Legs[2]);
    }

    [Fact]
    public void Branches_imbriquees()
    {
        var n = RllParser.Parse("[XIC(a)[XIC(b),XIC(c)],XIC(d)]OTE(e);");
        var outer = Assert.IsType<RllBranch>(n[0]);
        Assert.IsType<RllBranch>(outer.Legs[0][1]);
    }

    [Fact]
    public void Operandes_avec_virgules_dans_crochets_et_parentheses()
    {
        var n = RllParser.Parse("MOV(Tab[1,2],Dest.x)ADD(f(1,2),3,r);");
        Assert.Equal("Tab[1,2]", ((RllInstr)n[0]).Operands[0].Text);
        Assert.Equal("f(1,2)", ((RllInstr)n[1]).Operands[0].Text);
        Assert.Equal(3, ((RllInstr)n[1]).Operands.Count);
    }

    [Fact]
    public void Liste_d_operandes_vide_acceptee_par_la_syntaxe_et_refusee_par_l_arite()
    {
        Assert.Empty(((RllInstr)RllParser.Parse("XIC();")[0]).Operands);
        var o = Imp(Rll(B("a"), "XIC();"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-RLL-03");
    }

    [Fact]
    public void Rung_vide_et_instruction_sans_operande()
    {
        Assert.Empty(RllParser.Parse(";"));
        Assert.Empty(((RllInstr)RllParser.Parse("NOP();")[0]).Operands);
    }

    [Theory]
    [InlineData("XIC(a)OTE(b)")]       // « ; » absent
    [InlineData("XIC(a;")]             // ; dans un opérande
    [InlineData("XIC(a")]              // ) manquante
    [InlineData("XIC a;")]             // ( manquante
    [InlineData("[XIC(a),XIC(b);")]    // ] manquant
    [InlineData("XIC(a)];")]           // ] sans [
    [InlineData("TON(a,,0);")]         // opérande vide
    [InlineData("XIC(a);OTE(b);")]     // texte après le « ; »
    [InlineData("XIC(a)@;")]           // caractère inattendu
    [InlineData("XIC('abc);")]         // chaîne non terminée
    [InlineData("")]                   // texte vide : « ; » absent
    public void Syntaxe_invalide_refusee_en_entier(string text)
    {
        Assert.Throws<RllSyntaxException>(() => RllParser.Parse(text));
    }

    [Fact]
    public void Textes_degrades_jamais_d_exception_autre_que_syntaxique_et_deterministes()
    {
        var source = "[XIC(a) ,XIC(b)[OTE(c),OTL(d)]]TON(t,5,0)MOV(x[1,2],y);";
        var rng = new Random(20261210);
        for (int k = 0; k < 3000; k++)
        {
            var chars = source.ToList();
            for (int e = rng.Next(1, 6); e > 0 && chars.Count > 0; e--)
            {
                int pos = rng.Next(chars.Count);
                const string pool = "()[],;'\"$ aXZ09_.";
                switch (rng.Next(3))
                {
                    case 0: chars.RemoveAt(pos); break;
                    case 1: chars.Insert(pos, pool[rng.Next(pool.Length)]); break;
                    default: chars[pos] = pool[rng.Next(pool.Length)]; break;
                }
            }
            var text = new string(chars.ToArray());
            string r1 = Outcome(text), r2 = Outcome(text);
            Assert.Equal(r1, r2);
        }

        static string Outcome(string t)
        {
            try { return "ok:" + string.Join("|", RllParser.Parse(t).Select(x => x.ToString())); }
            catch (RllSyntaxException ex) { return "err:" + ex.Message + "@" + ex.Column; }
        }
    }

    // ---------- IR ----------

    [Fact]
    public void Corpus_RLL_resultat_exact()
    {
        var o = new ImportService([new LogixL5xAdapter()]).ImportFile(CorpusRll);
        var prog = Assert.Single(o.Ir.Programs);
        var main = prog.Routines.Single(r => r.Name == "Principal");
        Assert.Equal("RLL", main.Language);
        Assert.Equal(5, main.Rungs!.Count);
        Assert.All(main.Rungs, r => Assert.NotNull(r.Elements));

        // Seul diagnostic attendu : l'opérande « ? » (placeholder) du TON du rung 1. Rien d'autre ne doit être signalé.
        var d = Assert.Single(o.Ir.Diagnostics);
        Assert.Equal("IR-RLL-09", d.Code);
        Assert.Equal(1, d.Src!.Rung);
        Assert.Equal("PARTIELLE", main.Status);
        Assert.Equal("ANALYSEE", prog.Routines.Single(r => r.Name == "Alarme").Status);

        // Branche du rung 0 : 2 jambes ; OTE sur BOOL ; commentaire de rung conservé.
        var br = Assert.IsType<IrRllBranch>(main.Rungs[0].Elements![0]);
        Assert.Equal(2, br.Legs.Count);
        Assert.Equal("Auto-maintien du moteur", main.Rungs[0].Comment);
        var tonOp0 = ((IrRllInstr)main.Rungs[1].Elements![1]).Operands[0];
        Assert.Equal("TIMER", tonOp0.Type.Name);
        Assert.Equal("BOOL", ((IrRllInstr)((IrRllBranch)main.Rungs[4].Elements![2]).Legs[0][0]).Operands[0].Type.Name);

        Assert.Contains(o.Inventory.Instructions, i => i.Name == "XIC" && i.Occurrences == 5);
        Assert.Contains(o.Inventory.Instructions, i => i.Name == "JSR");
        Assert.All(o.Inventory.Instructions, i => Assert.NotEqual("QUALIFIEE", i.SemanticStatus));
    }

    /// <summary>Exhaustivité R-08 sur le corpus RLL : un élément inconnu injecté partout est inventorié ou conservé brut.</summary>
    [Fact]
    public void Corpus_RLL_un_element_injecte_n_est_jamais_perdu()
    {
        var original = System.Xml.Linq.XDocument.Load(CorpusRll, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        int count = original.Root!.DescendantsAndSelf().Count();
        for (int i = 0; i < count; i++)
        {
            var doc = new System.Xml.Linq.XDocument(original);
            var target = doc.Root!.DescendantsAndSelf().ElementAt(i);
            target.Add(new System.Xml.Linq.XElement("ZzInjecte", new System.Xml.Linq.XAttribute("Name", "inj")));
            var src = Mgr.Adapters.Logix.Import.L5xImporter.Load(Encoding.UTF8.GetBytes(doc.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)), "inj");
            bool reported = src.OtherElements.Any(o => o.Raw.Contains("ZzInjecte", StringComparison.Ordinal));
            bool preserved = src.ControllerTags.Concat(src.Programs.SelectMany(p => p.Tags))
                    .Any(t => t.Data.Any(d => d.Raw.Contains("ZzInjecte", StringComparison.Ordinal)))
                || src.Programs.SelectMany(p => p.Routines).Any(r => r.RawContent?.Contains("ZzInjecte", StringComparison.Ordinal) == true);
            Assert.True(reported || preserved, $"élément injecté perdu sous <{target.Name.LocalName}> (position {i})");
        }
    }

    [Fact]
    public void Instruction_inconnue_arite_et_type_du_premier_operande_signales()
    {
        var o = Imp(Rll(B("a") + TestData.Tag("n", "DINT"),
            "FOO(a);", "XIC(a,a);", "TON(n,1,0);", "XIC(a)OTE(a);"));
        var codes = o.Ir.Diagnostics.Select(d => (d.Code, d.Src!.Rung)).ToList();
        Assert.Contains(("IR-RLL-02", 0), codes);
        Assert.Contains(("IR-RLL-03", 1), codes);
        Assert.Contains(("IR-RLL-04", 2), codes);
        Assert.DoesNotContain(codes, c => c.Rung == 3);
        Assert.Equal("PARTIELLE", o.Ir.Programs.Single().Routines.Single(r => r.Name == "R").Status);
    }

    [Fact]
    public void Syntaxe_de_rung_invalide_conserve_le_texte_brut_et_les_autres_rungs_restent_analyses()
    {
        var o = Imp(Rll(B("a"), "XIC(a)OTE(a)", "XIC(a)OTE(a);"));
        var rungs = o.Ir.Programs.Single().Routines.Single(r => r.Name == "R").Rungs!;
        Assert.Null(rungs[0].Elements);
        Assert.Equal("XIC(a)OTE(a)", rungs[0].RawText);
        Assert.Contains("syntaxe de rung non reconnue", rungs[0].UnknownReason);
        Assert.NotNull(rungs[1].Elements);
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-RLL-01" && d.Src!.Rung == 0);
    }

    [Fact]
    public void Reference_non_resolue_et_JSR_vers_routine_absente_signales()
    {
        var o = Imp(Rll(B("a"), "XIC(absent)OTE(a);", "JSR(S,0);", "JSR(Nulle,0);"));
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-RES-01" && d.Src!.Rung == 0);
        Assert.DoesNotContain(o.Ir.Diagnostics, d => d.Src?.Rung == 1);
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-RLL-06" && d.Src!.Rung == 2);
    }

    [Fact]
    public void Numeros_et_types_de_rung_verifies()
    {
        var bytes = TestData.L5x("<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Routines><Routine Name=\"R\" Type=\"RLL\"><RLLContent>" +
            "<Rung Number=\"1\" Type=\"N\"><Text>NOP();</Text></Rung><Rung Number=\"1\" Type=\"I\"><Text>NOP();</Text></Rung>" +
            "</RLLContent></Routine></Routines></Program></Programs>");
        var o = Imp(bytes);
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-RLL-07");
        Assert.Contains(o.Ir.Diagnostics, d => d.Code == "IR-RLL-08");
    }

    [Fact]
    public void Element_inconnu_dans_un_rung_est_inventorie()
    {
        var bytes = TestData.L5x("<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Routines><Routine Name=\"R\" Type=\"RLL\"><RLLContent>" +
            "<Rung Number=\"0\" Type=\"N\"><Text>NOP();</Text><Bizarre Name=\"z\"/></Rung><Autre/></RLLContent></Routine></Routines></Program></Programs>");
        var o = Imp(bytes);
        Assert.Contains(o.Inventory.Entries, e => e.Kind == "Bizarre" && e.Status == "INCONNU");
        Assert.Contains(o.Inventory.Entries, e => e.Kind == "Autre" && e.Status == "INCONNU");
    }

    [Fact]
    public void Rung_sans_ou_avec_plusieurs_Text_refuse()
    {
        var bytes = TestData.L5x("<Programs><Program Name=\"P\"><Routines><Routine Name=\"R\" Type=\"RLL\"><RLLContent><Rung Number=\"0\"/></RLLContent></Routine></Routines></Program></Programs>");
        Assert.Throws<ImportException>(() => Imp(bytes));
    }
}

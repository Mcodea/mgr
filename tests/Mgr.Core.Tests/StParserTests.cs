using Mgr.Adapters.Logix.Source;
using Mgr.Adapters.Logix.St;

namespace Mgr.Core.Tests;

[Trait("Exigence", "EX-IR-01")]
[Trait("Exigence", "EX-IR-04")]
[Trait("Exigence", "R-08")]
public class StParserTests
{
    private static IReadOnlyList<StStmt> P(params string[] lines) =>
        StParser.Parse(lines.Select((l, i) => new StLine(i, l)).ToList());

    [Fact]
    public void Precedence_AND_plus_forte_que_OR_et_NOT_unaire()
    {
        var a = Assert.IsType<StAssign>(Assert.Single(P("x := a OR b AND NOT c;")));
        var or = Assert.IsType<StBinary>(a.Value);
        Assert.Equal("OR", or.Op);
        var and = Assert.IsType<StBinary>(or.Right);
        Assert.Equal("AND", and.Op);
        Assert.IsType<StUnary>(and.Right);
    }

    [Fact]
    public void Precedence_arithmetique_et_parentheses()
    {
        var a = Assert.IsType<StAssign>(Assert.Single(P("x := (a + b) * c - d / 2 MOD 3;")));
        var minus = Assert.IsType<StBinary>(a.Value);
        Assert.Equal("-", minus.Op);
        Assert.Equal("*", Assert.IsType<StBinary>(minus.Left).Op);
        Assert.Equal("MOD", Assert.IsType<StBinary>(minus.Right).Op);
    }

    [Fact]
    public void Commentaires_des_trois_formes_ignores()
    {
        var s = P("// ligne", "(* bloc", "sur deux lignes *)", "x := 1; /* c */ y := 2;");
        Assert.Equal(2, s.Count);
        Assert.Equal(3, s[0].Pos.Line);
    }

    [Fact]
    public void Membres_bits_et_tableaux()
    {
        var a = Assert.IsType<StAssign>(Assert.Single(P("t[i, 2].m.3 := 1;")));
        var bit = Assert.IsType<StBit>(a.Target);
        Assert.Equal(3, bit.Bit);
        var mem = Assert.IsType<StMember>(bit.Target);
        Assert.Equal("m", mem.Member);
        Assert.Equal(2, Assert.IsType<StIndex>(mem.Target).Indices.Count);
    }

    [Fact]
    public void Affectation_non_retentive()
    {
        var a = Assert.IsType<StAssign>(Assert.Single(P("x [:=] 0;")));
        Assert.True(a.NonRetentive);
    }

    [Fact]
    public void Structures_de_controle()
    {
        var s = P(
            "IF a THEN x := 1; ELSIF b THEN x := 2; ELSE x := 3; END_IF;",
            "CASE n OF 1: y := 1; 2, 3: y := 2; 4..6: y := 3; ELSE y := 0; END_CASE;",
            "FOR i := 0 TO 9 BY 2 DO s := s + i; IF s > 10 THEN EXIT; END_IF; END_FOR;",
            "WHILE c DO c := FALSE; END_WHILE;",
            "REPEAT k := k + 1; UNTIL k >= 3 END_REPEAT;",
            "RETURN;");
        Assert.Equal(6, s.Count);
        var i = Assert.IsType<StIf>(s[0]);
        Assert.Equal(2, i.Branches.Count);
        Assert.NotNull(i.Else);
        var c = Assert.IsType<StCase>(s[1]);
        Assert.Equal(3, c.Branches.Count);
        Assert.Equal(["2", "3"], c.Branches[1].Labels);
        Assert.Equal(["4..6"], c.Branches[2].Labels);
        Assert.Single(c.Else!);
        var f = Assert.IsType<StFor>(s[2]);
        Assert.NotNull(f.By);
        Assert.IsType<StExit>(Assert.IsType<StIf>(f.Body[1]).Branches[0].Body[0]);
        Assert.IsType<StWhile>(s[3]);
        Assert.IsType<StRepeat>(s[4]);
        Assert.IsType<StReturn>(s[5]);
    }

    [Fact]
    public void Litteraux_reels_bases_et_chaines()
    {
        var s = P("r := 1.5e3 + 2.0;", "d := 16#FF;", "t := 'abc';");
        var bin = Assert.IsType<StBinary>(Assert.IsType<StAssign>(s[0]).Value);
        Assert.Equal(TokKind.Real, Assert.IsType<StLiteral>(bin.Left).LiteralKind);
        Assert.Equal("16#FF", Assert.IsType<StLiteral>(Assert.IsType<StAssign>(s[1]).Value).Text);
        Assert.Equal(TokKind.Str, Assert.IsType<StLiteral>(Assert.IsType<StAssign>(s[2]).Value).LiteralKind);
    }

    [Fact]
    public void Erreur_de_syntaxe_conservee_en_INCONNU_et_suite_analysee()
    {
        var s = P("x := ;", "y := 2;");
        Assert.Equal(2, s.Count);
        var u = Assert.IsType<StUnknown>(s[0]);
        Assert.Equal("x :=", u.Text);
        Assert.Contains("syntaxe non reconnue", u.Reason);
        Assert.IsType<StAssign>(s[1]);
    }

    [Fact]
    public void Erreur_lexicale_conserve_tout_le_texte()
    {
        var s = P("x := 1;", "y := a ? b;");
        var u = Assert.IsType<StUnknown>(Assert.Single(s));
        Assert.Contains("erreur lexicale", u.Reason);
        Assert.Contains("y := a ? b;", u.Text);
        Assert.Equal(1, u.Pos.Line);
    }

    [Fact]
    public void Numeros_de_ligne_L5X_conserves_meme_non_contigus()
    {
        var s = StParser.Parse([new StLine(10, "a := 1;"), new StLine(42, "  b := 2;")]);
        Assert.Equal(new StPos(10, 1), s[0].Pos);
        Assert.Equal(new StPos(42, 3), s[1].Pos);
    }

    [Fact]
    public void Commentaire_non_termine_signale()
    {
        var u = Assert.IsType<StUnknown>(Assert.Single(P("(* ouvert", "x := 1;")));
        Assert.Contains("commentaire non terminé", u.Reason);
    }

    [Fact]
    public void Identifiant_non_ASCII_refuse()
    {
        var u = Assert.IsType<StUnknown>(Assert.Single(P("débit := 1;")));
        Assert.Contains("erreur lexicale", u.Reason);
    }

    /// <summary>Robustesse : sur 2 000 textes dégradés (graine fixe), l'analyseur ne lève jamais d'exception et reste déterministe.</summary>
    [Fact]
    public void Textes_degrades_jamais_d_exception_et_resultat_deterministe()
    {
        var corpus = System.Xml.Linq.XDocument.Load(TestData.CorpusSt).Descendants("Line").Select(l => l.Value).ToArray();
        var full = string.Join("\n", corpus);
        var rng = new Random(20261209);
        for (int k = 0; k < 2000; k++)
        {
            var chars = full.ToCharArray().ToList();
            int edits = rng.Next(1, 8);
            for (int e = 0; e < edits && chars.Count > 0; e++)
            {
                int pos = rng.Next(chars.Count);
                switch (rng.Next(3))
                {
                    case 0: chars.RemoveAt(pos); break;
                    case 1: { const string pool = "();:=.[],'\"*(/#-_AZ09"; chars.Insert(pos, pool[rng.Next(pool.Length)]); break; }
                    default: chars[pos] = (char)rng.Next(32, 127); break;
                }
            }
            var lines = new string(chars.ToArray()).Split('\n').Select((l, i) => new StLine(i, l)).ToList();
            var a = StParser.Parse(lines);
            var b = StParser.Parse(lines);
            Assert.Equal(a.Count, b.Count);
            Assert.Equal(a.Select(x => x.ToString()), b.Select(x => x.ToString()));
        }
    }
}

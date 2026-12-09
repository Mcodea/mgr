using Mgr.Core.Gen;
using Mgr.Core.St;

namespace Mgr.Core.Tests;

public class StPrinterTests
{
    private static PrintResult P(string st) => StPrinter.Print(StParser.ParseText(st).Statements);

    [Fact]
    public void Forme_canonique_attendue()
    {
        PrintResult r = P("IF a>1 AND NOT b THEN x:=(y+2)*3; ELSE x:=-1; END_IF;");
        Assert.Equal("IF a > 1 AND NOT b THEN\n  x := (y + 2) * 3;\nELSE\n  x := -1;\nEND_IF;\n", r.Text);
        Assert.Empty(r.NotEmitted);
    }

    [Theory]
    [InlineData("FOR i:=1 TO 10 BY 2 DO s:=s+Arr[i,0]; IF s>5 THEN EXIT; END_IF; END_FOR;")]
    [InlineData("CASE n OF 1,2: r:=1; 4..6: r:=2; ELSE r:=3; END_CASE;")]
    [InlineData("WHILE n>0 DO n:=n-1; END_WHILE; REPEAT n:=n+2; UNTIL n>=5 END_REPEAT; RETURN;")]
    [InlineData("M.Running := a & b OR c XOR d; w.3 := x MOD 4 = 1; y := 2 ** 3 ** 2;")]
    public void Impression_idempotente_apres_relecture(string source)
    {
        string once = P(source).Text;
        string twice = P(once).Text;
        Assert.Equal(once, twice);
        Assert.Empty(StParser.ParseText(once).Diagnostics);
    }

    [Fact]
    public void Instruction_non_analysee_jamais_emise_comme_code()
    {
        PrintResult r = P("a := 1; b := ; c := 2;");
        Assert.Single(r.NotEmitted);
        Assert.Contains("NON_PRIS_EN_CHARGE", r.Text);
        Assert.Contains("a := 1;", r.Text);
        Assert.Contains("c := 2;", r.Text);
        Assert.DoesNotContain("\nb := ;", r.Text);
    }

    [Fact]
    public void Operateurs_de_meme_rang_gardent_leur_regroupement_apres_impression()
    {
        // 10 - 4 - 3 est (10-4)-3 ; l'impression ne doit jamais changer le sens (ni ajouter ni retirer de parenthèses).
        Assert.Equal("x := 10 - 4 - 3;\n", P("x := 10-4-3;").Text);
        Assert.Equal("x := 10 - (4 - 3);\n", P("x := 10-(4-3);").Text);
    }
}

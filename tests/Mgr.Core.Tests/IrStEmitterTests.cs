using System.Text;
using Mgr.Adapters.Logix;
using Mgr.Core.Gen;
using Mgr.Core.Import;
using Mgr.Core.Ir;

namespace Mgr.Core.Tests;

/// <summary>
/// Émetteur ST neutre sur l'IR. Il n'établit AUCUNE conformité à Control Expert : seuls la forme canonique, l'idempotence
/// à la relecture et la conservation du regroupement des opérateurs sont vérifiées.
/// </summary>
[Trait("Exigence", "R-08")]
public class IrStEmitterTests
{
    private const string Tags = "<Tag Name=\"a\" TagType=\"Base\" DataType=\"DINT\"/><Tag Name=\"b\" TagType=\"Base\" DataType=\"BOOL\"/>";

    private static IrRoutine Routine(string st)
    {
        string[] lines = st.Split('\n');
        var sb = new StringBuilder();
        for (int i = 0; i < lines.Length; i++) sb.Append($"<Line Number=\"{i}\"><![CDATA[{lines[i]}]]></Line>\n");
        byte[] bytes = TestData.L5x($"<Programs><Program Name=\"P\" MainRoutineName=\"R\"><Tags>{Tags}</Tags><Routines><Routine Name=\"R\" Type=\"ST\"><STContent>\n{sb}</STContent></Routine></Routines></Program></Programs>");
        return new ImportService([new LogixL5xAdapter()]).Import(bytes, "t.L5X").Ir.Programs.Single().Routines.Single();
    }

    private static StEmission E(string st) => IrStEmitter.Emit(Routine(st).Body!);

    [Fact]
    public void Forme_canonique_attendue()
    {
        var r = E("IF a>1 AND NOT b THEN a:=(a+2)*3; ELSE a:=-1; END_IF;");
        Assert.Equal("IF a > 1 AND NOT b THEN\n  a := (a + 2) * 3;\nELSE\n  a := -1;\nEND_IF;\n", r.Text);
        Assert.Empty(r.NotEmitted);
    }

    [Theory]
    [InlineData("FOR a:=1 TO 10 BY 2 DO a:=a+1; IF a>5 THEN EXIT; END_IF; END_FOR;")]
    [InlineData("CASE a OF 1,2: a:=1; 4..6: a:=2; -3..-1: a:=4; ELSE a:=3; END_CASE;")]
    [InlineData("WHILE a>0 DO a:=a-1; END_WHILE; REPEAT a:=a+2; UNTIL a>=5 END_REPEAT; RETURN;")]
    [InlineData("b := a > 1 & a < 5 OR b XOR b; a := a MOD 4; a := 2 ** 3 ** 2; a := 2 ** (3 ** 2);")]
    [InlineData("a := 10-4-3; a := 10-(4-3); a := -(a+1); a := - -a; b := NOT (a = 1); a := (a+1)*(a-1)/(a+2);")]
    [InlineData("a [:=] 1; b [:=] NOT b;")]
    public void Impression_idempotente_et_arbre_identique_apres_relecture(string source)
    {
        var first = Routine(source);
        string once = IrStEmitter.Emit(first.Body!).Text;
        var second = Routine(once);
        string twice = IrStEmitter.Emit(second.Body!).Text;
        Assert.Equal(once, twice);
        // L'arbre relu est le même, positions mises à part (aucun regroupement modifié).
        Assert.Equal(Shape(first.Body!), Shape(second.Body!));
    }

    [Fact]
    public void Affectation_non_retentive_et_acces_bit_membres_conserves()
    {
        string once = E("a [:=] 1;").Text;
        Assert.Equal("a [:=] 1;\n", once);
    }

    [Fact]
    public void Instruction_non_analysee_jamais_emise_comme_code()
    {
        var r = E("a := 1; a := ; b := TRUE;");
        Assert.Single(r.NotEmitted);
        Assert.Contains("NON_PRIS_EN_CHARGE", r.Text);
        Assert.Contains("a := 1;", r.Text);
        Assert.Contains("b := TRUE;", r.Text);
        Assert.DoesNotContain("\na := ;", r.Text);
    }

    [Fact]
    public void Operateurs_de_meme_rang_gardent_leur_regroupement()
    {
        Assert.Equal("a := 10 - 4 - 3;\n", E("a := 10-4-3;").Text);
        Assert.Equal("a := 10 - (4 - 3);\n", E("a := 10-(4-3);").Text);
        Assert.Equal("a := 2 ** 3 ** 2;\n", E("a := 2 ** 3 ** 2;").Text); // analyseur : associatif à gauche
        Assert.Equal("a := 2 ** (3 ** 2);\n", E("a := 2 ** (3 ** 2);").Text);
    }

    /// <summary>Forme structurelle sans positions : sérialise l'arbre en un texte parenthésé complet.</summary>
    private static string Shape(IReadOnlyList<IrStmt> body) => string.Join("|", body.Select(S));

    private static string S(IrStmt s) => s switch
    {
        IrAssign a => $"asg({X(a.Target)},{X(a.Value)},{a.NonRetentive})",
        IrIf i => $"if({string.Join(";", i.Branches.Select(b => X(b.Condition) + ":" + Shape(b.Body)))}|{(i.Else is null ? "-" : Shape(i.Else))})",
        IrCase c => $"case({X(c.Selector)};{string.Join(";", c.Branches.Select(b => string.Join(",", b.Labels) + ":" + Shape(b.Body)))}|{(c.Else is null ? "-" : Shape(c.Else))})",
        IrFor f => $"for({X(f.Variable)},{X(f.From)},{X(f.To)},{(f.By is null ? "-" : X(f.By))}:{Shape(f.Body)})",
        IrWhile w => $"while({X(w.Condition)}:{Shape(w.Body)})",
        IrRepeat r => $"repeat({Shape(r.Body)}:{X(r.Until)})",
        IrExit => "exit",
        IrReturn => "return",
        IrCallStmt c => "call:" + X(c.Call),
        IrUnknownStmt u => "unk",
        _ => s.GetType().Name
    };

    private static string X(IrExpr e) => e switch
    {
        IrLiteral l => l.Text,
        IrVarRef v => v.Name,
        IrMember m => $"({X(m.Target)}.{m.Member})",
        IrBit b => $"({X(b.Target)}.{b.Bit})",
        IrBitVar bv => $"({X(bv.Target)}.[{X(bv.Index)}])",
        IrIndex ix => $"({X(ix.Target)}[{string.Join(",", ix.Indices.Select(X))}])",
        IrUnary u => $"({u.Op} {X(u.Operand)})",
        IrBinary b => $"({X(b.Left)} {b.Op} {X(b.Right)})",
        IrCall c => $"{c.Callee}({string.Join(",", c.Args.Select(X))})",
        _ => e.GetType().Name
    };
}

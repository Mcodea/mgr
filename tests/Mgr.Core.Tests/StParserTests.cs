using Mgr.Core.St;

namespace Mgr.Core.Tests;

public class StParserTests
{
    private static StParseResult P(string text) => StParser.ParseText(text);

    [Fact]
    public void Routine_de_l_echantillon_sans_diagnostic_et_avec_positions()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "corpus", "demo_st.L5X");
        using var fs = File.OpenRead(path);
        Inventory inv = L5xImporter.Import(fs).Inventory;
        RoutineInfo main = inv.Programs[0].Routines.Single(r => r.Name == "MainRoutine");

        StParseResult res = StParser.Parse(main.StLines!);
        Assert.Empty(res.Diagnostics);

        var ifs = Assert.IsType<IfStmt>(Assert.Single(res.Statements));
        Assert.Equal(new SourcePos(0, 1), ifs.Pos);
        Assert.Equal(2, ifs.Then.Count);

        var inc = Assert.IsType<AssignStmt>(ifs.Then[0]);
        Assert.Equal("Counter", Assert.IsType<NameExpr>(inc.Target).Name);
        var sum = Assert.IsType<BinaryExpr>(inc.Value);
        Assert.Equal("+", sum.Op);
        Assert.Equal("1", Assert.IsType<IntLiteral>(sum.Right).Text);
        Assert.Equal(new SourcePos(1, 5), inc.Pos); // ligne source 1, indentation de 4 espaces

        var run = Assert.IsType<AssignStmt>(ifs.Then[1]);
        Assert.Equal("Running", Assert.IsType<MemberExpr>(run.Target).Member);
        Assert.True(Assert.IsType<BoolLiteral>(run.Value).Value);
    }

    [Fact]
    public void Precedence_des_operateurs_IEC()
    {
        StParseResult res = P("x := a + b * c; y := a OR b AND c; z := NOT a = b;");
        Assert.Empty(res.Diagnostics);

        // a + (b * c)
        var x = Assert.IsType<BinaryExpr>(Assert.IsType<AssignStmt>(res.Statements[0]).Value);
        Assert.Equal("+", x.Op);
        Assert.Equal("*", Assert.IsType<BinaryExpr>(x.Right).Op);

        // a OR (b AND c)
        var y = Assert.IsType<BinaryExpr>(Assert.IsType<AssignStmt>(res.Statements[1]).Value);
        Assert.Equal("OR", y.Op);
        Assert.Equal("AND", Assert.IsType<BinaryExpr>(y.Right).Op);

        // (NOT a) = b
        var z = Assert.IsType<BinaryExpr>(Assert.IsType<AssignStmt>(res.Statements[2]).Value);
        Assert.Equal("=", z.Op);
        Assert.Equal("NOT", Assert.IsType<UnaryExpr>(z.Left).Op);
    }

    [Fact]
    public void If_elsif_else_structure()
    {
        StParseResult res = P("IF a THEN x := 1; ELSIF b THEN x := 2; y := 3; ELSE x := 4; END_IF;");
        Assert.Empty(res.Diagnostics);
        var ifs = Assert.IsType<IfStmt>(Assert.Single(res.Statements));
        Assert.Single(ifs.Then);
        var elsif = Assert.Single(ifs.ElsIfs);
        Assert.Equal(2, elsif.Body.Count);
        Assert.NotNull(ifs.Else);
        Assert.Single(ifs.Else!);
    }

    [Fact]
    public void Case_avec_listes_intervalles_et_else()
    {
        StParseResult res = P("CASE n OF 1: a := 1; 2,3: a := 2; 4..6: a := 3; ELSE a := 0; END_CASE;");
        Assert.Empty(res.Diagnostics);
        var cs = Assert.IsType<CaseStmt>(Assert.Single(res.Statements));
        Assert.Equal(3, cs.Branches.Count);
        Assert.Equal(new[] { 1, 2, 1 }, cs.Branches.Select(b => b.Labels.Count).ToArray());
        Assert.NotNull(cs.Branches[2].Labels[0].To);
        Assert.All(cs.Branches, b => Assert.Single(b.Body));
        Assert.NotNull(cs.Else);
    }

    [Fact]
    public void Boucles_for_while_repeat_et_exit()
    {
        StParseResult res = P(
            "FOR i := 1 TO 10 BY 2 DO s := s + i; END_FOR; " +
            "WHILE s > 0 DO s := s - 1; END_WHILE; " +
            "REPEAT s := s + 1; UNTIL s >= 5 END_REPEAT; " +
            "FOR k := 1 TO 3 DO IF k = 2 THEN EXIT; END_IF; END_FOR;");
        Assert.Empty(res.Diagnostics);
        Assert.Equal(4, res.Statements.Count);

        var f = Assert.IsType<ForStmt>(res.Statements[0]);
        Assert.NotNull(f.By);
        Assert.IsType<WhileStmt>(res.Statements[1]);
        Assert.IsType<RepeatStmt>(res.Statements[2]);

        var f2 = Assert.IsType<ForStmt>(res.Statements[3]);
        var inner = Assert.IsType<IfStmt>(Assert.Single(f2.Body));
        Assert.IsType<ExitStmt>(Assert.Single(inner.Then));
    }

    [Fact]
    public void Appels_en_instruction_et_en_expression()
    {
        StParseResult res = P("TONR(MyTimer); y := SIN(x) + Abs(a, b);");
        Assert.Empty(res.Diagnostics);

        var call = Assert.IsType<CallStmt>(res.Statements[0]);
        Assert.Equal("TONR", call.Call.Name);
        Assert.Single(call.Call.Args);

        var assign = Assert.IsType<AssignStmt>(res.Statements[1]);
        var sum = Assert.IsType<BinaryExpr>(assign.Value);
        Assert.Equal("SIN", Assert.IsType<CallExpr>(sum.Left).Name);
        Assert.Equal(2, Assert.IsType<CallExpr>(sum.Right).Args.Count);
    }

    [Fact]
    public void Tableaux_membres_et_bits()
    {
        StParseResult res = P("a[i, 2].Field := b.5;");
        Assert.Empty(res.Diagnostics);
        var assign = Assert.IsType<AssignStmt>(Assert.Single(res.Statements));

        var field = Assert.IsType<MemberExpr>(assign.Target);
        Assert.Equal("Field", field.Member);
        var index = Assert.IsType<IndexExpr>(field.Target);
        Assert.Equal(2, index.Indices.Count);

        var bit = Assert.IsType<MemberExpr>(assign.Value);
        Assert.Equal("5", bit.Member);
    }

    [Fact]
    public void Reprise_apres_erreur_instruction_non_analysee_conservee()
    {
        StParseResult res = P("a := ;\nb := 2;");
        Assert.Single(res.Diagnostics);
        Assert.Equal(2, res.Statements.Count);

        var bad = Assert.IsType<UnparsedStmt>(res.Statements[0]);
        Assert.Equal("a := ;", bad.Text);
        var good = Assert.IsType<AssignStmt>(res.Statements[1]);
        Assert.Equal("b", Assert.IsType<NameExpr>(good.Target).Name);
    }

    [Fact]
    public void End_if_isole_ne_boucle_pas_et_reste_non_analyse()
    {
        StParseResult res = P("END_IF;");
        var bad = Assert.IsType<UnparsedStmt>(Assert.Single(res.Statements));
        Assert.Equal("END_IF;", bad.Text);
        Assert.NotEmpty(res.Diagnostics);
    }

    [Fact]
    public void If_non_termine_devient_non_analyse_sans_boucle()
    {
        StParseResult res = P("IF a THEN b := 1;");
        var bad = Assert.IsType<UnparsedStmt>(Assert.Single(res.Statements));
        Assert.Equal("IF a THEN b := 1;", bad.Text);
        Assert.NotEmpty(res.Diagnostics);
    }

    [Fact]
    public void Operateurs_de_meme_rang_evalues_de_gauche_a_droite()
    {
        // Documentation Rockwell : « Operations of equal order perform from left to right ».
        StParseResult res = P("x := a - b - c;");
        Assert.Empty(res.Diagnostics);
        var top = Assert.IsType<BinaryExpr>(Assert.IsType<AssignStmt>(Assert.Single(res.Statements)).Value);
        Assert.Equal("-", top.Op);
        Assert.IsType<BinaryExpr>(top.Left); // (a - b) - c
        Assert.IsType<NameExpr>(top.Right);
    }

    [Fact]
    public void Caractere_inconnu_dans_une_instruction_reste_visible()
    {
        StParseResult res = P("a := 1 @ 2; b := 3;");
        Assert.Equal(2, res.Statements.Count);
        Assert.IsType<UnparsedStmt>(res.Statements[0]);
        Assert.IsType<AssignStmt>(res.Statements[1]);
        Assert.True(res.Diagnostics.Count >= 1);
    }
}

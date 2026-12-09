using Mgr.Core.St;

namespace Mgr.Core.Tests;

public class StLexerTests
{
    [Fact]
    public void Affectation_simple_jetons_attendus()
    {
        LexResult r = StLexer.TokenizeText("Counter := Counter + 1;");
        Assert.Empty(r.Diagnostics);
        Assert.Equal(
            new[] { TokenKind.Identifier, TokenKind.Symbol, TokenKind.Identifier, TokenKind.Symbol, TokenKind.Integer, TokenKind.Symbol, TokenKind.EndOfFile },
            r.Tokens.Select(t => t.Kind).ToArray());
        Assert.Equal(new[] { "Counter", ":=", "Counter", "+", "1", ";", "" }, r.Tokens.Select(t => t.Text).ToArray());
    }

    [Fact]
    public void Mots_cles_insensibles_a_la_casse()
    {
        LexResult r = StLexer.TokenizeText("if X Then end_if");
        Assert.Equal(TokenKind.Keyword, r.Tokens[0].Kind);
        Assert.Equal(TokenKind.Identifier, r.Tokens[1].Kind);
        Assert.Equal(TokenKind.Keyword, r.Tokens[2].Kind);
        Assert.Equal(TokenKind.Keyword, r.Tokens[3].Kind);
        Assert.Equal("END_IF", r.Tokens[3].Upper);
    }

    [Fact]
    public void Commentaires_ignores_et_numeros_de_ligne_source_conserves()
    {
        var lines = new List<StLine>
        {
            new(10, "a := 1; // note", 100),
            new(11, "(* bloc", 101),
            new(12, "suite *) b := 2;", 102)
        };
        LexResult r = StLexer.Tokenize(lines);
        Assert.Empty(r.Diagnostics);

        Token a = r.Tokens.First(t => t.Text == "a");
        Token b = r.Tokens.First(t => t.Text == "b");
        Assert.Equal(10, a.Line);
        Assert.Equal(1, a.Column);
        Assert.Equal(12, b.Line);
        Assert.Equal(10, b.Column);
    }

    [Fact]
    public void Nombres_reels_exposants_bases_et_intervalles()
    {
        LexResult r = StLexer.TokenizeText("1.5 2E3 16#FF 1..5");
        Assert.Empty(r.Diagnostics);
        Assert.Equal(
            new[] { TokenKind.Real, TokenKind.Real, TokenKind.Integer, TokenKind.Integer, TokenKind.Symbol, TokenKind.Integer, TokenKind.EndOfFile },
            r.Tokens.Select(t => t.Kind).ToArray());
        Assert.Equal("16#FF", r.Tokens[2].Text);
        Assert.Equal("..", r.Tokens[4].Text);
    }

    [Fact]
    public void Commentaire_bloc_non_termine_signale()
    {
        LexResult r = StLexer.TokenizeText("a := 1; (* jamais ferme");
        Assert.Contains(r.Diagnostics, d => d.Message.Contains("Commentaire", StringComparison.Ordinal));
    }

    [Fact]
    public void Caractere_inconnu_produit_jeton_unknown_et_diagnostic()
    {
        LexResult r = StLexer.TokenizeText("a := @;");
        Assert.Contains(r.Tokens, t => t.Kind == TokenKind.Unknown && t.Text == "@");
        Assert.Single(r.Diagnostics);
    }

    [Fact]
    public void Chaine_avec_echappement_dollar()
    {
        LexResult r = StLexer.TokenizeText("s := 'a$'b';");
        Assert.Empty(r.Diagnostics);
        Token str = r.Tokens.Single(t => t.Kind == TokenKind.String);
        Assert.Equal("'a$'b'", str.Text);
    }
}

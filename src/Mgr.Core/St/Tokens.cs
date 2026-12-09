namespace Mgr.Core.St;

public enum TokenKind { Identifier, Keyword, Integer, Real, String, Symbol, Unknown, EndOfFile }

/// <summary>
/// Un jeton ST. <see cref="Line"/> est le numéro de ligne de la source (StLine.Number) pour <c>StLexer.Tokenize(lines)</c>,
/// ou l'index de ligne à partir de 0 pour <c>StLexer.TokenizeText</c>. <see cref="Column"/> commence à 1. <see cref="Offset"/> est
/// la position dans le texte concaténé (lignes séparées par '\n').
/// </summary>
public sealed record Token(TokenKind Kind, string Text, int Line, int Column, int Offset)
{
    public string Upper => Text.ToUpperInvariant();
}

public sealed record StDiagnostic(string Message, int Line, int Column);

public sealed record LexResult(IReadOnlyList<Token> Tokens, IReadOnlyList<StDiagnostic> Diagnostics, string Source);

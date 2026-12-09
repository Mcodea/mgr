namespace Mgr.Core.St;

/// <summary>
/// Lexeur du sous-ensemble ST (J3). Commentaires (* *), /* */ et // ignorés. Mots-clés insensibles à la casse.
/// Tout caractère inconnu produit un jeton Unknown et un diagnostic : rien n'est ignoré en silence (R-08).
/// </summary>
public static class StLexer
{
    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "IF", "THEN", "ELSIF", "ELSE", "END_IF", "CASE", "OF", "END_CASE",
        "FOR", "TO", "BY", "DO", "END_FOR", "WHILE", "END_WHILE",
        "REPEAT", "UNTIL", "END_REPEAT", "EXIT", "RETURN",
        "AND", "OR", "XOR", "NOT", "MOD", "TRUE", "FALSE"
    };

    private static readonly string[] TwoChar = { ":=", "<>", "<=", ">=", "**", ".." };
    private const string OneChar = "+-*/=<>&()[],;.:";

    /// <summary>Lexe les lignes d'une routine ; les jetons portent le numéro de ligne source (StLine.Number).</summary>
    public static LexResult Tokenize(IReadOnlyList<StLine> lines)
    {
        string source = string.Join("\n", lines.Select(l => l.Text));
        LexResult raw = TokenizeText(source);
        int Map(int index) => index >= 0 && index < lines.Count ? lines[index].Number : index;
        var tokens = raw.Tokens.Select(t => t with { Line = Map(t.Line) }).ToList();
        var diags = raw.Diagnostics.Select(d => d with { Line = Map(d.Line) }).ToList();
        return new LexResult(tokens, diags, source);
    }

    /// <summary>Lexe un texte brut ; les lignes sont numérotées à partir de 0.</summary>
    public static LexResult TokenizeText(string s)
    {
        var tokens = new List<Token>();
        var diags = new List<StDiagnostic>();
        int i = 0, line = 0, lineStart = 0;

        while (i < s.Length)
        {
            char c = s[i];
            if (c == '\n') { line++; i++; lineStart = i; continue; }
            if (char.IsWhiteSpace(c)) { i++; continue; }
            int col = i - lineStart + 1;

            // Commentaires bloc : (* ... *) et /* ... */
            if ((c == '(' && Peek(s, i + 1) == '*') || (c == '/' && Peek(s, i + 1) == '*'))
            {
                const char endFirst = '*';
                char endSecond = c == '(' ? ')' : '/';
                int startLine = line;
                i += 2;
                bool closed = false;
                while (i < s.Length)
                {
                    if (s[i] == '\n') { line++; i++; lineStart = i; continue; }
                    if (s[i] == endFirst && Peek(s, i + 1) == endSecond) { i += 2; closed = true; break; }
                    i++;
                }
                if (!closed) diags.Add(new StDiagnostic("Commentaire bloc non terminé", startLine, col));
                continue;
            }

            // Commentaire de ligne
            if (c == '/' && Peek(s, i + 1) == '/')
            {
                while (i < s.Length && s[i] != '\n') i++;
                continue;
            }

            if (IsIdentStart(c))
            {
                int start = i;
                while (i < s.Length && IsIdentPart(s[i])) i++;
                string text = s.Substring(start, i - start);
                TokenKind kind = Keywords.Contains(text.ToUpperInvariant()) ? TokenKind.Keyword : TokenKind.Identifier;
                tokens.Add(new Token(kind, text, line, col, start));
                continue;
            }

            if (char.IsAsciiDigit(c))
            {
                int start = i;
                bool real = false;
                while (i < s.Length && (char.IsAsciiDigit(s[i]) || s[i] == '_')) i++;
                if (Peek(s, i) == '#')
                {
                    i++; // littéral avec base : 16#FF, 2#1010
                    while (i < s.Length && (char.IsAsciiHexDigit(s[i]) || s[i] == '_')) i++;
                }
                else
                {
                    if (Peek(s, i) == '.' && char.IsAsciiDigit(Peek(s, i + 1)))
                    {
                        real = true;
                        i++;
                        while (i < s.Length && (char.IsAsciiDigit(s[i]) || s[i] == '_')) i++;
                    }
                    char e = Peek(s, i);
                    char e1 = Peek(s, i + 1);
                    if ((e == 'e' || e == 'E') &&
                        (char.IsAsciiDigit(e1) || ((e1 == '+' || e1 == '-') && char.IsAsciiDigit(Peek(s, i + 2)))))
                    {
                        real = true;
                        i += 2;
                        while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
                    }
                }
                tokens.Add(new Token(real ? TokenKind.Real : TokenKind.Integer, s.Substring(start, i - start), line, col, start));
                continue;
            }

            if (c == '\'')
            {
                int start = i;
                i++;
                bool closed = false;
                while (i < s.Length && s[i] != '\n')
                {
                    if (s[i] == '$' && i + 1 < s.Length && s[i + 1] != '\n') { i += 2; continue; }
                    if (s[i] == '\'') { i++; closed = true; break; }
                    i++;
                }
                if (!closed) diags.Add(new StDiagnostic("Chaîne non terminée", line, col));
                tokens.Add(new Token(closed ? TokenKind.String : TokenKind.Unknown, s.Substring(start, i - start), line, col, start));
                continue;
            }

            string two = i + 1 < s.Length ? s.Substring(i, 2) : "";
            if (two.Length == 2 && TwoChar.Contains(two))
            {
                tokens.Add(new Token(TokenKind.Symbol, two, line, col, i));
                i += 2;
                continue;
            }
            if (OneChar.IndexOf(c) >= 0)
            {
                tokens.Add(new Token(TokenKind.Symbol, c.ToString(), line, col, i));
                i++;
                continue;
            }

            diags.Add(new StDiagnostic($"Caractère inattendu '{c}'", line, col));
            tokens.Add(new Token(TokenKind.Unknown, c.ToString(), line, col, i));
            i++;
        }

        tokens.Add(new Token(TokenKind.EndOfFile, "", line, i - lineStart + 1, s.Length));
        return new LexResult(tokens, diags, s);
    }

    private static char Peek(string s, int i) => i >= 0 && i < s.Length ? s[i] : '\0';
    private static bool IsIdentStart(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '_';
    private static bool IsIdentPart(char c) => IsIdentStart(c) || char.IsAsciiDigit(c);
}

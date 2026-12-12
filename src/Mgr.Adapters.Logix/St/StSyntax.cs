using System.Text;
using System.Text.RegularExpressions;

namespace Mgr.Adapters.Logix.St;

/// <summary>Position dans le texte ST : numéro de ligne L5X (attribut Number) et colonne (base 1).</summary>
public readonly record struct StPos(int Line, int Column);

public enum TokKind { Ident, Int, Real, Str, Op, Eof }

public readonly record struct Token(TokKind Kind, string Text, StPos Pos, int Offset);

// ---------- Arbre syntaxique (couche a, ST) ----------

public abstract record StExpr(StPos Pos);
public sealed record StLiteral(StPos Pos, string Text, TokKind LiteralKind) : StExpr(Pos);
public sealed record StName(StPos Pos, string Name) : StExpr(Pos);
public sealed record StMember(StPos Pos, StExpr Target, string Member) : StExpr(Pos);
public sealed record StBit(StPos Pos, StExpr Target, int Bit) : StExpr(Pos);
/// <summary>Accès à un bit par expression : <c>tag.[indice]</c>.</summary>
public sealed record StBitVar(StPos Pos, StExpr Target, StExpr Index) : StExpr(Pos);
public sealed record StIndex(StPos Pos, StExpr Target, IReadOnlyList<StExpr> Indices) : StExpr(Pos);
public sealed record StUnary(StPos Pos, string Op, StExpr Operand) : StExpr(Pos);
public sealed record StBinary(StPos Pos, string Op, StExpr Left, StExpr Right) : StExpr(Pos);
/// <summary>Argument omis dans un appel (<c>f(a, , b)</c>).</summary>
public sealed record StOmitted(StPos Pos) : StExpr(Pos);
public sealed record StCall(StPos Pos, string Name, IReadOnlyList<StExpr> Args) : StExpr(Pos);

public abstract record StStmt(StPos Pos);
public sealed record StAssign(StPos Pos, StExpr Target, StExpr Value, bool NonRetentive) : StStmt(Pos);
public sealed record StCallStmt(StPos Pos, StCall Call) : StStmt(Pos);
public sealed record StIf(StPos Pos, IReadOnlyList<(StExpr Cond, IReadOnlyList<StStmt> Body)> Branches, IReadOnlyList<StStmt>? Else) : StStmt(Pos);
public sealed record StCaseBranch(IReadOnlyList<string> Labels, IReadOnlyList<StStmt> Body);
public sealed record StCase(StPos Pos, StExpr Selector, IReadOnlyList<StCaseBranch> Branches, IReadOnlyList<StStmt>? Else) : StStmt(Pos);
public sealed record StFor(StPos Pos, StExpr Var, StExpr From, StExpr To, StExpr? By, IReadOnlyList<StStmt> Body) : StStmt(Pos);
public sealed record StWhile(StPos Pos, StExpr Cond, IReadOnlyList<StStmt> Body) : StStmt(Pos);
public sealed record StRepeat(StPos Pos, IReadOnlyList<StStmt> Body, StExpr Until) : StStmt(Pos);
public sealed record StExit(StPos Pos) : StStmt(Pos);
public sealed record StReturn(StPos Pos) : StStmt(Pos);
/// <summary>Texte non analysé : conservé tel quel avec la raison (R-08).</summary>
public sealed record StUnknown(StPos Pos, string Text, string Reason) : StStmt(Pos);

public sealed class StSyntaxException(string message, StPos pos) : Exception(message)
{
    public StPos Pos { get; } = pos;
}

public static class StLexer
{
    private static readonly Regex ColonTag = new(
        @"\G(?:[A-Za-z_][A-Za-z0-9_]*(?::[0-9]+)?:(?:I|O|C)|S:[A-Za-z]+)(?![A-Za-z0-9_])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>
    /// Directive de repli de l'éditeur ST (« #region » / « #endregion ») : documentée par Rockwell (« About outlining in Structured Text routines »,
    /// Studio 5000 Logix Designer 37.00, section structured-text-editor) comme segment repliable défini par une ligne commençant par ce mot.
    /// Reconnue seulement en début de ligne et suivie d'une fin de mot ; sans effet sur l'exécution, traitée comme un commentaire.
    /// </summary>
    private static bool IsRegionDirective(string text, int i)
    {
        for (int k = i - 1; k >= 0 && text[k] != '\n'; k--)
            if (!char.IsWhiteSpace(text[k])) return false;
        foreach (var kw in new[] { "#endregion", "#region" })
        {
            if (string.Compare(text, i, kw, 0, kw.Length, StringComparison.OrdinalIgnoreCase) != 0) continue;
            int e = i + kw.Length;
            return e >= text.Length || !(char.IsAsciiLetterOrDigit(text[e]) || text[e] == '_');
        }
        return false;
    }

    private static readonly string[] Ops = ["[:=]", ":=", "<=", ">=", "<>", "**", "..", "(", ")", "[", "]", ",", ";", ":", ".", "+", "-", "*", "/", "=", "<", ">", "&"];

    /// <param name="lineNumbers">Numéro L5X de chaque ligne du texte (index = ligne physique).</param>
    public static List<Token> Lex(string text, IReadOnlyList<int> lineNumbers)
    {
        var tokens = new List<Token>();
        int i = 0, line = 0, col = 1;
        StPos Pos() => new(line < lineNumbers.Count ? lineNumbers[line] : line, col);
        void Advance(int n)
        {
            for (int k = 0; k < n; k++)
            {
                if (text[i] == '\n') { line++; col = 1; } else col++;
                i++;
            }
        }

        while (i < text.Length)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c)) { Advance(1); continue; }
            if (c == '#' && IsRegionDirective(text, i)) { while (i < text.Length && text[i] != '\n') Advance(1); continue; }
            if (c == '/' && Peek(text, i + 1) == '/') { while (i < text.Length && text[i] != '\n') Advance(1); continue; }
            if (c == '(' && Peek(text, i + 1) == '*') { SkipBlock(text, ref i, "*)", Advance, Pos()); continue; }
            if (c == '/' && Peek(text, i + 1) == '*') { SkipBlock(text, ref i, "*/", Advance, Pos()); continue; }

            var pos = Pos();
            int start = i;
            if (c == '\\' && i + 1 < text.Length && (char.IsAsciiLetter(text[i + 1]) || text[i + 1] == '_'))
            {
                // Préfixe « \ » devant un nom (chemin qualifié par programme). Conservé tel quel dans le nom ; sa portée n'est PAS interprétée.
                Advance(1);
                while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '_')) Advance(1);
                tokens.Add(new Token(TokKind.Ident, text[start..i], pos, start));
                continue;
            }
            if (char.IsAsciiLetter(c) && ColonTag.Match(text, i) is { Success: true } ct)
            {
                // Adresse à deux-points documentée de Logix : tag de module « Nom:I », « Nom:4:O », « Nom:C » ou bit d'état système « S:FS ».
                // Jetons reconnus par motif fermé (jamais un « : » quelconque, pour ne pas confondre avec « := » ou une étiquette).
                Advance(ct.Length);
                tokens.Add(new Token(TokKind.Ident, ct.Value, pos, start));
                continue;
            }
            if (char.IsAsciiLetter(c) || c == '_')
            {
                // Identifiants Logix : lettres ASCII, chiffres, « _ ». Tout autre caractère → erreur lexicale (jamais toléré).
                while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '_')) Advance(1);
                var word = text[start..i];
                // Littéral typé ou en base : 16#FF, 2#1010, T#5s (conservé brut)
                if (i < text.Length && text[i] == '#')
                {
                    Advance(1);
                    while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] is '_' or '.')) Advance(1);
                    tokens.Add(new Token(TokKind.Int, text[start..i], pos, start));
                }
                else tokens.Add(new Token(TokKind.Ident, word, pos, start));
                continue;
            }
            if (char.IsAsciiDigit(c))
            {
                var kind = TokKind.Int;
                while (i < text.Length && (char.IsAsciiDigit(text[i]) || text[i] == '_')) Advance(1);
                if (i < text.Length && text[i] == '#')
                {
                    Advance(1);
                    while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '_')) Advance(1);
                }
                else
                {
                    if (i + 1 < text.Length && text[i] == '.' && char.IsAsciiDigit(text[i + 1]))
                    {
                        kind = TokKind.Real; Advance(1);
                        while (i < text.Length && (char.IsAsciiDigit(text[i]) || text[i] == '_')) Advance(1);
                    }
                    if (i < text.Length && (text[i] is 'e' or 'E'))
                    {
                        int save = i;
                        int j = i + 1;
                        if (j < text.Length && text[j] is '+' or '-') j++;
                        if (j < text.Length && char.IsAsciiDigit(text[j]))
                        {
                            kind = TokKind.Real; Advance(j - i);
                            while (i < text.Length && char.IsAsciiDigit(text[i])) Advance(1);
                        }
                        else i = save;
                    }
                }
                tokens.Add(new Token(kind, text[start..i], pos, start));
                continue;
            }
            if (c == '\'' || c == '"')
            {
                Advance(1);
                while (i < text.Length && text[i] != c) { if (text[i] == '$' && i + 1 < text.Length) Advance(1); Advance(1); }
                if (i >= text.Length) throw new StSyntaxException("chaîne non terminée", pos);
                Advance(1);
                tokens.Add(new Token(TokKind.Str, text[start..i], pos, start));
                continue;
            }
            var op = Ops.FirstOrDefault(o => string.CompareOrdinal(text, i, o, 0, o.Length) == 0);
            if (op is null) throw new StSyntaxException($"caractère inattendu « {c} »", pos);
            Advance(op.Length);
            tokens.Add(new Token(TokKind.Op, op, pos, start));
        }
        tokens.Add(new Token(TokKind.Eof, "", Pos(), text.Length));
        return tokens;
    }

    private static char Peek(string s, int i) => i < s.Length ? s[i] : '\0';

    private static void SkipBlock(string text, ref int i, string end, Action<int> advance, StPos pos)
    {
        advance(2);
        while (i < text.Length && string.CompareOrdinal(text, i, end, 0, end.Length) != 0) advance(1);
        if (i >= text.Length) throw new StSyntaxException("commentaire non terminé", pos);
        advance(end.Length);
    }
}

/// <summary>Analyseur ST (sous-ensemble Logix 5000). Une instruction non comprise devient <see cref="StUnknown"/>.</summary>
public sealed class StParser
{
    private readonly List<Token> _t;
    private readonly string _text;
    private int _p;

    private StParser(List<Token> tokens, string text) { _t = tokens; _text = text; }

    public static IReadOnlyList<StStmt> Parse(IReadOnlyList<Mgr.Adapters.Logix.Source.StLine> lines)
    {
        var sb = new StringBuilder();
        var numbers = new List<int>();
        for (int k = 0; k < lines.Count; k++)
        {
            if (k > 0) sb.Append('\n');
            // Une ligne CDATA peut contenir elle-même des retours à la ligne : chaque sous-ligne garde le numéro L5X.
            var parts = lines[k].Text.Replace("\r\n", "\n").Split('\n');
            sb.Append(string.Join('\n', parts));
            foreach (var _ in parts) numbers.Add(lines[k].Number);
        }
        var text = sb.ToString();
        List<Token> tokens;
        try { tokens = StLexer.Lex(text, numbers); }
        catch (StSyntaxException ex)
        {
            return [new StUnknown(ex.Pos, text, $"erreur lexicale : {ex.Message}")];
        }
        var parser = new StParser(tokens, text);
        return parser.StatementList(isTopLevel: true);
    }

    /// <summary>Analyse une expression isolée (ex. cible d'alias « P101.Debit »).</summary>
    public static StExpr ParseExpression(string text)
    {
        var tokens = StLexer.Lex(text, [0]);
        var parser = new StParser(tokens, text);
        var e = parser.Expr();
        if (parser.Cur.Kind != TokKind.Eof) throw new StSyntaxException($"fin d'expression attendue, « {parser.Cur.Text} » trouvé", parser.Cur.Pos);
        return e;
    }

    private Token Cur => _t[_p];
    private bool IsKw(string kw) => Cur.Kind == TokKind.Ident && string.Equals(Cur.Text, kw, StringComparison.OrdinalIgnoreCase);
    private bool IsOp(string op) => Cur.Kind == TokKind.Op && Cur.Text == op;

    private Token Next() => _t[_p++];

    private void ExpectOp(string op)
    {
        if (!IsOp(op)) throw new StSyntaxException($"« {op} » attendu, « {Cur.Text} » trouvé", Cur.Pos);
        _p++;
    }

    private void ExpectKw(string kw)
    {
        if (!IsKw(kw)) throw new StSyntaxException($"« {kw} » attendu, « {Cur.Text} » trouvé", Cur.Pos);
        _p++;
    }

    private static readonly string[] BlockEnds = ["END_IF", "ELSIF", "ELSE", "END_CASE", "END_FOR", "END_WHILE", "UNTIL", "END_REPEAT"];

    private bool AtBlockEnd() => Cur.Kind == TokKind.Eof || BlockEnds.Any(IsKw) || IsCaseLabelStart();

    private bool _inCase;

    // Dans un CASE, une étiquette « 1: » ou « 1, 2: » ou « 1..3: » commence une nouvelle branche.
    private bool IsCaseLabelStart()
    {
        if (!_inCase) return false;
        int q = _p;
        while (true)
        {
            if (q < _t.Count && _t[q].Kind == TokKind.Op && _t[q].Text == "-") q++;
            if (q >= _t.Count || (_t[q].Kind != TokKind.Int && _t[q].Kind != TokKind.Ident)) return false;
            q++;
            if (q < _t.Count && _t[q].Kind == TokKind.Op && _t[q].Text == "..")
            {
                q++;
                if (q < _t.Count && _t[q].Kind == TokKind.Op && _t[q].Text == "-") q++;
                if (q >= _t.Count || _t[q].Kind != TokKind.Int) return false;
                q++;
            }
            if (q < _t.Count && _t[q].Kind == TokKind.Op && _t[q].Text == ",") { q++; continue; }
            return q < _t.Count && _t[q].Kind == TokKind.Op && _t[q].Text == ":";
        }
    }

    private List<StStmt> StatementList(bool isTopLevel = false)
    {
        var list = new List<StStmt>();
        while (Cur.Kind != TokKind.Eof && (isTopLevel || !AtBlockEnd()))
        {
            if (IsOp(";")) { _p++; continue; }
            int start = _p;
            try
            {
                list.Add(Statement());
            }
            catch (StSyntaxException ex)
            {
                list.Add(Recover(start, ex));
            }
        }
        return list;
    }

    /// <summary>Reprise : conserve le texte brut jusqu'au prochain « ; » au niveau courant.</summary>
    private StUnknown Recover(int start, StSyntaxException ex)
    {
        _p = start;
        var pos = Cur.Pos;
        int from = Cur.Offset;
        while (Cur.Kind != TokKind.Eof && !IsOp(";")) _p++;
        int to = Cur.Offset;
        if (IsOp(";")) _p++;
        if (_p == start) _p++; // garantit la progression
        return new StUnknown(pos, _text[from..to].Trim(), $"syntaxe non reconnue : {ex.Message} (ligne {ex.Pos.Line}, colonne {ex.Pos.Column})");
    }

    private StStmt Statement()
    {
        var pos = Cur.Pos;
        if (IsKw("IF")) return If();
        if (IsKw("CASE")) return Case();
        if (IsKw("FOR")) return For();
        if (IsKw("WHILE"))
        {
            _p++;
            var cond = Expr();
            ExpectKw("DO");
            var body = StatementList();
            ExpectKw("END_WHILE");
            OptSemi();
            return new StWhile(pos, cond, body);
        }
        if (IsKw("REPEAT"))
        {
            _p++;
            var body = StatementList();
            ExpectKw("UNTIL");
            var cond = Expr();
            ExpectKw("END_REPEAT");
            OptSemi();
            return new StRepeat(pos, body, cond);
        }
        if (IsKw("EXIT")) { _p++; ExpectOp(";"); return new StExit(pos); }
        if (IsKw("RETURN")) { _p++; ExpectOp(";"); return new StReturn(pos); }

        var target = Postfix();
        if (IsOp(":=") || IsOp("[:=]"))
        {
            bool nonRetentive = Next().Text == "[:=]";
            var value = Expr();
            ExpectOp(";");
            return new StAssign(pos, target, value, nonRetentive);
        }
        if (target is StCall call)
        {
            ExpectOp(";");
            return new StCallStmt(pos, call);
        }
        throw new StSyntaxException("affectation ou appel attendu", Cur.Pos);
    }

    private void OptSemi() { if (IsOp(";")) _p++; }

    private StStmt If()
    {
        var pos = Cur.Pos;
        ExpectKw("IF");
        var branches = new List<(StExpr, IReadOnlyList<StStmt>)>();
        var cond = Expr();
        ExpectKw("THEN");
        branches.Add((cond, StatementList()));
        List<StStmt>? elseBody = null;
        while (true)
        {
            if (IsKw("ELSIF"))
            {
                _p++;
                var c = Expr();
                ExpectKw("THEN");
                branches.Add((c, StatementList()));
            }
            else if (IsKw("ELSE"))
            {
                _p++;
                elseBody = StatementList();
            }
            else break;
        }
        ExpectKw("END_IF");
        OptSemi();
        return new StIf(pos, branches, elseBody);
    }

    private StStmt Case()
    {
        var pos = Cur.Pos;
        ExpectKw("CASE");
        var sel = Expr();
        ExpectKw("OF");
        var branches = new List<StCaseBranch>();
        List<StStmt>? elseBody = null;
        bool saved = _inCase;
        _inCase = true;
        try
        {
            while (!IsKw("END_CASE") && !IsKw("ELSE") && Cur.Kind != TokKind.Eof)
            {
                if (!IsCaseLabelStart()) throw new StSyntaxException("étiquette de CASE attendue", Cur.Pos);
                var labels = new List<string>();
                var sb = new StringBuilder();
                while (!IsOp(":"))
                {
                    var tok = Next();
                    if (tok.Kind == TokKind.Op && tok.Text == ",") { labels.Add(sb.ToString()); sb.Clear(); }
                    else sb.Append(tok.Text);
                }
                labels.Add(sb.ToString());
                ExpectOp(":");
                branches.Add(new StCaseBranch(labels, StatementList()));
            }
            if (IsKw("ELSE")) { _p++; _inCase = false; elseBody = StatementList(); }
        }
        finally { _inCase = saved; }
        ExpectKw("END_CASE");
        OptSemi();
        return new StCase(pos, sel, branches, elseBody);
    }

    private StStmt For()
    {
        var pos = Cur.Pos;
        ExpectKw("FOR");
        var v = Postfix();
        ExpectOp(":=");
        var from = Expr();
        ExpectKw("TO");
        var to = Expr();
        StExpr? by = null;
        if (IsKw("BY")) { _p++; by = Expr(); }
        ExpectKw("DO");
        bool saved = _inCase; _inCase = false;
        var body = StatementList();
        _inCase = saved;
        ExpectKw("END_FOR");
        OptSemi();
        return new StFor(pos, v, from, to, by, body);
    }

    // Précédence (de la plus faible à la plus forte) : OR, XOR, AND/&, comparaison (= <>), relation (< > <= >=),
    // addition, multiplication (* / MOD), puissance (**), unaire (NOT, -), postfixe.
    private StExpr Expr() => Binary(0);

    private static readonly string[][] Levels =
    [
        ["OR"], ["XOR"], ["AND", "&"], ["=", "<>"], ["<", ">", "<=", ">="], ["+", "-"], ["*", "/", "MOD"], ["**"],
    ];

    private string? MatchLevel(int level)
    {
        foreach (var op in Levels[level])
        {
            if (char.IsLetter(op[0]) ? IsKw(op) : IsOp(op)) return op;
        }
        return null;
    }

    private StExpr Binary(int level)
    {
        if (level == Levels.Length) return Unary();
        var left = Binary(level + 1);
        while (MatchLevel(level) is { } op)
        {
            _p++;
            var right = Binary(level + 1);
            left = new StBinary(left.Pos, op == "&" ? "AND" : op, left, right);
        }
        return left;
    }

    private StExpr Unary()
    {
        var pos = Cur.Pos;
        if (IsKw("NOT")) { _p++; return new StUnary(pos, "NOT", Unary()); }
        if (IsOp("-")) { _p++; return new StUnary(pos, "-", Unary()); }
        if (IsOp("+")) { _p++; return Unary(); }
        return Postfix();
    }

    private StExpr Postfix()
    {
        var e = Primary();
        while (true)
        {
            var pos = e.Pos;
            if (IsOp("."))
            {
                _p++;
                if (IsOp("["))
                {
                    _p++;
                    var bitIndex = Expr();
                    ExpectOp("]");
                    e = new StBitVar(pos, e, bitIndex);
                    continue;
                }
                var tok = Next();
                if (tok.Kind == TokKind.Ident) e = new StMember(pos, e, tok.Text);
                else if (tok.Kind == TokKind.Int && int.TryParse(tok.Text, out var bit)) e = new StBit(pos, e, bit);
                else throw new StSyntaxException("membre ou numéro de bit attendu après « . »", tok.Pos);
            }
            else if (IsOp("["))
            {
                _p++;
                var idx = new List<StExpr> { Expr() };
                while (IsOp(",")) { _p++; idx.Add(Expr()); }
                ExpectOp("]");
                e = new StIndex(pos, e, idx);
            }
            else return e;
        }
    }

    private StExpr Primary()
    {
        var tok = Cur;
        switch (tok.Kind)
        {
            case TokKind.Int:
            case TokKind.Real:
            case TokKind.Str:
                _p++;
                return new StLiteral(tok.Pos, tok.Text, tok.Kind);
            case TokKind.Ident:
                if (IsKeyword(tok.Text)) throw new StSyntaxException($"mot-clé « {tok.Text} » inattendu", tok.Pos);
                _p++;
                if (string.Equals(tok.Text, "TRUE", StringComparison.OrdinalIgnoreCase) || string.Equals(tok.Text, "FALSE", StringComparison.OrdinalIgnoreCase))
                    return new StLiteral(tok.Pos, tok.Text.ToUpperInvariant(), TokKind.Ident);
                if (IsOp("("))
                {
                    _p++;
                    var args = new List<StExpr>();
                    if (!IsOp(")"))
                    {
                        args.Add(IsOp(",") ? new StOmitted(Cur.Pos) : Expr());
                        while (IsOp(",")) { _p++; args.Add(IsOp(",") || IsOp(")") ? new StOmitted(Cur.Pos) : Expr()); }
                    }
                    ExpectOp(")");
                    return new StCall(tok.Pos, tok.Text, args);
                }
                return new StName(tok.Pos, tok.Text);
            case TokKind.Op when tok.Text == "(":
                _p++;
                var inner = Expr();
                ExpectOp(")");
                return inner;
            default:
                throw new StSyntaxException($"expression attendue, « {tok.Text} » trouvé", tok.Pos);
        }
    }

    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "IF", "THEN", "ELSIF", "ELSE", "END_IF", "CASE", "OF", "END_CASE", "FOR", "TO", "BY", "DO", "END_FOR",
        "WHILE", "END_WHILE", "REPEAT", "UNTIL", "END_REPEAT", "EXIT", "RETURN", "AND", "OR", "XOR", "NOT", "MOD",
    };

    private static bool IsKeyword(string s) => Keywords.Contains(s);
}

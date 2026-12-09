namespace Mgr.Core.St;

/// <summary>
/// Analyseur syntaxique du sous-ensemble ST (J3) : affectations, appels, IF/ELSIF/ELSE, CASE, FOR, WHILE, REPEAT, EXIT, RETURN.
/// Précédence des opérateurs : IEC 61131-3 (** > unaire/NOT > * / MOD > + - > comparaisons > = &lt;&gt; > AND/&amp; > XOR > OR).
/// ATTENTION : la précédence propre à Logix 5000 n'a pas encore été confrontée à la documentation Rockwell (à vérifier).
/// En cas d'erreur, l'instruction fautive devient un <see cref="UnparsedStmt"/> et l'analyse reprend à l'instruction suivante.
/// </summary>
public static class StParser
{
    public static StParseResult Parse(IReadOnlyList<StLine> lines) => new Impl(StLexer.Tokenize(lines)).Run();

    public static StParseResult ParseText(string text) => new Impl(StLexer.TokenizeText(text)).Run();

    private sealed class ParseException : Exception
    {
        public ParseException(string message, Token token) : base(message) { Token = token; }
        public Token Token { get; }
    }

    private sealed class Impl
    {
        private readonly LexResult _lex;
        private readonly List<Token> _t;
        private readonly List<StDiagnostic> _diags;
        private int _p;

        public Impl(LexResult lex)
        {
            _lex = lex;
            _t = lex.Tokens.ToList();
            _diags = lex.Diagnostics.ToList();
        }

        public StParseResult Run()
        {
            List<Stmt> stmts = ParseBlock(Array.Empty<string>(), null);
            return new StParseResult(stmts, _diags);
        }

        // ---- utilitaires ----
        private Token Cur => _t[_p];
        private Token Following => _t[Math.Min(_p + 1, _t.Count - 1)];
        private bool AtEnd => Cur.Kind == TokenKind.EndOfFile;
        private static SourcePos Pos(Token t) => new(t.Line, t.Column);
        private bool IsKw(string k) => Cur.Kind == TokenKind.Keyword && Cur.Upper == k;
        private bool IsSym(string s) => Cur.Kind == TokenKind.Symbol && Cur.Text == s;

        private Token Advance()
        {
            Token t = Cur;
            if (!AtEnd) _p++;
            return t;
        }

        private Token ExpectKw(string k)
        {
            if (!IsKw(k)) throw new ParseException($"'{k}' attendu", Cur);
            return Advance();
        }

        private Token ExpectSym(string s)
        {
            if (!IsSym(s)) throw new ParseException($"'{s}' attendu", Cur);
            return Advance();
        }

        // ---- blocs et reprise sur erreur ----
        private List<Stmt> ParseBlock(string[] terminators, Func<bool>? stop)
        {
            var list = new List<Stmt>();
            while (!AtEnd)
            {
                if (Cur.Kind == TokenKind.Keyword && Array.IndexOf(terminators, Cur.Upper) >= 0) break;
                if (stop != null && stop()) break;
                if (IsSym(";")) { Advance(); continue; } // instruction vide tolérée

                int startIndex = _p;
                try
                {
                    list.Add(ParseStatement());
                }
                catch (ParseException ex)
                {
                    _diags.Add(new StDiagnostic(ex.Message, ex.Token.Line, ex.Token.Column));
                    list.Add(Recover(startIndex, terminators));
                }
            }
            return list;
        }

        private UnparsedStmt Recover(int startIndex, string[] terminators)
        {
            if (_p < startIndex) _p = startIndex;
            Token first = _t[startIndex];
            if (_p == startIndex && !AtEnd) Advance(); // toujours consommer au moins un jeton
            while (!AtEnd)
            {
                if (IsSym(";")) { Advance(); break; }
                if (Cur.Kind == TokenKind.Keyword && Array.IndexOf(terminators, Cur.Upper) >= 0) break;
                Advance();
            }
            Token last = _t[Math.Max(_p - 1, startIndex)];
            int length = Math.Max(0, last.Offset + last.Text.Length - first.Offset);
            string text = _lex.Source.Substring(first.Offset, Math.Min(length, _lex.Source.Length - first.Offset));
            return new UnparsedStmt(Pos(first), text);
        }

        // ---- instructions ----
        private Stmt ParseStatement()
        {
            Token t = Cur;
            if (t.Kind == TokenKind.Keyword)
            {
                switch (t.Upper)
                {
                    case "IF": return ParseIf();
                    case "CASE": return ParseCase();
                    case "FOR": return ParseFor();
                    case "WHILE": return ParseWhile();
                    case "REPEAT": return ParseRepeat();
                    case "EXIT":
                        Advance();
                        ExpectSym(";");
                        return new ExitStmt(Pos(t));
                    case "RETURN":
                        Advance();
                        ExpectSym(";");
                        return new ReturnStmt(Pos(t));
                    default:
                        throw new ParseException($"Mot-clé inattendu '{t.Text}'", t);
                }
            }
            if (t.Kind != TokenKind.Identifier)
                throw new ParseException($"Début d'instruction inattendu '{t.Text}'", t);

            Expr target = ParsePostfix();
            if (IsSym(":="))
            {
                Advance();
                Expr value = ParseExpr();
                ExpectSym(";");
                return new AssignStmt(Pos(t), target, value);
            }
            if (target is CallExpr call)
            {
                ExpectSym(";");
                return new CallStmt(Pos(t), call);
            }
            throw new ParseException("':=' ou appel attendu", Cur);
        }

        private Stmt ParseIf()
        {
            Token start = ExpectKw("IF");
            Expr cond = ParseExpr();
            ExpectKw("THEN");
            string[] stops = { "ELSIF", "ELSE", "END_IF" };
            List<Stmt> then = ParseBlock(stops, null);
            var elsifs = new List<ElsIfBranch>();
            while (IsKw("ELSIF"))
            {
                Token e = Advance();
                Expr c = ParseExpr();
                ExpectKw("THEN");
                List<Stmt> body = ParseBlock(stops, null);
                elsifs.Add(new ElsIfBranch(Pos(e), c, body));
            }
            List<Stmt>? els = null;
            if (IsKw("ELSE"))
            {
                Advance();
                els = ParseBlock(new[] { "END_IF" }, null);
            }
            ExpectKw("END_IF");
            ExpectSym(";");
            return new IfStmt(Pos(start), cond, then, elsifs, els);
        }

        private Stmt ParseCase()
        {
            Token start = ExpectKw("CASE");
            Expr selector = ParseExpr();
            ExpectKw("OF");
            var branches = new List<CaseBranch>();
            Func<bool> nextLabel = () => Cur.Kind == TokenKind.Integer || (IsSym("-") && Following.Kind == TokenKind.Integer);

            while (!AtEnd && !IsKw("ELSE") && !IsKw("END_CASE"))
            {
                Token labelStart = Cur;
                var labels = new List<CaseLabel>();
                while (true)
                {
                    Expr from = ParseCaseValue();
                    Expr? to = null;
                    if (IsSym("..")) { Advance(); to = ParseCaseValue(); }
                    labels.Add(new CaseLabel(from, to));
                    if (IsSym(",")) { Advance(); continue; }
                    break;
                }
                ExpectSym(":");
                List<Stmt> body = ParseBlock(new[] { "ELSE", "END_CASE" }, nextLabel);
                branches.Add(new CaseBranch(Pos(labelStart), labels, body));
            }
            List<Stmt>? els = null;
            if (IsKw("ELSE"))
            {
                Advance();
                els = ParseBlock(new[] { "END_CASE" }, null);
            }
            ExpectKw("END_CASE");
            ExpectSym(";");
            return new CaseStmt(Pos(start), selector, branches, els);
        }

        private Expr ParseCaseValue()
        {
            Token t = Cur;
            if (IsSym("-"))
            {
                Advance();
                if (Cur.Kind != TokenKind.Integer)
                    throw new ParseException("Étiquette CASE entière attendue", Cur);
                Token n = Advance();
                return new UnaryExpr(Pos(t), "-", new IntLiteral(Pos(n), n.Text));
            }
            if (Cur.Kind == TokenKind.Integer)
            {
                Advance();
                return new IntLiteral(Pos(t), t.Text);
            }
            throw new ParseException("Étiquette CASE entière attendue", t);
        }

        private Stmt ParseFor()
        {
            Token start = ExpectKw("FOR");
            Expr variable = ParsePostfix();
            ExpectSym(":=");
            Expr from = ParseExpr();
            ExpectKw("TO");
            Expr to = ParseExpr();
            Expr? by = null;
            if (IsKw("BY")) { Advance(); by = ParseExpr(); }
            ExpectKw("DO");
            List<Stmt> body = ParseBlock(new[] { "END_FOR" }, null);
            ExpectKw("END_FOR");
            ExpectSym(";");
            return new ForStmt(Pos(start), variable, from, to, by, body);
        }

        private Stmt ParseWhile()
        {
            Token start = ExpectKw("WHILE");
            Expr cond = ParseExpr();
            ExpectKw("DO");
            List<Stmt> body = ParseBlock(new[] { "END_WHILE" }, null);
            ExpectKw("END_WHILE");
            ExpectSym(";");
            return new WhileStmt(Pos(start), cond, body);
        }

        private Stmt ParseRepeat()
        {
            Token start = ExpectKw("REPEAT");
            List<Stmt> body = ParseBlock(new[] { "UNTIL" }, null);
            ExpectKw("UNTIL");
            Expr until = ParseExpr();
            ExpectKw("END_REPEAT");
            ExpectSym(";");
            return new RepeatStmt(Pos(start), body, until);
        }

        // ---- expressions (précédence croissante) ----
        private Expr ParseExpr() => ParseOr();

        private Expr ParseOr()
        {
            Expr left = ParseXor();
            while (IsKw("OR"))
            {
                Token o = Advance();
                left = new BinaryExpr(Pos(o), "OR", left, ParseXor());
            }
            return left;
        }

        private Expr ParseXor()
        {
            Expr left = ParseAnd();
            while (IsKw("XOR"))
            {
                Token o = Advance();
                left = new BinaryExpr(Pos(o), "XOR", left, ParseAnd());
            }
            return left;
        }

        private Expr ParseAnd()
        {
            Expr left = ParseEquality();
            while (IsKw("AND") || IsSym("&"))
            {
                Token o = Advance();
                left = new BinaryExpr(Pos(o), "AND", left, ParseEquality());
            }
            return left;
        }

        private Expr ParseEquality()
        {
            Expr left = ParseComparison();
            while (IsSym("=") || IsSym("<>"))
            {
                Token o = Advance();
                left = new BinaryExpr(Pos(o), o.Text, left, ParseComparison());
            }
            return left;
        }

        private Expr ParseComparison()
        {
            Expr left = ParseAdd();
            while (IsSym("<") || IsSym(">") || IsSym("<=") || IsSym(">="))
            {
                Token o = Advance();
                left = new BinaryExpr(Pos(o), o.Text, left, ParseAdd());
            }
            return left;
        }

        private Expr ParseAdd()
        {
            Expr left = ParseMul();
            while (IsSym("+") || IsSym("-"))
            {
                Token o = Advance();
                left = new BinaryExpr(Pos(o), o.Text, left, ParseMul());
            }
            return left;
        }

        private Expr ParseMul()
        {
            Expr left = ParseUnary();
            while (IsSym("*") || IsSym("/") || IsKw("MOD"))
            {
                Token o = Advance();
                string op = o.Kind == TokenKind.Keyword ? o.Upper : o.Text;
                left = new BinaryExpr(Pos(o), op, left, ParseUnary());
            }
            return left;
        }

        private Expr ParseUnary()
        {
            if (IsKw("NOT") || IsSym("-") || IsSym("+"))
            {
                Token o = Advance();
                string op = o.Kind == TokenKind.Keyword ? o.Upper : o.Text;
                return new UnaryExpr(Pos(o), op, ParseUnary());
            }
            return ParsePower();
        }

        private Expr ParsePower()
        {
            Expr left = ParsePostfix();
            while (IsSym("**"))
            {
                Token o = Advance();
                left = new BinaryExpr(Pos(o), "**", left, ParsePostfix());
            }
            return left;
        }

        private Expr ParsePostfix()
        {
            Expr e = ParsePrimary();
            while (true)
            {
                if (IsSym("."))
                {
                    Advance();
                    if (Cur.Kind != TokenKind.Identifier && Cur.Kind != TokenKind.Integer)
                        throw new ParseException("Nom de membre ou numéro de bit attendu après '.'", Cur);
                    Token m = Advance();
                    e = new MemberExpr(Pos(m), e, m.Text);
                }
                else if (IsSym("["))
                {
                    Token open = Advance();
                    var indices = new List<Expr> { ParseExpr() };
                    while (IsSym(",")) { Advance(); indices.Add(ParseExpr()); }
                    ExpectSym("]");
                    e = new IndexExpr(Pos(open), e, indices);
                }
                else if (IsSym("(") && e is NameExpr callee)
                {
                    Advance();
                    var args = new List<Expr>();
                    if (!IsSym(")"))
                    {
                        args.Add(ParseExpr());
                        while (IsSym(",")) { Advance(); args.Add(ParseExpr()); }
                    }
                    ExpectSym(")");
                    e = new CallExpr(callee.Pos, callee.Name, args);
                }
                else
                {
                    break;
                }
            }
            return e;
        }

        private Expr ParsePrimary()
        {
            Token t = Cur;
            switch (t.Kind)
            {
                case TokenKind.Integer:
                    Advance();
                    return new IntLiteral(Pos(t), t.Text);
                case TokenKind.Real:
                    Advance();
                    return new RealLiteral(Pos(t), t.Text);
                case TokenKind.String:
                    Advance();
                    return new StringLiteral(Pos(t), t.Text);
                case TokenKind.Identifier:
                    Advance();
                    return new NameExpr(Pos(t), t.Text);
                case TokenKind.Keyword when t.Upper == "TRUE" || t.Upper == "FALSE":
                    Advance();
                    return new BoolLiteral(Pos(t), t.Upper == "TRUE");
                case TokenKind.Symbol when t.Text == "(":
                    Advance();
                    Expr inner = ParseExpr();
                    ExpectSym(")");
                    return new ParenExpr(Pos(t), inner);
            }
            string found = t.Kind == TokenKind.EndOfFile ? "fin du texte" : t.Text;
            throw new ParseException($"Expression attendue, trouvé '{found}'", t);
        }
    }
}

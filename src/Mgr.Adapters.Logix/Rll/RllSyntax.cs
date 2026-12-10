namespace Mgr.Adapters.Logix.Rll;

/// <summary>Opérande brut d'une instruction : texte et position (décalage de caractère base 1 dans le texte du rung).</summary>
public sealed record RllOperand(string Text, int Column);

public abstract record RllNode(int Column);
public sealed record RllInstr(int Column, string Name, IReadOnlyList<RllOperand> Operands) : RllNode(Column);
/// <summary>Branche parallèle : chaque jambe est une séquence (éventuellement vide = fil direct).</summary>
public sealed record RllBranch(int Column, IReadOnlyList<IReadOnlyList<RllNode>> Legs) : RllNode(Column);

public sealed class RllSyntaxException(string message, int column) : Exception(message)
{
    public int Column { get; } = column;
}

/// <summary>
/// Analyseur du texte d'un rung Logix : <c>XIC(a)[XIO(b),OTE(c)]OTE(d);</c>.
/// Grammaire : rung := séquence ';' ; séquence := (instruction | branche)* ;
/// branche := '[' séquence (',' séquence)* ']' ; instruction := NOM '(' opérande (',' opérande)* ')'.
/// Aucune devinette : un texte qui ne suit pas strictement cette grammaire est rejeté en entier.
/// </summary>
public static class RllParser
{
    public static IReadOnlyList<RllNode> Parse(string text)
    {
        var p = new Reader(text);
        var seq = p.Sequence(inBranch: false);
        p.SkipWs();
        if (p.Eof) throw new RllSyntaxException("« ; » de fin de rung absent", p.Column);
        if (p.Peek != ';') throw new RllSyntaxException($"caractère inattendu « {p.Peek} »", p.Column);
        p.Next();
        p.SkipWs();
        if (!p.Eof) throw new RllSyntaxException("texte après le « ; » de fin de rung", p.Column);
        return seq;
    }

    private sealed class Reader(string s)
    {
        private int _i;
        public bool Eof => _i >= s.Length;
        public char Peek => s[_i];
        public int Column => _i + 1;
        public void Next() => _i++;
        public void SkipWs() { while (!Eof && char.IsWhiteSpace(Peek)) _i++; }

        public List<RllNode> Sequence(bool inBranch)
        {
            var list = new List<RllNode>();
            while (true)
            {
                SkipWs();
                if (Eof || Peek == ';' || (inBranch && Peek is ',' or ']')) return list;
                if (Peek == '[') list.Add(Branch());
                else if (IsNameStart(Peek)) list.Add(Instruction());
                else throw new RllSyntaxException($"caractère inattendu « {Peek} »", Column);
            }
        }

        private RllBranch Branch()
        {
            int col = Column;
            Next(); // [
            var legs = new List<IReadOnlyList<RllNode>> { Sequence(true) };
            while (true)
            {
                SkipWs();
                if (Eof) throw new RllSyntaxException("« ] » attendu", Column);
                if (Peek == ',') { Next(); legs.Add(Sequence(true)); }
                else if (Peek == ']') { Next(); return new RllBranch(col, legs); }
                else throw new RllSyntaxException($"« , » ou « ] » attendu, « {Peek} » trouvé", Column);
            }
        }

        private RllInstr Instruction()
        {
            int col = Column;
            int start = _i;
            while (!Eof && (char.IsAsciiLetterOrDigit(Peek) || Peek == '_')) Next();
            var name = s[start.._i];
            SkipWs();
            if (Eof || Peek != '(') throw new RllSyntaxException($"« ( » attendu après {name}", Column);
            Next();
            var operands = new List<RllOperand>();
            SkipWs();
            if (!Eof && Peek == ')') { Next(); return new RllInstr(col, name, operands); }
            while (true)
            {
                operands.Add(Operand());
                if (Eof) throw new RllSyntaxException("« ) » attendu", Column);
                if (Peek == ',') { Next(); continue; }
                if (Peek == ')') { Next(); return new RllInstr(col, name, operands); }
                throw new RllSyntaxException($"« , » ou « ) » attendu, « {Peek} » trouvé", Column);
            }
        }

        /// <summary>Texte brut jusqu'à « , » ou « ) » de niveau 0 ; parenthèses, crochets et chaînes équilibrés.</summary>
        private RllOperand Operand()
        {
            SkipWs();
            int col = Column;
            int start = _i;
            int paren = 0, bracket = 0;
            while (!Eof)
            {
                char c = Peek;
                if (c == '\'' || c == '"')
                {
                    char q = c; Next();
                    while (!Eof && Peek != q) { if (Peek == '$') Next(); if (!Eof) Next(); }
                    if (Eof) throw new RllSyntaxException("chaîne non terminée", col);
                    Next();
                    continue;
                }
                if (paren == 0 && bracket == 0 && (c == ',' || c == ')')) break;
                if (c == '(') paren++;
                else if (c == ')') paren--;
                else if (c == '[') bracket++;
                else if (c == ']') { bracket--; if (bracket < 0) throw new RllSyntaxException("« ] » sans « [ »", Column); }
                else if (c == ';') throw new RllSyntaxException("« ; » dans un opérande", Column);
                Next();
            }
            var text = s[start.._i].Trim();
            if (text.Length == 0) throw new RllSyntaxException("opérande vide", col);
            if (paren != 0 || bracket != 0) throw new RllSyntaxException("parenthèses ou crochets non équilibrés dans l'opérande", col);
            return new RllOperand(text, col);
        }

        private static bool IsNameStart(char c) => char.IsAsciiLetter(c) || c == '_';
    }
}

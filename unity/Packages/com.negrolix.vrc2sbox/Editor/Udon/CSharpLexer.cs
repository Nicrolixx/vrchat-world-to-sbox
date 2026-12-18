using System.Collections.Generic;

namespace VRC2Sbox.Exporter
{
    internal enum TokKind
    {
        Ident,
        Number,
        Punct,
        String,
        Char,
        Directive
    }

    internal struct Tok
    {
        public TokKind Kind;
        public int Start;
        public int Length;
        public string Text;

        public int End { get { return Start + Length; } }

        public bool Is(string text)
        {
            return Text == text;
        }

        public override string ToString()
        {
            return Kind + ":" + Text;
        }
    }

    /// <summary>
    /// Minimal C# lexer: recognizes identifiers, punctuation, literals (regular, verbatim, nested interpolated
    /// strings, chars) and preprocessor directives. Comments are skipped.
    /// Good enough to rewrite UdonSharp sources without touching string/comment contents.
    /// </summary>
    internal static class CSharpLexer
    {
        static bool IsIdentStart(char c)
        {
            return char.IsLetter(c) || c == '_';
        }

        static bool IsIdentPart(char c)
        {
            return char.IsLetterOrDigit(c) || c == '_';
        }

        public static List<Tok> Lex(string src)
        {
            var toks = new List<Tok>();
            int n = src.Length;
            int i = 0;
            bool lineStart = true;
            while (i < n)
            {
                char c = src[i];
                if (c == '\n')
                {
                    lineStart = true;
                    i++;
                    continue;
                }
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }
                if (c == '#' && lineStart)
                {
                    int s = i;
                    while (i < n && src[i] != '\n' && src[i] != '\r') i++;
                    Add(toks, src, TokKind.Directive, s, i);
                    continue;
                }
                lineStart = false;

                char next = i + 1 < n ? src[i + 1] : '\0';
                char next2 = i + 2 < n ? src[i + 2] : '\0';

                // Comments
                if (c == '/' && next == '/')
                {
                    while (i < n && src[i] != '\n') i++;
                    continue;
                }
                if (c == '/' && next == '*')
                {
                    int e = src.IndexOf("*/", i + 2, System.StringComparison.Ordinal);
                    i = e < 0 ? n : e + 2;
                    continue;
                }

                // Strings
                if (c == '"' || (c == '@' && next == '"') || (c == '$' && (next == '"' || (next == '@' && next2 == '"'))) || (c == '@' && next == '$' && next2 == '"'))
                {
                    int s = i;
                    i = SkipString(src, i);
                    Add(toks, src, TokKind.String, s, i);
                    continue;
                }
                if (c == '\'')
                {
                    int s = i;
                    i = SkipChar(src, i);
                    Add(toks, src, TokKind.Char, s, i);
                    continue;
                }

                // Identifiers (including @verbatim)
                if (IsIdentStart(c) || (c == '@' && IsIdentStart(next)))
                {
                    int s = i;
                    i++;
                    while (i < n && IsIdentPart(src[i])) i++;
                    Add(toks, src, TokKind.Ident, s, i);
                    continue;
                }

                // Numbers
                if (char.IsDigit(c) || (c == '.' && char.IsDigit(next)))
                {
                    int s = i;
                    i++;
                    while (i < n)
                    {
                        char d = src[i];
                        if (char.IsLetterOrDigit(d) || d == '_') { i++; continue; }
                        if (d == '.' && i + 1 < n && char.IsDigit(src[i + 1])) { i++; continue; }
                        if ((d == '+' || d == '-') && (src[i - 1] == 'e' || src[i - 1] == 'E') && !src.Substring(s, i - s).StartsWith("0x")) { i++; continue; }
                        break;
                    }
                    Add(toks, src, TokKind.Number, s, i);
                    continue;
                }

                Add(toks, src, TokKind.Punct, i, i + 1);
                i++;
            }
            return toks;
        }

        static void Add(List<Tok> toks, string src, TokKind kind, int start, int end)
        {
            toks.Add(new Tok { Kind = kind, Start = start, Length = end - start, Text = src.Substring(start, end - start) });
        }

        static int SkipChar(string s, int i)
        {
            int n = s.Length;
            i++; // '
            while (i < n && s[i] != '\'' && s[i] != '\n')
            {
                if (s[i] == '\\') i++;
                i++;
            }
            return i < n ? i + 1 : n;
        }

        /// <summary>Skips a string literal starting at i (", @", $", $@", @$"). Returns the index after its end.</summary>
        public static int SkipString(string s, int i)
        {
            int n = s.Length;
            bool verbatim = false, interp = false;
            while (i < n && s[i] != '"')
            {
                if (s[i] == '@') verbatim = true;
                else if (s[i] == '$') interp = true;
                i++;
            }
            i++; // opening quote
            while (i < n)
            {
                char c = s[i];
                if (verbatim)
                {
                    if (c == '"')
                    {
                        if (i + 1 < n && s[i + 1] == '"') { i += 2; continue; }
                        return i + 1;
                    }
                }
                else
                {
                    if (c == '\\') { i += 2; continue; }
                    if (c == '"') return i + 1;
                    if (c == '\n') return i; // unterminated string
                }
                if (interp && c == '{')
                {
                    if (i + 1 < n && s[i + 1] == '{') { i += 2; continue; }
                    i = SkipHole(s, i + 1);
                    continue;
                }
                i++;
            }
            return n;
        }

        /// <summary>Skips the code of an interpolation hole up to the matching closing brace.</summary>
        static int SkipHole(string s, int i)
        {
            int n = s.Length;
            int depth = 1;
            while (i < n)
            {
                char c = s[i];
                char next = i + 1 < n ? s[i + 1] : '\0';
                char next2 = i + 2 < n ? s[i + 2] : '\0';
                if (c == '"' || (c == '@' && next == '"') || (c == '$' && (next == '"' || (next == '@' && next2 == '"'))) || (c == '@' && next == '$' && next2 == '"'))
                {
                    i = SkipString(s, i);
                    continue;
                }
                if (c == '\'')
                {
                    i = SkipChar(s, i);
                    continue;
                }
                if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0) return i + 1;
                }
                i++;
            }
            return n;
        }
    }
}

using System.Text;
using System.Text.RegularExpressions;

namespace GentooBuildFarm.Services;

/// <summary>
/// Metadata read from an ebuild as text. Unparsed names were not expanded because that would require executing shell.
/// </summary>
public sealed record EbuildMetadata(
    string? Eapi,
    string? Description,
    string? Homepage,
    string? Slot,
    string? License,
    string? Keywords,
    string? Iuse,
    string? Depend,
    string? Bdepend,
    string? Rdepend,
    string? Pdepend,
    IReadOnlyList<string> Unparsed)
{
    public bool IsUnparsed(string name) =>
        Unparsed.Contains(name, StringComparer.Ordinal);

    public string? Value(string name) => name switch
    {
        "EAPI" => Eapi,
        "DESCRIPTION" => Description,
        "HOMEPAGE" => Homepage,
        "SLOT" => Slot,
        "LICENSE" => License,
        "KEYWORDS" => Keywords,
        "IUSE" => Iuse,
        "DEPEND" => Depend,
        "BDEPEND" => Bdepend,
        "RDEPEND" => Rdepend,
        "PDEPEND" => Pdepend,
        _ => null
    };
}

public sealed record UseFlagToken(string Name, bool DefaultEnabled, string Suffix);

/// <summary>
/// Reads global ebuild assignments without bash, source or eval.
/// Conditional assignments and command substitutions are kept as source text and marked unparsed.
/// </summary>
public static class EbuildMetadataParser
{
    public static readonly string[] MetadataNames =
    [
        "EAPI", "DESCRIPTION", "HOMEPAGE", "SLOT", "LICENSE", "KEYWORDS",
        "IUSE", "DEPEND", "BDEPEND", "RDEPEND", "PDEPEND"
    ];

    private static readonly HashSet<string> MetadataSet = new(MetadataNames, StringComparer.Ordinal);

    public static EbuildMetadata Parse(string text, string packageName, string category, string version)
    {
        if (text.Length > 2_000_000)
        {
            return new EbuildMetadata(null, null, null, null, null, null, null, null, null, null, null, MetadataNames);
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var trusted = new Dictionary<string, string>(StringComparer.Ordinal);
        var unparsed = new HashSet<string>(StringComparer.Ordinal);
        AddPmsVariables(trusted, packageName, category, version);

        var scanner = new Scanner(text);
        var conditionalDepth = 0;

        while (!scanner.Eof)
        {
            scanner.SkipSpaceAndComments();
            if (scanner.Eof) break;

            if (scanner.Peek == '{')
            {
                scanner.Next();
                continue;
            }

            if (scanner.Peek == '}')
            {
                scanner.Next();
                continue;
            }

            if (!scanner.TryReadIdentifier(out var ident))
            {
                scanner.Next();
                continue;
            }

            if (ident == "function")
            {
                scanner.SkipFunctionBody();
                continue;
            }

            scanner.SkipHorizontal();
            if (scanner.Peek == '(')
            {
                scanner.SkipFunctionBodyFromParen();
                continue;
            }

            var append = false;
            var assignment = false;
            if (scanner.Peek == '+')
            {
                var saved = scanner.Index;
                scanner.Next();
                if (scanner.Peek == '=')
                {
                    scanner.Next();
                    append = true;
                    assignment = true;
                }
                else scanner.Index = saved;
            }
            else if (scanner.Peek == '=')
            {
                scanner.Next();
                assignment = true;
            }

            if (!assignment && ident is "export" or "declare")
            {
                scanner.SkipHorizontal();
                if (scanner.TryReadIdentifier(out var exported))
                {
                    ident = exported;
                    scanner.SkipHorizontal();
                    if (scanner.Peek == '=')
                    {
                        scanner.Next();
                        assignment = true;
                    }
                    else if (scanner.Peek == '+')
                    {
                        scanner.Next();
                        if (scanner.Peek == '=')
                        {
                            scanner.Next();
                            append = true;
                            assignment = true;
                        }
                    }
                }
            }

            if (!assignment)
            {
                if (ident is "if" or "elif" or "for" or "while" or "until" or "case")
                {
                    conditionalDepth++;
                    scanner.SkipToEol();
                    continue;
                }

                if (ident is "fi" or "esac" or "done")
                {
                    if (conditionalDepth > 0) conditionalDepth--;
                    scanner.SkipToEol();
                    continue;
                }

                if (ident == "unset")
                {
                    scanner.SkipHorizontal();
                    if (scanner.TryReadIdentifier(out var removed))
                    {
                        trusted.Remove(removed);
                        if (MetadataSet.Contains(removed)) unparsed.Add(removed);
                    }
                    scanner.SkipToEol();
                    continue;
                }

                scanner.SkipToEol();
                continue;
            }

            var (source, expanded, safe) = scanner.ReadAssignmentValue(trusted);
            var useSafe = safe && conditionalDepth == 0;
            if (MetadataSet.Contains(ident))
            {
                if (!useSafe)
                {
                    unparsed.Add(ident);
                    trusted.Remove(ident);
                    var piece = source;
                    values[ident] = append && values.TryGetValue(ident, out var prev) ? Join(prev, piece) : piece;
                }
                else
                {
                    var piece = expanded;
                    string combined;
                    if (append && unparsed.Contains(ident))
                    {
                        combined = Join(values.GetValueOrDefault(ident) ?? "", source);
                    }
                    else if (append && values.TryGetValue(ident, out var prev))
                    {
                        combined = Join(prev, piece);
                    }
                    else combined = piece;

                    values[ident] = combined;
                    if (!unparsed.Contains(ident)) trusted[ident] = combined;
                }
            }
            else if (useSafe)
            {
                var piece = expanded;
                trusted[ident] = append && trusted.TryGetValue(ident, out var prev) ? Join(prev, piece) : piece;
            }
            else trusted.Remove(ident);

            scanner.SkipHorizontal();
            if (scanner.Peek == '#') scanner.SkipToEol();
            else if (scanner.Peek == ';') scanner.Next();
            else if (!scanner.Eof && scanner.Peek is not ('\n' or '\r')) scanner.SkipToEol();
        }

        string? Get(string name) => values.TryGetValue(name, out var value)
            ? value.Replace("\r", "", StringComparison.Ordinal).Trim()
            : null;

        return new EbuildMetadata(
            Get("EAPI"), Get("DESCRIPTION"), Get("HOMEPAGE"), Get("SLOT"), Get("LICENSE"),
            Get("KEYWORDS"), Get("IUSE"), Get("DEPEND"), Get("BDEPEND"), Get("RDEPEND"), Get("PDEPEND"),
            unparsed.Order(StringComparer.Ordinal).ToArray());
    }

    public static IReadOnlyList<UseFlagToken> ParseIuse(string? iuse)
    {
        if (string.IsNullOrWhiteSpace(iuse)) return [];
        var list = new List<UseFlagToken>();
        foreach (var raw in iuse.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var token = raw;
            var suffix = "";
            if (token.EndsWith("(+)", StringComparison.Ordinal))
            {
                suffix = "(+)";
                token = token[..^3];
            }
            else if (token.EndsWith("(-)", StringComparison.Ordinal))
            {
                suffix = "(-)";
                token = token[..^3];
            }

            var enabled = false;
            if (token.StartsWith('+'))
            {
                enabled = true;
                token = token[1..];
            }
            else if (token.StartsWith('-')) token = token[1..];

            if (token.Length == 0) continue;
            list.Add(new UseFlagToken(token, enabled, suffix));
        }
        return list;
    }

    private static void AddPmsVariables(Dictionary<string, string> trusted, string packageName, string category, string version)
    {
        var match = Regex.Match(version, @"^(?<pv>.+)-r(?<rev>\d+)$");
        var pv = match.Success ? match.Groups["pv"].Value : version;
        var pr = match.Success ? "r" + match.Groups["rev"].Value : "r0";
        var pvr = pr == "r0" ? pv : pv + "-" + pr;
        trusted["PN"] = packageName;
        trusted["CATEGORY"] = category;
        trusted["PV"] = pv;
        trusted["PR"] = pr;
        trusted["PVR"] = pvr;
        trusted["P"] = packageName + "-" + pv;
        trusted["PF"] = packageName + "-" + pvr;
    }

    private static string Join(string prev, string next)
    {
        if (string.IsNullOrEmpty(prev)) return next;
        if (string.IsNullOrEmpty(next)) return prev;
        if (char.IsWhiteSpace(prev[^1]) || char.IsWhiteSpace(next[0])) return prev + next;
        return prev + " " + next;
    }

    private sealed class Scanner(string text)
    {
        public int Index { get; set; }
        public bool Eof => Index >= text.Length;
        public char Peek => Eof ? '\0' : text[Index];

        public void Next()
        {
            if (!Eof) Index++;
        }

        private char Take()
        {
            var ch = text[Index];
            Index++;
            return ch;
        }

        public void SkipSpaceAndComments()
        {
            while (!Eof)
            {
                if (Peek is ' ' or '\t' or '\r' or '\n') Next();
                else if (Peek == '#') SkipToEol();
                else break;
            }
        }

        public void SkipHorizontal()
        {
            while (Peek is ' ' or '\t') Next();
        }

        public void SkipToEol()
        {
            while (!Eof && Peek is not ('\n' or '\r')) Next();
            if (Peek == '\r') Next();
            if (Peek == '\n') Next();
        }

        public bool TryReadIdentifier(out string name)
        {
            name = "";
            if (Eof || !IsNameStart(Peek)) return false;
            var start = Index;
            Next();
            while (!Eof && IsNameChar(Peek)) Next();
            name = text[start..Index];
            return true;
        }

        public void SkipFunctionBody()
        {
            SkipSpaceAndComments();
            TryReadIdentifier(out _);
            SkipSpaceAndComments();
            if (Peek == '(') SkipFunctionBodyFromParen();
            else if (Peek == '{')
            {
                Next();
                SkipBalanced();
            }
        }

        public void SkipFunctionBodyFromParen()
        {
            if (Peek == '(')
            {
                ReadBalanced('(', ')');
            }
            SkipSpaceAndComments();
            if (Peek == '{')
            {
                Next();
                SkipBalanced();
            }
        }

        public (string Source, string Expanded, bool Safe) ReadAssignmentValue(Dictionary<string, string> trusted)
        {
            SkipHorizontal();
            if (Eof || Peek is '\n' or '\r' or '#' or ';') return ("", "", true);

            var source = new StringBuilder();
            var expanded = new StringBuilder();
            var safe = true;
            if (Peek == '(') ReadArray(source, expanded, ref safe, trusted);
            else ReadWord(source, expanded, ref safe, trusted);
            return (source.ToString(), safe ? expanded.ToString() : source.ToString(), safe);
        }

        private void ReadArray(StringBuilder source, StringBuilder expanded, ref bool safe, Dictionary<string, string> trusted)
        {
            Next();
            var first = true;
            while (!Eof)
            {
                SkipSpaceAndComments();
                if (Eof) { safe = false; break; }
                if (Peek == ')') { Next(); break; }
                if (!first)
                {
                    source.Append(' ');
                    if (safe) expanded.Append(' ');
                }
                first = false;
                var partSource = new StringBuilder();
                var partExpanded = new StringBuilder();
                ReadWord(partSource, partExpanded, ref safe, trusted);
                source.Append(partSource);
                if (safe) expanded.Append(partExpanded);
                if (partSource.Length == 0) { safe = false; break; }
            }
        }

        private void ReadWord(StringBuilder source, StringBuilder expanded, ref bool safe, Dictionary<string, string> trusted)
        {
            while (!Eof)
            {
                if (Peek is ' ' or '\t' or '\n' or '\r' or ';' or '#' or ')' or '<' or '>' or '|' or '&') break;
                if (Peek == '\\')
                {
                    Next();
                    if (Eof) { safe = false; break; }
                    if (Peek is '\n' or '\r')
                    {
                        if (Peek == '\r') Next();
                        if (Peek == '\n') Next();
                        continue;
                    }
                    AppendChar(source, expanded, Take(), ref safe);
                    continue;
                }
                if (Peek == '\'')
                {
                    ReadSingle(source, expanded, ref safe);
                    continue;
                }
                if (Peek == '"')
                {
                    ReadDouble(source, expanded, ref safe, trusted);
                    continue;
                }
                if (Peek == '`')
                {
                    safe = false;
                    source.Append(ReadBacktick());
                    continue;
                }
                if (Peek == '$')
                {
                    ReadDollar(source, expanded, ref safe, trusted);
                    continue;
                }
                AppendChar(source, expanded, Take(), ref safe);
            }
        }

        private void ReadDouble(StringBuilder source, StringBuilder expanded, ref bool safe, Dictionary<string, string> trusted)
        {
            Next();
            while (!Eof)
            {
                if (Peek == '"') { Next(); return; }
                if (Peek == '\\')
                {
                    Next();
                    if (Eof) { safe = false; return; }
                    var escaped = Take();
                    if (escaped is '\n') continue;
                    if (escaped == '\r')
                    {
                        if (Peek == '\n') Next();
                        continue;
                    }
                    if (escaped is '$' or '`' or '"' or '\\') AppendChar(source, expanded, escaped, ref safe);
                    else
                    {
                        AppendChar(source, expanded, '\\', ref safe);
                        AppendChar(source, expanded, escaped, ref safe);
                    }
                    continue;
                }
                if (Peek == '$')
                {
                    ReadDollar(source, expanded, ref safe, trusted);
                    continue;
                }
                if (Peek == '`')
                {
                    safe = false;
                    source.Append(ReadBacktick());
                    continue;
                }
                AppendChar(source, expanded, Take(), ref safe);
            }
            safe = false;
        }

        private void ReadSingle(StringBuilder source, StringBuilder expanded, ref bool safe)
        {
            Next();
            while (!Eof && Peek != '\'') AppendChar(source, expanded, Take(), ref safe);
            if (Peek == '\'') Next();
            else safe = false;
        }

        private void ReadDollar(StringBuilder source, StringBuilder expanded, ref bool safe, Dictionary<string, string> trusted)
        {
            source.Append('$');
            Next();
            if (Eof) { safe = false; return; }

            if (Peek == '(')
            {
                safe = false;
                source.Append(ReadBalanced('(', ')'));
                return;
            }

            if (Peek == '{')
            {
                var braced = ReadBalanced('{', '}');
                source.Append(braced);
                if (!TryExpandBrace(braced, trusted, out var value)) safe = false;
                else if (safe) expanded.Append(value);
                return;
            }

            if (Peek == '\'')
            {
                safe = false;
                source.Append(ReadQuotedRaw('\''));
                return;
            }

            if (IsNameStart(Peek))
            {
                var start = Index;
                Next();
                while (!Eof && IsNameChar(Peek)) Next();
                var name = text[start..Index];
                source.Append(name);
                if (trusted.TryGetValue(name, out var value))
                {
                    if (safe) expanded.Append(value);
                }
                else safe = false;
                return;
            }

            safe = false;
        }

        private static bool TryExpandBrace(string braced, Dictionary<string, string> trusted, out string value)
        {
            value = "";
            if (braced.Length < 3 || braced[0] != '{' || braced[^1] != '}') return false;
            var body = braced[1..^1];
            if (body.Length == 0 || !IsNameStart(body[0])) return false;
            var nameLength = 1;
            while (nameLength < body.Length && IsNameChar(body[nameLength])) nameLength++;
            var name = body[..nameLength];
            var rest = body[nameLength..];
            var has = trusted.TryGetValue(name, out var current);
            if (rest.Length == 0)
            {
                if (!has) return false;
                value = current ?? "";
                return true;
            }

            if (ContainsUnsafe(rest)) return false;
            if (rest.StartsWith(":-", StringComparison.Ordinal))
            {
                value = has && !string.IsNullOrEmpty(current) ? current! : rest[2..];
                return true;
            }
            if (rest.StartsWith('-'))
            {
                value = has ? current ?? "" : rest[1..];
                return true;
            }
            return false;
        }

        private static bool ContainsUnsafe(string value) =>
            value.Contains('$', StringComparison.Ordinal) || value.Contains('`', StringComparison.Ordinal);

        private string ReadBalanced(char open, char close)
        {
            var builder = new StringBuilder();
            builder.Append(Take());
            var depth = 1;
            while (!Eof && depth > 0)
            {
                if (Peek == '\\')
                {
                    builder.Append(Take());
                    if (!Eof) builder.Append(Take());
                    continue;
                }
                if (Peek == '\'') { builder.Append(ReadQuotedRaw('\'')); continue; }
                if (Peek == '"') { builder.Append(ReadQuotedRaw('"')); continue; }
                var ch = Take();
                builder.Append(ch);
                if (ch == open) depth++;
                else if (ch == close) depth--;
            }
            return builder.ToString();
        }

        private string ReadQuotedRaw(char quote)
        {
            var builder = new StringBuilder();
            builder.Append(Take());
            while (!Eof && Peek != quote)
            {
                if (Peek == '\\' && quote == '"')
                {
                    builder.Append(Take());
                    if (!Eof) builder.Append(Take());
                    continue;
                }
                builder.Append(Take());
            }
            if (!Eof && Peek == quote) builder.Append(Take());
            return builder.ToString();
        }

        private string ReadBacktick()
        {
            var builder = new StringBuilder();
            builder.Append(Take());
            while (!Eof && Peek != '`')
            {
                if (Peek == '\\')
                {
                    builder.Append(Take());
                    if (!Eof) builder.Append(Take());
                    continue;
                }
                builder.Append(Take());
            }
            if (!Eof && Peek == '`') builder.Append(Take());
            return builder.ToString();
        }

        private void SkipBalanced()
        {
            var depth = 1;
            while (!Eof && depth > 0)
            {
                if (Peek == '\\')
                {
                    Next();
                    if (!Eof) Next();
                    continue;
                }
                if (Peek == '\'') { ReadQuotedRaw('\''); continue; }
                if (Peek == '"') { ReadQuotedRaw('"'); continue; }
                if (Peek == '#') { SkipToEol(); continue; }
                if (Peek == '{') { depth++; Next(); continue; }
                if (Peek == '}') { depth--; Next(); continue; }
                Next();
            }
        }

        private static void AppendChar(StringBuilder source, StringBuilder expanded, char value, ref bool safe)
        {
            if (value == '\r') return;
            source.Append(value);
            if (safe) expanded.Append(value);
        }

        private static bool IsNameStart(char value) => value is '_' or (>= 'A' and <= 'Z') or (>= 'a' and <= 'z');
        private static bool IsNameChar(char value) => IsNameStart(value) || value is >= '0' and <= '9';
    }
}

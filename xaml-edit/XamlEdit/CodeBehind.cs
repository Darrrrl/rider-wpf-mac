using System.Text;

namespace XamlEdit;

/// <summary>Adds an event handler method to the partial class in a C# code-behind file, by text.</summary>
public static class CodeBehind
{
    public sealed record Result(string Text, int CaretOffset);

    public static bool HasMethod(string cs, string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(cs, $@"\b{System.Text.RegularExpressions.Regex.Escape(name)}\s*\(");

    /// <summary>
    /// Inserts <c>private void Name(object sender, ArgsType e) { }</c> before the closing brace of <paramref name="className"/>.
    /// ArgsType is written short when its namespace is imported, otherwise fully qualified.
    /// </summary>
    public static Result AddHandler(string cs, string className, string handler, string argsNamespace, string argsType)
    {
        var open = FindClassBody(cs, className);
        var close = MatchingBrace(cs, open);
        var nl = cs.Contains("\r\n") ? "\r\n" : "\n";
        var lineStart = cs.LastIndexOf('\n', close) + 1;
        var classIndent = cs[lineStart..close];
        if (classIndent.Trim().Length > 0) classIndent = ""; // brace not on its own line
        var unit = classIndent.Contains('\t') ? "\t" : "    ";
        var member = classIndent + unit;
        var usesNs = System.Text.RegularExpressions.Regex.IsMatch(cs, $@"^\s*(global\s+)?using\s+{System.Text.RegularExpressions.Regex.Escape(argsNamespace)}\s*;", System.Text.RegularExpressions.RegexOptions.Multiline);
        var type = usesNs ? argsType : argsNamespace + "." + argsType;

        // a blank line after the previous member, unless the class body is empty
        var before = cs[..lineStart].TrimEnd();
        var separator = before.EndsWith('{') ? "" : nl;
        var method = new StringBuilder()
            .Append(separator)
            .Append(member).Append($"private void {handler}(object sender, {type} e)").Append(nl)
            .Append(member).Append('{').Append(nl)
            .Append(member).Append(unit);
        var caret = lineStart + method.Length;
        method.Append(nl).Append(member).Append('}').Append(nl);
        return new Result(cs.Insert(lineStart, method.ToString()), caret);
    }

    /// <summary>Offset of the '{' that opens the class body.</summary>
    private static int FindClassBody(string cs, string className)
    {
        var m = System.Text.RegularExpressions.Regex.Match(StripCommentsAndStrings(cs), $@"\bclass\s+{System.Text.RegularExpressions.Regex.Escape(className)}\b[^{{;]*\{{");
        if (!m.Success) throw new XamlEditException($"class {className} not found in the code-behind file.");
        return m.Index + m.Length - 1;
    }

    private static int MatchingBrace(string cs, int open)
    {
        var masked = StripCommentsAndStrings(cs);
        var depth = 0;
        for (var i = open; i < masked.Length; i++)
        {
            if (masked[i] == '{') depth++;
            else if (masked[i] == '}' && --depth == 0) return i;
        }
        throw new XamlEditException("Unbalanced braces in the code-behind file.");
    }

    /// <summary>Same length as the input, with comments, strings and char literals blanked so braces in them do not count.</summary>
    private static string StripCommentsAndStrings(string cs)
    {
        var sb = new StringBuilder(cs);
        var i = 0;
        while (i < cs.Length)
        {
            int end;
            if (cs[i] == '/' && i + 1 < cs.Length && cs[i + 1] == '/') end = IndexOrEnd(cs, "\n", i);
            else if (cs[i] == '/' && i + 1 < cs.Length && cs[i + 1] == '*') end = IndexOrEnd(cs, "*/", i + 2) + 2;
            else if (cs[i] == '"' && i + 2 < cs.Length && cs[i + 1] == '"' && cs[i + 2] == '"') end = IndexOrEnd(cs, "\"\"\"", i + 3) + 3;
            else if (cs[i] == '@' && i + 1 < cs.Length && cs[i + 1] == '"') end = VerbatimEnd(cs, i + 2);
            else if (cs[i] is '"' or '\'') end = QuotedEnd(cs, i + 1, cs[i]);
            else { i++; continue; }
            end = Math.Min(end, cs.Length);
            for (var j = i; j < end; j++) if (sb[j] != '\n') sb[j] = ' ';
            i = end;
        }
        return sb.ToString();
    }

    private static int IndexOrEnd(string s, string what, int from) { var i = s.IndexOf(what, from, StringComparison.Ordinal); return i < 0 ? s.Length : i; }

    private static int QuotedEnd(string s, int i, char q)
    {
        for (; i < s.Length; i++)
        {
            if (s[i] == '\\') { i++; continue; }
            if (s[i] == q || s[i] == '\n') return i + 1;
        }
        return s.Length;
    }

    private static int VerbatimEnd(string s, int i)
    {
        for (; i < s.Length; i++)
            if (s[i] == '"') { if (i + 1 < s.Length && s[i + 1] == '"') i++; else return i + 1; }
        return s.Length;
    }
}

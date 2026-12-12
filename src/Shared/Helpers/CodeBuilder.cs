using System.Text;
using Microsoft.CodeAnalysis.Text;

internal partial class CodeBuilder
{
    private readonly StringBuilder _stringBuilder = new();
    private int _indent;

    public char IndentChar = '\t';
    // Every emitted line asks for this, so the common tab indents are shared, not rebuilt.
    private static readonly string[] s_tabIndents =
        [.. Enumerable.Range(0, 16).Select(static i => new string('\t', i))];
    public string IndentStr => _indent < s_tabIndents.Length
        ? s_tabIndents[_indent]
        : new(IndentChar, _indent);

    public CodeBuilder Indent() { _indent++; return this; }
    public CodeBuilder Outdent() { if (_indent > 0) _indent--; return this; }

    public CodeBuilder Append(bool value) { _stringBuilder.Append(value ? "true" : "false"); return this; }
    public CodeBuilder Append(char value) { _stringBuilder.Append(value); return this; }
    public CodeBuilder Append(string value) { _stringBuilder.Append(value); return this; }

    public CodeBuilder AppendLine() { _stringBuilder.AppendLine(); return this; }
    public CodeBuilder AppendLine(string value) { _stringBuilder.Append(IndentStr).AppendLine(value); return this; }

    public CodeBuilder AppendLineRaw(string value) { _stringBuilder.AppendLine(value); return this; }

    public CodeBuilder AppendIndent() => Append(IndentStr);

    public static implicit operator SourceText(CodeBuilder codeBuilder)
        => SourceText.From(codeBuilder._stringBuilder.ToString(), Encoding.UTF8);
}

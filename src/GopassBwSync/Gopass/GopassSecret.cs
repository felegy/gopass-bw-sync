using System.Text.RegularExpressions;

namespace GopassBwSync.Gopass;

/// <summary>
/// A gopass entry in the usual layout: the password on the first line, then <c>key: value</c> lines, then free text.
/// </summary>
internal sealed record GopassSecret(string Path, string Password, IReadOnlyList<KeyValuePair<string, string>> Fields, string Notes)
{
    private static readonly Regex FieldLine = new(@"^(?<key>[A-Za-z0-9][A-Za-z0-9_.\-]*)[ \t]*:[ \t]?(?<value>.*)$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    /// <summary>
    /// Parses the raw content (<c>gopass show -n</c>). The <c>key: value</c> block ends at the first other line; from there the rest
    /// is notes, as is. A line like <c>https://host/</c> is not a field (the value would start with <c>//</c>).
    /// </summary>
    public static GopassSecret Parse(string path, string raw)
    {
        var lines = raw.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var password = lines[0];
        var fields = new List<KeyValuePair<string, string>>();

        var i = 1;
        for (; i < lines.Length; i++)
        {
            var m = FieldLine.Match(lines[i]);
            if (!m.Success || m.Groups["value"].Value.StartsWith("//", StringComparison.Ordinal))
            {
                break;
            }
            fields.Add(new(m.Groups["key"].Value, m.Groups["value"].Value.TrimEnd()));
        }

        var notes = string.Join('\n', lines.Skip(i)).Trim('\n');
        return new GopassSecret(path, password, fields, notes);
    }
}

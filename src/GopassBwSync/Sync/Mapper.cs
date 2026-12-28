using System.Text.RegularExpressions;
using GopassBwSync.Config;
using GopassBwSync.Gopass;

namespace GopassBwSync.Sync;

internal static class Mapper
{
    /// <summary>
    /// The custom field that marks an item as a mirror and names its gopass entry. Only items with it are updated or
    /// deleted; everything else in the folder is left alone.
    /// </summary>
    public const string MarkerField = "gopass-path";

    public static DesiredItem ToItem(GopassSecret secret, Mapping mapping, FieldSettings fields)
    {
        string? username = null, totp = null;
        var uris = new List<string>();
        var custom = new List<DesiredField>();

        foreach (var (key, value) in secret.Fields)
        {
            if (username is null && Has(fields.Username, key))
            {
                username = value;
            }
            else if (Has(fields.Url, key))
            {
                uris.Add(value);
            }
            else if (totp is null && Has(fields.Totp, key))
            {
                totp = value;
            }
            else
            {
                custom.Add(new DesiredField(key, value, Has(fields.Hidden, key)));
            }
        }
        custom.Add(new DesiredField(MarkerField, secret.Path, Hidden: false));

        return new DesiredItem(
            GopassPath: secret.Path,
            Name: secret.Path[mapping.Source.Length..],
            Username: NullIfEmpty(username),
            Password: NullIfEmpty(secret.Password),
            Totp: NullIfEmpty(totp),
            Uris: uris,
            Notes: NullIfEmpty(secret.Notes),
            Fields: custom);
    }

    /// <summary>The entries of <paramref name="all"/> under the mapping's source, without the excluded ones.</summary>
    public static IReadOnlyList<string> Select(IEnumerable<string> all, Mapping mapping)
    {
        var excludes = mapping.Exclude.Select(GlobToRegex).ToList();
        return all
            .Where(p => p.StartsWith(mapping.Source, StringComparison.Ordinal) && p.Length > mapping.Source.Length)
            .Where(p => !excludes.Any(r => r.IsMatch(p)))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    internal static Regex GlobToRegex(string glob)
    {
        var pattern = Regex.Escape(glob.Trim())
            .Replace(@"\*\*", "\u0000", StringComparison.Ordinal)
            .Replace(@"\*", "[^/]*", StringComparison.Ordinal)
            .Replace(@"\?", "[^/]", StringComparison.Ordinal)
            .Replace("\u0000", ".*", StringComparison.Ordinal);
        return new Regex($"^{pattern}$", RegexOptions.CultureInvariant);
    }

    private static bool Has(List<string> keys, string key) => keys.Contains(key, StringComparer.OrdinalIgnoreCase);

    private static string? NullIfEmpty(string? s) => string.IsNullOrEmpty(s) ? null : s;
}

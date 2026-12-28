using System.Text.Json.Nodes;
using GopassBwSync.Bitwarden;

namespace GopassBwSync.Sync;

internal enum ActionKind { Create, Update, Delete }

/// <summary>One change. <see cref="Changes"/> names what differs, never the values.</summary>
internal sealed record PlannedAction(ActionKind Kind, string Name, string GopassPath, string? ItemId, IReadOnlyList<string> Changes,
    DesiredItem? Desired, JsonObject? Existing);

internal sealed record FolderPlan(string Folder, string Source, bool FolderMissing, IReadOnlyList<PlannedAction> Actions,
    int Unchanged, IReadOnlyList<string> Warnings);

/// <summary>Compares the wanted items with the folder's content. Pure: no I/O, so it is tested directly.</summary>
internal static class Planner
{
    public static FolderPlan Plan(string folder, string source, bool folderMissing, IReadOnlyList<DesiredItem> desired,
        IReadOnlyList<JsonObject> existing, bool deleteStale)
    {
        var actions = new List<PlannedAction>();
        var warnings = new List<string>();
        var unchanged = 0;

        var managed = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var unmanaged = 0;
        foreach (var item in existing)
        {
            var path = MarkerOf(item);
            if (path is null)
            {
                unmanaged++;
            }
            else if (!managed.TryAdd(path, item))
            {
                warnings.Add($"more than one item is marked {Mapper.MarkerField}={path}; only one is updated, remove the others by hand");
            }
        }
        if (unmanaged > 0)
        {
            warnings.Add($"{unmanaged} item(s) in the folder are not mirrors of gopass; left alone");
        }

        foreach (var want in desired)
        {
            if (!managed.Remove(want.GopassPath, out var have))
            {
                actions.Add(new PlannedAction(ActionKind.Create, want.Name, want.GopassPath, null, [], want, null));
                continue;
            }
            var changes = Diff(want, have);
            if (changes.Count == 0)
            {
                unchanged++;
            }
            else
            {
                actions.Add(new PlannedAction(ActionKind.Update, want.Name, want.GopassPath, BwClient.Str(have["id"]), changes, want, have));
            }
        }

        foreach (var (path, stale) in managed.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            var name = BwClient.Str(stale["name"]) ?? path;
            if (deleteStale)
            {
                actions.Add(new PlannedAction(ActionKind.Delete, name, path, BwClient.Str(stale["id"]), [], null, stale));
            }
            else
            {
                warnings.Add($"'{name}' ({path}) is gone from gopass; kept (onDelete: keep)");
            }
        }

        return new FolderPlan(folder, source, folderMissing, actions, unchanged, warnings);
    }

    public static string? MarkerOf(JsonObject item) =>
        item["fields"] is JsonArray fields
            ? fields.OfType<JsonObject>()
                .Where(f => BwClient.Str(f["name"]) == Mapper.MarkerField)
                .Select(f => BwClient.Str(f["value"]))
                .FirstOrDefault()
            : null;

    /// <summary>The names of the parts that differ. Edits made in Bitwarden show up here and are overwritten.</summary>
    internal static List<string> Diff(DesiredItem want, JsonObject have)
    {
        var changes = new List<string>();
        var login = have["login"] as JsonObject;

        if (IntOf(have["type"]) != 1) changes.Add("type");
        if (BwClient.Str(have["name"]) != want.Name) changes.Add("name");
        if (!SameText(BwClient.Str(have["notes"]), want.Notes)) changes.Add("notes");
        if (!SameText(BwClient.Str(login?["username"]), want.Username)) changes.Add("username");
        if (!SameText(BwClient.Str(login?["password"]), want.Password)) changes.Add("password");
        if (!SameText(BwClient.Str(login?["totp"]), want.Totp)) changes.Add("totp");
        if (!UrisOf(have).SequenceEqual(want.Uris, StringComparer.Ordinal)) changes.Add("uris");
        if (!FieldsOf(have).SequenceEqual(Normalize(want.Fields))) changes.Add("fields");
        return changes;
    }

    private static bool SameText(string? a, string? b) => string.Equals(a ?? "", b ?? "", StringComparison.Ordinal);

    internal static int? IntOf(JsonNode? node) => node is JsonValue v && v.TryGetValue<int>(out var i) ? i : null;

    private static List<string> UrisOf(JsonObject item) =>
        item["login"]?["uris"] is JsonArray uris
            ? uris.Select(u => BwClient.Str(u?["uri"])).OfType<string>().ToList()
            : [];

    private static List<(string, string, int)> FieldsOf(JsonObject item) =>
        item["fields"] is JsonArray fields
            ? fields.OfType<JsonObject>()
                .Select(f => (BwClient.Str(f["name"]) ?? "", BwClient.Str(f["value"]) ?? "", IntOf(f["type"]) ?? 0))
                .Order()
                .ToList()
            : [];

    private static List<(string, string, int)> Normalize(IEnumerable<DesiredField> fields) =>
        fields.Select(f => (f.Name, f.Value, f.Hidden ? 1 : 0)).Order().ToList();
}

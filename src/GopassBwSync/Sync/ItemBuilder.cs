using System.Text.Json.Nodes;

namespace GopassBwSync.Sync;

/// <summary>Builds the JSON that <c>bw create item</c> and <c>bw edit item</c> take.</summary>
internal static class ItemBuilder
{
    private const int LoginType = 1;
    private const int TextField = 0;
    private const int HiddenField = 1;

    public static JsonObject New(DesiredItem want, string folderId)
    {
        var item = new JsonObject
        {
            ["organizationId"] = null,
            ["collectionIds"] = null,
            ["folderId"] = folderId,
            ["type"] = LoginType,
            ["favorite"] = false,
            ["reprompt"] = 0,
            ["login"] = new JsonObject(),
        };
        Apply(item, want);
        return item;
    }

    /// <summary>A copy of <paramref name="existing"/> with the mirrored parts replaced. Other properties stay (history, passkeys).</summary>
    public static JsonObject Updated(JsonObject existing, DesiredItem want)
    {
        var item = existing.DeepClone().AsObject();
        item["type"] = LoginType;
        if (item["login"] is not JsonObject)
        {
            item["login"] = new JsonObject();
        }
        Apply(item, want);
        return item;
    }

    private static void Apply(JsonObject item, DesiredItem want)
    {
        item["name"] = want.Name;
        item["notes"] = want.Notes;

        var login = item["login"]!.AsObject();
        login["username"] = want.Username;
        login["password"] = want.Password;
        login["totp"] = want.Totp;

        var current = login["uris"] is JsonArray old
            ? old.Select(u => Bitwarden.BwClient.Str(u?["uri"])).ToList()
            : [];
        // Leave the URIs (and their match settings) alone when they are the same.
        if (!current.SequenceEqual(want.Uris))
        {
            login["uris"] = new JsonArray(want.Uris.Select(u => (JsonNode)new JsonObject { ["match"] = null, ["uri"] = u }).ToArray());
        }

        item["fields"] = new JsonArray(want.Fields
            .Select(f => (JsonNode)new JsonObject
            {
                ["name"] = f.Name,
                ["value"] = f.Value,
                ["type"] = f.Hidden ? HiddenField : TextField,
                ["linkedId"] = null,
            })
            .ToArray());
    }
}

using System.Text.Json.Nodes;
using GopassBwSync.Sync;

namespace GopassBwSync.Tests;

public class PlannerTests
{
    private static DesiredItem Want(string path, string password = "pw") => new(
        path, path["dev/".Length..], "alice", password, null, ["https://a.invalid"], null,
        [new DesiredField(Mapper.MarkerField, path, false)]);

    private static JsonObject Have(DesiredItem want, string id)
    {
        var item = ItemBuilder.New(want, "folder-1");
        item["id"] = id;
        return item;
    }

    [Fact]
    public void CreateUpdateDeleteAndUnchanged()
    {
        var same = Want("dev/same");
        var changed = Want("dev/changed");
        var existing = new List<JsonObject>
        {
            Have(same, "1"),
            Have(Want("dev/changed", password: "old"), "2"),
            Have(Want("dev/gone"), "3"),
            new() { ["id"] = "4", ["name"] = "mine", ["type"] = 1 },
        };

        var plan = Planner.Plan("gopass/dev", "dev/", false, [same, changed, Want("dev/new")], existing, deleteStale: true);

        Assert.Equal(1, plan.Unchanged);
        Assert.Collection(plan.Actions,
            a => { Assert.Equal(ActionKind.Update, a.Kind); Assert.Equal("2", a.ItemId); Assert.Equal(["password"], a.Changes); },
            a => { Assert.Equal(ActionKind.Create, a.Kind); Assert.Equal("new", a.Name); },
            a => { Assert.Equal(ActionKind.Delete, a.Kind); Assert.Equal("3", a.ItemId); });
        Assert.Contains(plan.Warnings, w => w.Contains("1 item(s) in the folder are not mirrors", StringComparison.Ordinal));
    }

    [Fact]
    public void KeepPolicyOnlyWarns()
    {
        var plan = Planner.Plan("gopass/dev", "dev/", false, [], [Have(Want("dev/gone"), "3")], deleteStale: false);
        Assert.Empty(plan.Actions);
        Assert.Contains(plan.Warnings, w => w.Contains("kept", StringComparison.Ordinal));
    }

    [Fact]
    public void EditsMadeInBitwardenAreDetected()
    {
        var want = Want("dev/x");
        var have = Have(want, "1");
        have["notes"] = "added by hand";
        have["fields"]!.AsArray().Add(new JsonObject { ["name"] = "extra", ["value"] = "v", ["type"] = 0 });
        Assert.Equal(["notes", "fields"], Planner.Diff(want, have));
    }

    [Fact]
    public void UpdateKeepsUnknownProperties()
    {
        var have = Have(Want("dev/x", "old"), "1");
        have["passwordHistory"] = new JsonArray(new JsonObject { ["password"] = "older" });
        have["login"]!["fido2Credentials"] = new JsonArray(new JsonObject { ["credentialId"] = "c" });

        var updated = ItemBuilder.Updated(have, Want("dev/x", "new"));

        Assert.Equal("new", (string?)updated["login"]!["password"]);
        Assert.NotNull(updated["passwordHistory"]);
        Assert.NotNull(updated["login"]!["fido2Credentials"]);
        Assert.Equal("old", (string?)have["login"]!["password"]);
    }
}

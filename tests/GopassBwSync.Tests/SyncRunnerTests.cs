using System.Text;
using System.Text.Json.Nodes;
using GopassBwSync.Bitwarden;
using GopassBwSync.Cli;
using GopassBwSync.Config;
using GopassBwSync.Gopass;
using GopassBwSync.Sync;

namespace GopassBwSync.Tests;

public class SyncRunnerTests
{
    private const string Secret = "S3cr3t-value";

    /// <summary>A fake gopass and bw. Records every call; bw objects come back decoded from the base64 stdin.</summary>
    private sealed class FakeClis : IProcessRunner
    {
        public Dictionary<string, string> Gopass { get; } = new(StringComparer.Ordinal);
        public List<JsonObject> Items { get; } = [];
        public List<(string Name, string Id)> Folders { get; } = [];
        public string Status { get; set; } = "unlocked";
        public List<(string File, string[] Args, string? Stdin)> Calls { get; } = [];

        public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> args, string? stdin = null, CancellationToken ct = default)
        {
            Calls.Add((fileName, args.ToArray(), stdin));
            var a = args.ToArray();
            string Ok(string s) => s;
            var stdout = (fileName, a) switch
            {
                ("gopass", ["ls", "--flat"]) => string.Join('\n', Gopass.Keys) + "\n",
                ("gopass", ["show", "-n", "-u", "--nosync", var p]) => Gopass[p] + "\n",
                ("bw", ["--nointeraction", "status"]) => $$"""{"serverUrl":"https://vault.example.invalid","status":"{{Status}}"}""",
                ("bw", ["--nointeraction", "sync"]) => Ok("Syncing complete."),
                ("bw", ["--nointeraction", "list", "folders"]) => new JsonArray(
                    [new JsonObject { ["id"] = null, ["name"] = "No Folder" },
                     .. Folders.Select(f => (JsonNode)new JsonObject { ["id"] = f.Id, ["name"] = f.Name })]).ToJsonString(),
                ("bw", ["--nointeraction", "list", "items", "--folderid", var id]) =>
                    new JsonArray(Items.Where(i => (string?)i["folderId"] == id).Select(i => (JsonNode)i.DeepClone()).ToArray()).ToJsonString(),
                ("bw", ["--nointeraction", "create", "folder"]) => CreateFolder(Decode(stdin)),
                ("bw", ["--nointeraction", "create", "item"]) => CreateItem(Decode(stdin)),
                ("bw", ["--nointeraction", "edit", "item", var id]) => EditItem(id, Decode(stdin)),
                ("bw", ["--nointeraction", "delete", "item", var id]) => Ok(Items.RemoveAll(i => (string?)i["id"] == id) == 1 ? "" : "x"),
                _ => throw new InvalidOperationException($"unexpected call: {fileName} {string.Join(' ', a)}"),
            };
            return Task.FromResult(new ProcessResult(0, stdout, ""));
        }

        private static JsonObject Decode(string? stdin) =>
            JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(stdin!)))!.AsObject();

        private string CreateFolder(JsonObject folder)
        {
            var id = $"f{Folders.Count + 1}";
            Folders.Add(((string)folder["name"]!, id));
            return new JsonObject { ["id"] = id, ["name"] = folder["name"]!.DeepClone() }.ToJsonString();
        }

        private string CreateItem(JsonObject item)
        {
            item["id"] = $"i{Items.Count + 1}";
            Items.Add(item);
            return item.ToJsonString();
        }

        private string EditItem(string id, JsonObject item)
        {
            Items[Items.FindIndex(i => (string?)i["id"] == id)] = item;
            return item.ToJsonString();
        }
    }

    private static SyncConfig Config(string onDelete = "trash") => ConfigLoader.Parse($"""
        bitwarden: {"{"} server: "https://vault.example.invalid/" {"}"}
        mappings:
          - {"{"} source: dev, folder: gopass/dev, exclude: ["dev/skip/**"] {"}"}
        onDelete: {onDelete}
        """);

    private static async Task<(int Exit, string Output)> Run(FakeClis clis, SyncConfig config, bool apply, bool allowEmpty = false)
    {
        var output = new StringWriter();
        var runner = new SyncRunner(config, new GopassClient(clis, "gopass"), new BwClient(clis, "bw"), output);
        var exit = await runner.RunAsync(new SyncOptions(apply, allowEmpty), TestContext.Current.CancellationToken);
        return (exit, output.ToString());
    }

    private static FakeClis Store()
    {
        var clis = new FakeClis();
        clis.Gopass["dev/app"] = $"{Secret}\nusername: alice\nurl: https://app.invalid";
        clis.Gopass["dev/skip/me"] = "nope";
        clis.Gopass["personal/bank"] = "other";
        return clis;
    }

    [Fact]
    public async Task DryRunWritesNothing()
    {
        var clis = Store();
        var (exit, output) = await Run(clis, Config(), apply: false);

        Assert.Equal(0, exit);
        Assert.Contains("(new folder)", output, StringComparison.Ordinal);
        Assert.Contains("+ create  app", output, StringComparison.Ordinal);
        Assert.Contains("Dry run: 1 change(s)", output, StringComparison.Ordinal);
        Assert.DoesNotContain(clis.Calls, c => c.Args.Contains("create") || c.Args.Contains("edit") || c.Args.Contains("delete"));
        Assert.DoesNotContain(clis.Calls, c => c.Args.Contains("dev/skip/me") || c.Args.Contains("personal/bank"));
    }

    [Fact]
    public async Task ApplyThenRerunIsUnchanged()
    {
        var clis = Store();
        Assert.Equal(0, (await Run(clis, Config(), apply: true)).Exit);

        var item = Assert.Single(clis.Items);
        Assert.Equal("app", (string?)item["name"]);
        Assert.Equal("f1", (string?)item["folderId"]);
        Assert.Equal(Secret, (string?)item["login"]!["password"]);

        var (_, output) = await Run(clis, Config(), apply: false);
        Assert.Contains("= unchanged: 1", output, StringComparison.Ordinal);
        Assert.Contains("Dry run: nothing to change.", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangesAndDeletionsArePropagated()
    {
        var clis = Store();
        clis.Gopass["dev/old"] = "x";
        await Run(clis, Config(), apply: true);

        clis.Gopass["dev/app"] = $"new-{Secret}\nusername: alice\nurl: https://app.invalid";
        clis.Gopass.Remove("dev/old");
        var (_, output) = await Run(clis, Config(), apply: true);

        Assert.Contains("~ update  app  (password)", output, StringComparison.Ordinal);
        Assert.Contains("- delete  old", output, StringComparison.Ordinal);
        Assert.Equal($"new-{Secret}", (string?)Assert.Single(clis.Items)["login"]!["password"]);
    }

    [Fact]
    public async Task SecretsNeverGoIntoArgumentsOrOutput()
    {
        var clis = Store();
        var (_, output) = await Run(clis, Config(), apply: true);

        Assert.DoesNotContain(Secret, output, StringComparison.Ordinal);
        Assert.DoesNotContain(clis.Calls, c => c.Args.Any(a => a.Contains(Secret, StringComparison.Ordinal)));
        Assert.Contains(clis.Calls, c => c.Stdin is not null);
    }

    [Fact]
    public async Task RefusesToEmptyAFolder()
    {
        var clis = Store();
        await Run(clis, Config(), apply: true);
        clis.Gopass.Remove("dev/app");

        var e = await Assert.ThrowsAsync<SyncException>(() => Run(clis, Config(), apply: true));
        Assert.Contains("refusing", e.Message, StringComparison.Ordinal);
        Assert.Single(clis.Items);

        await Run(clis, Config(), apply: true, allowEmpty: true);
        Assert.Empty(clis.Items);
    }

    [Fact]
    public async Task LockedVaultOrOtherServerStops()
    {
        var clis = Store();
        clis.Status = "locked";
        var e = await Assert.ThrowsAsync<SyncException>(() => Run(clis, Config(), apply: false));
        Assert.Contains("bw unlock", e.Message, StringComparison.Ordinal);

        clis.Status = "unlocked";
        var other = Config();
        other.Bitwarden.Server = "https://vault.other.invalid";
        e = await Assert.ThrowsAsync<SyncException>(() => Run(clis, other, apply: false));
        Assert.Contains("the config wants", e.Message, StringComparison.Ordinal);
    }
}

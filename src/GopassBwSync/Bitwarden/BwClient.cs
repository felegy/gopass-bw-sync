using System.Text;
using System.Text.Json.Nodes;
using GopassBwSync.Cli;

namespace GopassBwSync.Bitwarden;

internal sealed record BwStatus(string Status, string? ServerUrl);

internal sealed record BwFolder(string Id, string Name);

/// <summary>
/// The official <c>bw</c> CLI. It does the Bitwarden crypto; this class only builds its JSON. Objects are sent base64 encoded
/// on stdin, as <c>bw encode | bw create</c> does, never as an argument. The session comes from <c>BW_SESSION</c>.
/// JSON is handled as <see cref="JsonNode"/>: no reflection (Native AOT), and edits keep the fields this tool does not know.
/// </summary>
internal sealed class BwClient(IProcessRunner runner, string binary)
{
    public async Task<BwStatus> StatusAsync(CancellationToken ct)
    {
        var json = await RunJsonAsync(["status"], null, ct).ConfigureAwait(false);
        return new BwStatus(Str(json["status"]) ?? "unknown", Str(json["serverUrl"]));
    }

    /// <summary>Pulls the vault from the server into the CLI's local cache.</summary>
    public Task SyncAsync(CancellationToken ct) => RunAsync(["sync"], null, ct);

    public async Task<IReadOnlyList<BwFolder>> ListFoldersAsync(CancellationToken ct)
    {
        var json = await RunJsonAsync(["list", "folders"], null, ct).ConfigureAwait(false);
        // "No Folder" comes with id null.
        return json.AsArray()
            .Select(f => (Id: Str(f?["id"]), Name: Str(f?["name"])))
            .Where(f => f.Id is not null && f.Name is not null)
            .Select(f => new BwFolder(f.Id!, f.Name!))
            .ToList();
    }

    public async Task<string> CreateFolderAsync(string name, CancellationToken ct)
    {
        var created = await RunJsonAsync(["create", "folder"], new JsonObject { ["name"] = name }, ct).ConfigureAwait(false);
        return Str(created["id"]) ?? throw new SyncException("bw create folder returned no id");
    }

    public async Task<IReadOnlyList<JsonObject>> ListItemsAsync(string folderId, CancellationToken ct)
    {
        var json = await RunJsonAsync(["list", "items", "--folderid", folderId], null, ct).ConfigureAwait(false);
        return json.AsArray().OfType<JsonObject>().ToList();
    }

    public async Task<string> CreateItemAsync(JsonObject item, CancellationToken ct)
    {
        var created = await RunJsonAsync(["create", "item"], item, ct).ConfigureAwait(false);
        return Str(created["id"]) ?? throw new SyncException("bw create item returned no id");
    }

    public Task EditItemAsync(string id, JsonObject item, CancellationToken ct) => RunAsync(["edit", "item", id], item, ct);

    /// <summary>Soft delete: the item goes to the trash, where Bitwarden keeps it for 30 days.</summary>
    public Task DeleteItemAsync(string id, CancellationToken ct) => RunAsync(["delete", "item", id], null, ct);

    internal static string? Str(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private async Task<JsonNode> RunJsonAsync(string[] args, JsonObject? input, CancellationToken ct)
    {
        var stdout = await RunAsync(args, input, ct).ConfigureAwait(false);
        try
        {
            return JsonNode.Parse(stdout) ?? throw new SyncException($"bw {args[0]} {args.ElementAtOrDefault(1)} returned null");
        }
        catch (System.Text.Json.JsonException e)
        {
            throw new SyncException($"bw {args[0]} {args.ElementAtOrDefault(1)} did not return JSON", e);
        }
    }

    private async Task<string> RunAsync(string[] args, JsonObject? input, CancellationToken ct)
    {
        string? stdin = input is null ? null : Convert.ToBase64String(Encoding.UTF8.GetBytes(input.ToJsonString()));
        // --nointeraction: fail instead of prompting (for the master password, for example).
        var r = await runner.RunAsync(binary, ["--nointeraction", .. args], stdin, ct).ConfigureAwait(false);
        if (r.ExitCode != 0)
        {
            throw new SyncException($"bw {args[0]} {args.ElementAtOrDefault(1)} failed (exit {r.ExitCode}): {r.StdErr.Trim()}");
        }
        return r.StdOut;
    }
}

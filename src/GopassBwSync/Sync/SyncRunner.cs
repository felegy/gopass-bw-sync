using GopassBwSync.Bitwarden;
using GopassBwSync.Config;
using GopassBwSync.Gopass;

namespace GopassBwSync.Sync;

internal sealed record SyncOptions(bool Apply, bool AllowEmpty);

/// <summary>One run: read gopass, compare with the Bitwarden folders, print the plan, and with <c>--apply</c> carry it out.</summary>
internal sealed class SyncRunner(SyncConfig config, GopassClient gopass, BwClient bw, TextWriter output)
{
    public async Task<int> RunAsync(SyncOptions options, CancellationToken ct)
    {
        await CheckBitwardenAsync(ct).ConfigureAwait(false);
        await bw.SyncAsync(ct).ConfigureAwait(false);

        var folders = await bw.ListFoldersAsync(ct).ConfigureAwait(false);
        var entries = await gopass.ListAsync(ct).ConfigureAwait(false);

        var plans = new List<(Mapping Mapping, FolderPlan Plan)>();
        foreach (var mapping in config.Mappings)
        {
            var folder = folders.FirstOrDefault(f => string.Equals(f.Name, mapping.Folder, StringComparison.Ordinal));
            var desired = new List<DesiredItem>();
            foreach (var path in Mapper.Select(entries, mapping))
            {
                var secret = await gopass.ShowAsync(path, ct).ConfigureAwait(false);
                desired.Add(Mapper.ToItem(secret, mapping, config.Fields));
            }
            var existing = folder is null ? [] : await bw.ListItemsAsync(folder.Id, ct).ConfigureAwait(false);
            var plan = Planner.Plan(mapping.Folder, mapping.Source, folder is null, desired, existing, config.OnDelete == "trash");

            // An empty source with mirrors in the folder is more likely a wrong path or mount than a deliberate wipe.
            if (desired.Count == 0 && plan.Actions.Any(a => a.Kind == ActionKind.Delete) && !options.AllowEmpty)
            {
                throw new SyncException(
                    $"gopass has no entries under '{mapping.Source}', but folder '{mapping.Folder}' has mirrors: refusing to delete them all. " +
                    "Check the source; pass --allow-empty if this is intended.");
            }
            plans.Add((mapping, plan));
        }

        Report.Print(output, plans.Select(p => p.Plan), options.Apply);
        if (!options.Apply)
        {
            return 0;
        }

        foreach (var (_, plan) in plans)
        {
            await ApplyAsync(plan, folders, ct).ConfigureAwait(false);
        }
        output.WriteLine("Done.");
        return 0;
    }

    private async Task CheckBitwardenAsync(CancellationToken ct)
    {
        var status = await bw.StatusAsync(ct).ConfigureAwait(false);
        if (status.Status != "unlocked")
        {
            throw new SyncException(
                $"the Bitwarden CLI is {status.Status}. Log in (bw login) and unlock it: export BW_SESSION=\"$(bw unlock --raw)\"");
        }
        if (config.Bitwarden.Server is { Length: > 0 } want
            && !string.Equals(want.TrimEnd('/'), status.ServerUrl?.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
        {
            throw new SyncException($"bw is logged in to {status.ServerUrl ?? "the default server"}, the config wants {want}");
        }
    }

    private async Task ApplyAsync(FolderPlan plan, IReadOnlyList<BwFolder> folders, CancellationToken ct)
    {
        if (plan.Actions.Count == 0)
        {
            return;
        }
        var folderId = folders.FirstOrDefault(f => f.Name == plan.Folder)?.Id;
        if (folderId is null)
        {
            folderId = await bw.CreateFolderAsync(plan.Folder, ct).ConfigureAwait(false);
            output.WriteLine($"created folder {plan.Folder}");
        }

        foreach (var action in plan.Actions)
        {
            switch (action.Kind)
            {
                case ActionKind.Create:
                    await bw.CreateItemAsync(ItemBuilder.New(action.Desired!, folderId), ct).ConfigureAwait(false);
                    break;
                case ActionKind.Update:
                    await bw.EditItemAsync(action.ItemId!, ItemBuilder.Updated(action.Existing!, action.Desired!), ct).ConfigureAwait(false);
                    break;
                case ActionKind.Delete:
                    await bw.DeleteItemAsync(action.ItemId!, ct).ConfigureAwait(false);
                    break;
            }
        }
    }
}

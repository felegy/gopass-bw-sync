using System.Reflection;
using GopassBwSync;
using GopassBwSync.Bitwarden;
using GopassBwSync.Cli;
using GopassBwSync.Config;
using GopassBwSync.Gopass;
using GopassBwSync.Sync;

const string Usage = """
    Usage: gopass-bw-sync [--config <path>] [--apply] [--allow-empty]
           gopass-bw-sync --version | --help

    Mirrors gopass folders into Bitwarden folders, one way. Without --apply it only prints what it would change.

      --config <path>  the YAML config (default: $GOPASS_BW_SYNC_CONFIG, else {0})
      --apply          make the changes
      --allow-empty    allow deleting every mirror of a mapping whose gopass folder is empty

    Needs gopass and an unlocked bw: export BW_SESSION="$(bw unlock --raw)"
    """;

string? configPath = null;
bool apply = false, allowEmpty = false;

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--help" or "-h":
            Console.WriteLine(Usage.Replace("{0}", ConfigLoader.DefaultPath(), StringComparison.Ordinal));
            return 0;
        case "--version":
            var version = typeof(SyncConfig).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            Console.WriteLine($"gopass-bw-sync {version}");
            return 0;
        case "--apply":
            apply = true;
            break;
        case "--allow-empty":
            allowEmpty = true;
            break;
        case "--config" when i + 1 < args.Length:
            configPath = args[++i];
            break;
        default:
            Console.Error.WriteLine($"unknown argument: {args[i]}\n");
            Console.Error.WriteLine(Usage.Replace("{0}", ConfigLoader.DefaultPath(), StringComparison.Ordinal));
            return 2;
    }
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

SyncConfig config;
try
{
    config = ConfigLoader.Load(ConfigLoader.ResolvePath(configPath));
}
catch (SyncException e)
{
    Console.Error.WriteLine($"error: {e.Message}");
    return 2;
}

var runner = new ProcessRunner();
var sync = new SyncRunner(config, new GopassClient(runner, config.Gopass.Binary), new BwClient(runner, config.Bitwarden.Binary), Console.Out);
try
{
    return await sync.RunAsync(new SyncOptions(apply, allowEmpty), cts.Token).ConfigureAwait(false);
}
catch (SyncException e)
{
    Console.Error.WriteLine($"error: {e.Message}");
    return 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("cancelled");
    return 130;
}

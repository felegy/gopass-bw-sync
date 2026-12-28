using GopassBwSync.Cli;

namespace GopassBwSync.Gopass;

internal sealed class GopassClient(IProcessRunner runner, string binary)
{
    /// <summary>All entry paths of the store, mounts included (<c>gopass ls --flat</c>).</summary>
    public async Task<IReadOnlyList<string>> ListAsync(CancellationToken ct)
    {
        var r = await RunAsync(["ls", "--flat"], ct).ConfigureAwait(false);
        return r.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    /// <summary>
    /// The raw entry. <c>-n</c>: no parsing, <c>-u</c>: the password even with safecontent on, <c>--nosync</c>: no git pull per entry
    /// (run <c>gopass sync</c> before if the store has a remote). Each call decrypts once (gpg, maybe a YubiKey touch).
    /// </summary>
    public async Task<GopassSecret> ShowAsync(string path, CancellationToken ct)
    {
        var r = await RunAsync(["show", "-n", "-u", "--nosync", path], ct).ConfigureAwait(false);
        var raw = r.StdOut.EndsWith('\n') ? r.StdOut[..^1] : r.StdOut;
        return GopassSecret.Parse(path, raw);
    }

    private async Task<ProcessResult> RunAsync(string[] args, CancellationToken ct)
    {
        var r = await runner.RunAsync(binary, args, null, ct).ConfigureAwait(false);
        if (r.ExitCode != 0)
        {
            throw new SyncException($"gopass {args[0]} failed (exit {r.ExitCode}): {r.StdErr.Trim()}");
        }
        return r;
    }
}

using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace GopassBwSync.Cli;

internal sealed record ProcessResult(int ExitCode, string StdOut, string StdErr);

/// <summary>Runs the external CLIs (gopass, bw). Behind an interface so that tests can fake them.</summary>
internal interface IProcessRunner
{
    /// <summary>
    /// Runs <paramref name="fileName"/> with <paramref name="args"/>. Secrets go only through <paramref name="stdin"/>, never
    /// into the arguments: those are visible to every local user (/proc/*/cmdline, ps).
    /// </summary>
    Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> args, string? stdin = null, CancellationToken ct = default);
}

internal sealed class ProcessRunner : IProcessRunner
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public async Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> args, string? stdin = null, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8NoBom,
            StandardOutputEncoding = Utf8NoBom,
            StandardErrorEncoding = Utf8NoBom,
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        Process process;
        try
        {
            process = Process.Start(psi) ?? throw new SyncException($"could not start {fileName}");
        }
        catch (Win32Exception e)
        {
            throw new SyncException($"could not start {fileName}: {e.Message}. Is it installed and on PATH (or set its path in the config)?", e);
        }

        using (process)
        {
            try
            {
                var stdout = process.StandardOutput.ReadToEndAsync(ct);
                var stderr = process.StandardError.ReadToEndAsync(ct);
                if (stdin is not null)
                {
                    await process.StandardInput.WriteAsync(stdin.AsMemory(), ct).ConfigureAwait(false);
                }
                process.StandardInput.Close();
                await process.WaitForExitAsync(ct).ConfigureAwait(false);
                return new ProcessResult(process.ExitCode, await stdout.ConfigureAwait(false), await stderr.ConfigureAwait(false));
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                throw;
            }
        }
    }
}

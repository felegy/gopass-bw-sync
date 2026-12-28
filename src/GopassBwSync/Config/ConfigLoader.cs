using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace GopassBwSync.Config;

internal static class ConfigLoader
{
    public const string EnvVar = "GOPASS_BW_SYNC_CONFIG";

    /// <summary>
    /// The default path: <c>~/.config/gopass-bw-sync/config.yaml</c> on Linux (or under <c>$XDG_CONFIG_HOME</c>),
    /// <c>~/Library/Application Support/gopass-bw-sync/config.yaml</c> on macOS, <c>%APPDATA%\gopass-bw-sync\config.yaml</c> on Windows.
    /// </summary>
    public static string DefaultPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "gopass-bw-sync", "config.yaml");

    public static string ResolvePath(string? fromArgs) =>
        fromArgs ?? (Environment.GetEnvironmentVariable(EnvVar) is { Length: > 0 } fromEnv ? fromEnv : DefaultPath());

    public static SyncConfig Load(string path)
    {
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        // UseSystemResourceKeys strips the runtime's messages, so these are written out here.
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new SyncException($"no config at {path}. Create one (see config.example.yaml) or pass --config.", e);
        }
        catch (UnauthorizedAccessException e)
        {
            throw new SyncException($"cannot read the config {path}: permission denied", e);
        }
        catch (IOException e)
        {
            throw new SyncException($"cannot read the config {path}: {e.Message}", e);
        }
        return Parse(text, path);
    }

    public static SyncConfig Parse(string yaml, string source = "config")
    {
        var deserializer = new StaticDeserializerBuilder(new YamlContext())
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .Build();

        SyncConfig? config;
        try
        {
            config = deserializer.Deserialize<SyncConfig>(yaml);
        }
        catch (YamlException e)
        {
            throw new SyncException($"{source}: {e.Message}", e);
        }
        config ??= new SyncConfig();
        Validate(config, source);
        return config;
    }

    private static void Validate(SyncConfig config, string source)
    {
        var errors = new List<string>();
        if (config.Mappings.Count == 0)
        {
            errors.Add("no mappings: add at least one under 'mappings'");
        }
        if (config.OnDelete is not ("trash" or "keep"))
        {
            errors.Add($"onDelete must be 'trash' or 'keep', not '{config.OnDelete}'");
        }
        if (string.IsNullOrWhiteSpace(config.Gopass.Binary) || string.IsNullOrWhiteSpace(config.Bitwarden.Binary))
        {
            errors.Add("gopass.binary and bitwarden.binary must not be empty");
        }

        for (var i = 0; i < config.Mappings.Count; i++)
        {
            var m = config.Mappings[i];
            var prefix = m.Source.Trim().Trim('/');
            if (prefix.Length == 0)
            {
                errors.Add($"mappings[{i}].source is empty: name a gopass folder, a mirror of the whole store is not supported");
            }
            m.Source = prefix + "/";
            m.Folder = m.Folder.Trim().Trim('/');
            if (m.Folder.Length == 0)
            {
                errors.Add($"mappings[{i}].folder is empty");
            }
        }

        for (var i = 0; i < config.Mappings.Count; i++)
        {
            for (var j = i + 1; j < config.Mappings.Count; j++)
            {
                var (a, b) = (config.Mappings[i], config.Mappings[j]);
                // One owner per folder: otherwise each mapping would see the other's items as stale and delete them.
                if (string.Equals(a.Folder, b.Folder, StringComparison.Ordinal))
                {
                    errors.Add($"mappings[{i}] and mappings[{j}] use the same folder '{a.Folder}'");
                }
                if (a.Source.StartsWith(b.Source, StringComparison.Ordinal) || b.Source.StartsWith(a.Source, StringComparison.Ordinal))
                {
                    errors.Add($"mappings[{i}] ('{a.Source}') and mappings[{j}] ('{b.Source}') overlap");
                }
            }
        }

        if (errors.Count > 0)
        {
            throw new SyncException($"{source}:\n  " + string.Join("\n  ", errors));
        }
    }
}

using YamlDotNet.Serialization;

namespace GopassBwSync.Config;

// The YAML model. Plain classes with setters: the static generator (YamlStaticContext) writes the deserializer for them,
// so no reflection is needed at run time (Native AOT).

[YamlSerializable]
public sealed class SyncConfig
{
    public GopassSettings Gopass { get; set; } = new();
    public BitwardenSettings Bitwarden { get; set; } = new();
    public List<Mapping> Mappings { get; set; } = [];
    public FieldSettings Fields { get; set; } = new();

    /// <summary>What happens to a mirrored item when its gopass entry is gone: <c>trash</c> or <c>keep</c>.</summary>
    public string OnDelete { get; set; } = "trash";
}

[YamlSerializable]
public sealed class GopassSettings
{
    public string Binary { get; set; } = "gopass";
}

[YamlSerializable]
public sealed class BitwardenSettings
{
    public string Binary { get; set; } = "bw";

    /// <summary>If set, the sync refuses to run unless <c>bw</c> is logged in to this server.</summary>
    public string? Server { get; set; }
}

[YamlSerializable]
public sealed class Mapping
{
    /// <summary>gopass path prefix, for example <c>dev/</c>.</summary>
    public string Source { get; set; } = "";

    /// <summary>Bitwarden folder that mirrors it, for example <c>gopass/dev</c>. One folder per mapping.</summary>
    public string Folder { get; set; } = "";

    /// <summary>Globs over the full gopass path: <c>*</c> within one path segment, <c>**</c> across segments.</summary>
    public List<string> Exclude { get; set; } = [];
}

[YamlSerializable]
public sealed class FieldSettings
{
    public List<string> Username { get; set; } = ["username", "user", "login"];
    public List<string> Url { get; set; } = ["url", "website", "uri"];
    public List<string> Totp { get; set; } = ["otp", "totp"];

    /// <summary>Other keys that become hidden custom fields; the rest become text fields.</summary>
    public List<string> Hidden { get; set; } = [];
}

[YamlStaticContext]
public partial class YamlContext : StaticContext
{
}

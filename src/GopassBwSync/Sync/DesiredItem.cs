namespace GopassBwSync.Sync;

internal sealed record DesiredField(string Name, string Value, bool Hidden);

/// <summary>What the Bitwarden login item of one gopass entry should look like.</summary>
internal sealed record DesiredItem(
    string GopassPath,
    string Name,
    string? Username,
    string? Password,
    string? Totp,
    IReadOnlyList<string> Uris,
    string? Notes,
    IReadOnlyList<DesiredField> Fields);

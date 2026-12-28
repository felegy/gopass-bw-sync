using GopassBwSync.Config;

namespace GopassBwSync.Tests;

public class ConfigLoaderTests
{
    [Fact]
    public void FullConfig()
    {
        var c = ConfigLoader.Parse("""
            gopass:
              binary: /usr/bin/gopass
            bitwarden:
              binary: bw
              server: https://vault.example.invalid
            mappings:
              - source: /dev/
                folder: gopass/dev/
                exclude: ["dev/ci/**"]
            fields:
              hidden: [api_key]
            onDelete: keep
            """);
        Assert.Equal("/usr/bin/gopass", c.Gopass.Binary);
        Assert.Equal("https://vault.example.invalid", c.Bitwarden.Server);
        var m = Assert.Single(c.Mappings);
        Assert.Equal("dev/", m.Source);
        Assert.Equal("gopass/dev", m.Folder);
        Assert.Equal(["dev/ci/**"], m.Exclude);
        Assert.Equal(["api_key"], c.Fields.Hidden);
        Assert.Equal(["username", "user", "login"], c.Fields.Username);
        Assert.Equal("keep", c.OnDelete);
    }

    [Fact]
    public void Defaults()
    {
        var c = ConfigLoader.Parse("mappings:\n  - { source: dev, folder: Dev }\n");
        Assert.Equal("gopass", c.Gopass.Binary);
        Assert.Equal("bw", c.Bitwarden.Binary);
        Assert.Null(c.Bitwarden.Server);
        Assert.Equal("trash", c.OnDelete);
    }

    [Theory]
    [InlineData("mappings: []", "no mappings")]
    [InlineData("mappings:\n  - { source: dev, folder: Dev }\nonDelete: purge", "onDelete")]
    [InlineData("mappings:\n  - { source: '/', folder: Dev }", "source is empty")]
    [InlineData("mappings:\n  - { source: dev, folder: A }\n  - { source: dev/sub, folder: B }", "overlap")]
    [InlineData("mappings:\n  - { source: a, folder: A }\n  - { source: b, folder: A }", "same folder")]
    [InlineData("mapings:\n  - { source: dev, folder: Dev }", "mapings")]
    public void Rejects(string yaml, string expected)
    {
        var e = Assert.Throws<SyncException>(() => ConfigLoader.Parse(yaml));
        Assert.Contains(expected, e.Message, StringComparison.Ordinal);
    }
}

using GopassBwSync.Config;
using GopassBwSync.Gopass;
using GopassBwSync.Sync;

namespace GopassBwSync.Tests;

public class MapperTests
{
    private static readonly Mapping Dev = new() { Source = "dev/", Folder = "gopass/dev", Exclude = ["dev/ci/**", "dev/*.old"] };

    [Fact]
    public void MapsTheKnownKeys()
    {
        var secret = GopassSecret.Parse("dev/app/db",
            "pw\nUser: alice\nurl: https://a.invalid\nwebsite: https://b.invalid\notp: otpauth://totp/x?secret=AAAA\napi_key: k\nport: 5432\nnotes here");
        var item = Mapper.ToItem(secret, Dev, new FieldSettings { Hidden = ["API_KEY"] });

        Assert.Equal("app/db", item.Name);
        Assert.Equal("alice", item.Username);
        Assert.Equal("pw", item.Password);
        Assert.Equal("otpauth://totp/x?secret=AAAA", item.Totp);
        Assert.Equal(["https://a.invalid", "https://b.invalid"], item.Uris);
        Assert.Equal("notes here", item.Notes);
        Assert.Equal(
            [new DesiredField("api_key", "k", true), new DesiredField("port", "5432", false), new DesiredField(Mapper.MarkerField, "dev/app/db", false)],
            item.Fields);
    }

    [Fact]
    public void SelectsUnderTheSourceWithoutExcluded()
    {
        var all = new[] { "dev/a", "dev/ci/token", "dev/ci/x/y", "dev/b.old", "dev/sub/b.old", "devx/c", "personal/bank", "dev/" };
        Assert.Equal(["dev/a", "dev/sub/b.old"], Mapper.Select(all, Dev));
    }
}

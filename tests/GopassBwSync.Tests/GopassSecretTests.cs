using GopassBwSync.Gopass;

namespace GopassBwSync.Tests;

public class GopassSecretTests
{
    [Fact]
    public void PasswordOnly()
    {
        var s = GopassSecret.Parse("dev/token", "abc");
        Assert.Equal("abc", s.Password);
        Assert.Empty(s.Fields);
        Assert.Equal("", s.Notes);
    }

    [Fact]
    public void FieldsThenNotes()
    {
        var s = GopassSecret.Parse("dev/x", "pw\r\nusername: alice\nurl: https://example.invalid/login\napi_key:abc\n---\nfree text\nline: two\n");
        Assert.Equal("pw", s.Password);
        Assert.Equal(
            [new("username", "alice"), new("url", "https://example.invalid/login"), new("api_key", "abc")],
            s.Fields);
        Assert.Equal("---\nfree text\nline: two", s.Notes);
    }

    [Fact]
    public void BareUrlLineIsNotAField()
    {
        var s = GopassSecret.Parse("dev/x", "pw\nhttps://example.invalid/\nuser: bob");
        Assert.Empty(s.Fields);
        Assert.Equal("https://example.invalid/\nuser: bob", s.Notes);
    }
}

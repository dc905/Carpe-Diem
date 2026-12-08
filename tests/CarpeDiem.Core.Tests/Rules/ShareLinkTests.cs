using CarpeDiem.Core.Rules;
using Xunit;

namespace CarpeDiem.Core.Tests.Rules;

public class ShareLinkTests
{
    [Theory]
    [InlineData("https://carpe-diem.onrender.com/share/AbC_123-xyz456", "AbC_123-xyz456")]
    [InlineData("  carpe-diem.onrender.com/share/AbC_123-xyz456?utm=1 ", "AbC_123-xyz456")]
    [InlineData("AbC_123-xyz456", "AbC_123-xyz456")]
    [InlineData("https://example.com/share/", null)]
    [InlineData("short", null)]
    [InlineData("has spaces in it", null)]
    [InlineData("", null)]
    public void Extracts_the_token(string input, string? expected) => Assert.Equal(expected, ShareLink.TokenFrom(input));
}

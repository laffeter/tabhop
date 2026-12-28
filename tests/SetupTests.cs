using Tabhop.Core;
using Xunit;

public class SetupTests
{
    private static readonly byte[] Old = { 1, 2, 3 }, New = { 1, 2, 4 };

    [Fact]
    public void The_installed_copy_just_runs() =>
        Assert.Equal(StartAs.Run, Setup.Decide(true, Old, Old, true));

    [Fact]
    public void A_first_download_offers_to_install() =>
        Assert.Equal(StartAs.OfferInstall, Setup.Decide(false, null, New, true));

    [Fact]
    public void Someone_who_declined_is_not_asked_again() =>
        Assert.Equal(StartAs.Run, Setup.Decide(false, null, New, false));

    [Fact]
    public void A_different_build_offers_to_update_even_after_declining()
    {
        Assert.Equal(StartAs.OfferUpdate, Setup.Decide(false, Old, New, true));
        Assert.Equal(StartAs.OfferUpdate, Setup.Decide(false, Old, New, false));
        Assert.Equal(StartAs.OfferUpdate, Setup.Decide(false, Old, new byte[] { 1, 2 }, true));
    }

    [Fact]
    public void The_same_build_starts_the_installed_copy() =>
        Assert.Equal(StartAs.StartInstalled, Setup.Decide(false, Old, new byte[] { 1, 2, 3 }, true));

    [Theory]
    [InlineData("0.1.0+451e967cb21a", "0.1.0 (451e967)")]
    [InlineData("0.1.0+451", "0.1.0 (451)")]
    [InlineData("0.1.0", "0.1.0")]
    [InlineData(null, "")]
    public void Versions_are_shortened(string? version, string expected) =>
        Assert.Equal(expected, Setup.ShortVersion(version));
}

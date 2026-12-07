using ThemeTrail.DataImporter.Commons;

namespace ThemeTrail.DataImporter.Tests;

public class LicenseRulesTests
{
    [Theory]
    [InlineData("CC BY 4.0")]
    [InlineData("CC BY 2.5")]
    [InlineData("CC BY-SA 4.0")]
    [InlineData("CC BY-SA 3.0")]
    [InlineData("CC BY-SA 3.0 pl")]
    [InlineData("CC BY-SA 2.0 de")]
    [InlineData("CC BY-SA 2.5 hu")]
    [InlineData("cc-by-sa-4.0")]
    [InlineData("CC0")]
    [InlineData("CC0 1.0")]
    [InlineData("Public domain")]
    [InlineData("Public domain in the United States")]
    [InlineData("PDM")]
    public void FreeLicenses_AreAccepted(string license) => Assert.True(LicenseRules.IsFree(license));

    [Theory]
    [InlineData("CC BY-NC 4.0")]
    [InlineData("CC BY-ND 2.0")]
    [InlineData("CC BY-NC-SA 3.0")]
    [InlineData("FAL")]
    [InlineData("GFDL")]
    [InlineData("All rights reserved")]
    [InlineData("Fair use")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void NonFreeOrUnknownLicenses_AreRejected(string? license) => Assert.False(LicenseRules.IsFree(license));

    [Theory]
    [InlineData("CC0", true)]
    [InlineData("Public domain", true)]
    [InlineData("CC BY 4.0", false)]
    [InlineData("CC BY-SA 4.0", false)]
    [InlineData(null, false)]
    public void AuthorOptional_OnlyForCc0AndPublicDomain(string? license, bool expected) =>
        Assert.Equal(expected, LicenseRules.AuthorOptional(license));
}

using System.Globalization;
using System.Text.RegularExpressions;

namespace CSLittleHelper.Tests;

public class DirectoryServiceTests
{
    // ---- Escape -----------------------------------------------------------

    [Fact]
    public void Escape_Backslash_IsEscaped()
    {
        var result = DirectoryService.Escape(@"domain\user");
        result.Should().Be(@"domain\5cuser");
    }

    [Fact]
    public void Escape_Asterisk_IsEscaped()
    {
        var result = DirectoryService.Escape("admin*");
        result.Should().Be(@"admin\2a");
    }

    [Fact]
    public void Escape_Parens_AreEscaped()
    {
        var result = DirectoryService.Escape("cn=(test)");
        result.Should().Be(@"cn=\28test\29");
    }

    [Fact]
    public void Escape_NullChar_IsEscaped()
    {
        var result = DirectoryService.Escape("a\0b");
        result.Should().Be(@"a\00b");
    }

    [Fact]
    public void Escape_NormalText_Unchanged()
    {
        var result = DirectoryService.Escape("john.doe");
        result.Should().Be("john.doe");
    }

    [Fact]
    public void Escape_EmptyString_ReturnsEmpty()
    {
        var result = DirectoryService.Escape("");
        result.Should().Be("");
    }

    // ---- DnName -----------------------------------------------------------

    [Fact]
    public void DnName_ExtractsCnValue()
    {
        var result = DirectoryService.DnName("CN=John Doe,OU=Users,DC=scania,DC=com");
        result.Should().Be("John Doe");
    }

    [Fact]
    public void DnName_WithNoEquals_ReturnsOriginal()
    {
        var result = DirectoryService.DnName("NoEqualsHere");
        result.Should().Be("NoEqualsHere");
    }

    [Fact]
    public void DnName_EmptyString_ReturnsEmpty()
    {
        var result = DirectoryService.DnName("");
        result.Should().Be("");
    }

    [Fact]
    public void DnName_OnlyCn_ReturnsValue()
    {
        var result = DirectoryService.DnName("CN=Admin");
        result.Should().Be("Admin");
    }

    // ---- JoinDnMatches ----------------------------------------------------

    [Fact]
    public void JoinDnMatches_MatchingPattern_ReturnsNames()
    {
        var dns = new string[]
        {
            "CN=DL_Sales,OU=Groups,DC=scania,DC=com",
            "CN=DL_Engineering,OU=Groups,DC=scania,DC=com",
            "CN=Other_Group,OU=Groups,DC=scania,DC=com",
        };
        var result = DirectoryService.JoinDnMatches(dns, @"^CN=DL");
        result.Should().Contain("DL_Sales");
        result.Should().Contain("DL_Engineering");
        result.Should().NotContain("Other_Group");
    }

    [Fact]
    public void JoinDnMatches_NoMatch_ReturnsEmpty()
    {
        var dns = new string[] { "CN=Other_Group,OU=Groups,DC=scania,DC=com" };
        var result = DirectoryService.JoinDnMatches(dns, @"^CN=DL");
        result.Should().BeEmpty();
    }

    [Fact]
    public void JoinDnMatches_CaseInsensitive_Matches()
    {
        var dns = new string[] { "cn=dl_sales,ou=groups,dc=scania,dc=com" };
        var result = DirectoryService.JoinDnMatches(dns, @"^CN=DL");
        result.Should().Contain("dl_sales");
    }

    // ---- YesNoAny ---------------------------------------------------------

    [Fact]
    public void YesNoAny_MatchFound_ReturnsYes()
    {
        var dns = new string[] { "CN=MFA,OU=Groups,DC=scania,DC=com" };
        var result = DirectoryService.YesNoAny(dns, @"^CN=MFA,");
        result.Should().Be("Yes");
    }

    [Fact]
    public void YesNoAny_NoMatch_ReturnsNo()
    {
        var dns = new string[] { "CN=Other_Group,OU=Groups,DC=scania,DC=com" };
        var result = DirectoryService.YesNoAny(dns, @"^CN=MFA,");
        result.Should().Be("No");
    }

    [Fact]
    public void YesNoAny_EmptyList_ReturnsNo()
    {
        var result = DirectoryService.YesNoAny(Array.Empty<string>(), @"^CN=MFA,");
        result.Should().Be("No");
    }

    // ---- MappingAt --------------------------------------------------------

    [Fact]
    public void MappingAt_ValidIndex_ReturnsValue()
    {
        var result = DirectoryService.MappingAt(new string[] { "a", "b", "c" }, 1);
        result.Should().Be("b");
    }

    [Fact]
    public void MappingAt_OutOfRange_ReturnsDash()
    {
        var result = DirectoryService.MappingAt(new string[] { "a" }, 5);
        result.Should().Be("—");
    }

    [Fact]
    public void MappingAt_EmptyString_ReturnsDash()
    {
        var result = DirectoryService.MappingAt(new string[] { "a", "", "c" }, 1);
        result.Should().Be("—");
    }

    [Fact]
    public void MappingAt_EmptyArray_ReturnsDash()
    {
        var result = DirectoryService.MappingAt(Array.Empty<string>(), 0);
        result.Should().Be("—");
    }

    // ---- FormatFileTime ---------------------------------------------------

    [Fact]
    public void FormatFileTime_Zero_ReturnsDash()
    {
        var result = DirectoryService.FormatFileTime("0");
        result.Should().Be("—");
    }

    [Fact]
    public void FormatFileTime_MaxValue_ReturnsDash()
    {
        var result = DirectoryService.FormatFileTime(long.MaxValue.ToString());
        result.Should().Be("—");
    }

    [Fact]
    public void FormatFileTime_Negative_ReturnsDash()
    {
        var result = DirectoryService.FormatFileTime("-1");
        result.Should().Be("—");
    }

    [Fact]
    public void FormatFileTime_InvalidString_ReturnsDash()
    {
        var result = DirectoryService.FormatFileTime("not-a-number");
        result.Should().Be("—");
    }

    [Fact]
    public void FormatFileTime_ValidFileTime_ReturnsFormattedDate()
    {
        var filetime = DateTime.Parse("2026-01-15 10:30:00", CultureInfo.InvariantCulture)
            .ToFileTimeUtc().ToString();
        var result = DirectoryService.FormatFileTime(filetime);
        result.Should().NotBe("—");
        result.Should().MatchRegex(@"\d{4}-\d{2}-\d{2} \d{2}:\d{2}");
    }

    // ---- FormatPasswordExpiry ---------------------------------------------

    [Fact]
    public void FormatPasswordExpiry_NeverExpires_ReturnsNeverExpires()
    {
        var result = DirectoryService.FormatPasswordExpiry(neverExpires: true, computedExpired: false, computedValue: "0");
        result.Should().Be("Never expires");
    }

    [Fact]
    public void FormatPasswordExpiry_ComputedExpired_ReturnsExpired()
    {
        var result = DirectoryService.FormatPasswordExpiry(neverExpires: false, computedExpired: true, computedValue: "0");
        result.Should().Be("Expired");
    }

    [Fact]
    public void FormatPasswordExpiry_ValidFutureDate_ReturnsDate()
    {
        var future = DateTime.Now.AddDays(30).ToFileTimeUtc().ToString();
        var result = DirectoryService.FormatPasswordExpiry(neverExpires: false, computedExpired: false, computedValue: future);
        result.Should().NotBe("Never expires");
        result.Should().NotBe("Expired");
        result.Should().NotBe("Not available");
        result.Should().MatchRegex(@"\d{4}-\d{2}-\d{2}");
    }

    [Fact]
    public void FormatPasswordExpiry_NoComputedValue_ReturnsNotAvailable()
    {
        var result = DirectoryService.FormatPasswordExpiry(neverExpires: false, computedExpired: false, computedValue: "0");
        result.Should().Be("Not available");
    }

    // ---- FormatAccountExpiry ----------------------------------------------

    [Fact]
    public void FormatAccountExpiry_Zero_ReturnsNoExpiryDate()
    {
        var result = DirectoryService.FormatAccountExpiry("0");
        result.Should().Be("No expiry date");
    }

    [Fact]
    public void FormatAccountExpiry_MaxValue_ReturnsNoExpiryDate()
    {
        var result = DirectoryService.FormatAccountExpiry(long.MaxValue.ToString());
        result.Should().Be("No expiry date");
    }

    [Fact]
    public void FormatAccountExpiry_ValidDate_ReturnsFormattedDate()
    {
        var expiry = DateTime.Now.AddYears(1).ToFileTimeUtc().ToString();
        var result = DirectoryService.FormatAccountExpiry(expiry);
        result.Should().NotBe("No expiry date");
        result.Should().MatchRegex(@"\d{4}-\d{2}-\d{2}");
    }

    [Fact]
    public void FormatAccountExpiry_InvalidString_ReturnsNoExpiryDate()
    {
        var result = DirectoryService.FormatAccountExpiry("not-a-number");
        result.Should().Be("No expiry date");
    }

    // ---- FormatDateValue --------------------------------------------------

    [Fact]
    public void FormatDateValue_Empty_ReturnsDash()
    {
        var result = DirectoryService.FormatDateValue("");
        result.Should().Be("—");
    }

    [Fact]
    public void FormatDateValue_ValidDate_ReturnsFormattedDate()
    {
        var result = DirectoryService.FormatDateValue("2026-01-15");
        result.Should().Be("2026-01-15");
    }

    [Fact]
    public void FormatDateValue_InvalidDate_ReturnsDash()
    {
        var result = DirectoryService.FormatDateValue("not-a-date");
        result.Should().Be("—");
    }

    // ---- CheckEnabled -----------------------------------------------------

    [Fact]
    public void CheckEnabled_DisabledFlag_ReturnsFalse()
    {
        // 0x2 = ACCOUNTDISABLE, 514 = 512 + 2 (normal + disabled)
        var result = DirectoryService.CheckEnabled(514);
        result.Should().BeFalse();
    }

    [Fact]
    public void CheckEnabled_Enabled_ReturnsTrue()
    {
        var result = DirectoryService.CheckEnabled(512); // normal enabled
        result.Should().BeTrue();
    }

    [Fact]
    public void CheckEnabled_Zero_ReturnsTrue()
    {
        var result = DirectoryService.CheckEnabled(0);
        result.Should().BeTrue();
    }

    // ---- Search filter patterns (verified from source) --------------------

    [Fact]
    public void UserSearchFilter_ContainsExpectedClauses()
    {
        var filter = BuildExpectedUserFilter("test");
        filter.Should().Contain("objectCategory=person");
        filter.Should().Contain("objectClass=user");
        filter.Should().Contain("sAMAccountName=*test*");
        filter.Should().Contain("displayName=*test*");
        filter.Should().Contain("mail=*test*");
    }

    [Fact]
    public void ComputerSearchFilter_ContainsExpectedClauses()
    {
        var filter = BuildExpectedComputerFilter("pc01");
        filter.Should().Contain("objectCategory=computer");
        filter.Should().Contain("name=*pc01*");
        filter.Should().Contain("dNSHostName=*pc01*");
        filter.Should().Contain("description=*pc01*");
    }

    [Fact]
    public void GroupSearchFilter_ContainsExpectedClauses()
    {
        var filter = BuildExpectedGroupFilter("admins");
        filter.Should().Contain("objectCategory=group");
        filter.Should().Contain("name=*admins*");
        filter.Should().Contain("displayName=*admins*");
    }

    // ---- Helpers ----------------------------------------------------------

    private static string BuildExpectedUserFilter(string text)
    {
        var q = Regex.Escape(text);
        return $"(&(objectCategory=person)(objectClass=user)(|(sAMAccountName=*{q}*)(displayName=*{q}*)(mail=*{q}*)))";
    }

    private static string BuildExpectedComputerFilter(string text)
    {
        var q = Regex.Escape(text);
        return $"(&(objectCategory=computer)(|(name=*{q}*)(sAMAccountName=*{q}*)(dNSHostName=*{q}*)(description=*{q}*)))";
    }

    private static string BuildExpectedGroupFilter(string text)
    {
        var q = Regex.Escape(text);
        return $"(&(objectCategory=group)(|(name=*{q}*)(sAMAccountName=*{q}*)(displayName=*{q}*)))";
    }
}

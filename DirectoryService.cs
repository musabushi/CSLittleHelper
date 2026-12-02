using System.DirectoryServices;
using System.Globalization;

namespace CSLittleHelper;

internal sealed record DirectoryChoice(string Name, string Account, string Details, string DistinguishedName)
{
    public override string ToString() => $"{Name}  |  {Account}  |  {Details}";
}

internal sealed class DirectoryService(string server, AdminCredentialStore credentials)
{
    private readonly string _root = $"LDAP://{server}";

    /// <summary>
    /// Opens an LDAP entry with the admin account entered in the app when one
    /// was supplied, otherwise with the signed-in Windows account.
    /// </summary>
    private DirectoryEntry CreateEntry(string path) =>
        credentials.TryGetDirectoryCredentials(out var userName, out var password)
            ? new DirectoryEntry(path, userName, password, AuthenticationTypes.Secure)
            : new DirectoryEntry(path);

    /// <summary>Default page size for paginated search results.</summary>
    internal const int SearchPageSize = 50;

    private static readonly string[] UserProperties =
    [
        "displayName", "sAMAccountName", "givenName", "sn", "mail", "telephoneNumber", "mobile",
        "department", "company", "departmentNumber", "physicalDeliveryOfficeName", "l", "co",
        "employeeType", "title", "manager", "memberOf", "managedObjects", "logonWorkstations",
        "homeDrive", "homeDirectory", "scriptPath", "extensionAttribute14", "msExchExtensionAttribute20",
        "targetAddress", "userAccountControl", "msDS-User-Account-Control-Computed", "lockoutTime", "pwdLastSet", "accountExpires",
        "lastLogonTimestamp", "lastBadPasswordTime", "whenCreated", "whenChanged",
        "msDS-UserPasswordExpiryTimeComputed", "distinguishedName", "objectClass"
    ];

    public List<DirectoryChoice> SearchUsers(string text, int skip = 0, int take = SearchPageSize)
    {
        var q = Escape(text.Trim());
        return Search(
            $"(&(objectCategory=person)(objectClass=user)(|(sAMAccountName=*{q}*)(displayName=*{q}*)(mail=*{q}*)))",
            ["displayName", "sAMAccountName", "mail", "distinguishedName"], MaxSearchResults)
            .Skip(skip).Take(take)
            .Select(x => new DirectoryChoice(
                First(x, "displayName", First(x, "sAMAccountName", "Unknown")),
                First(x, "sAMAccountName", string.Empty), First(x, "mail", string.Empty), First(x, "distinguishedName", string.Empty)))
            .ToList();
    }

    public List<DirectoryChoice> SearchComputers(string text, int skip = 0, int take = SearchPageSize)
    {
        var q = Escape(text.Trim());
        return Search(
            $"(&(objectCategory=computer)(|(name=*{q}*)(sAMAccountName=*{q}*)(dNSHostName=*{q}*)(description=*{q}*)))",
            ["name", "sAMAccountName", "dNSHostName", "operatingSystem", "distinguishedName"], MaxSearchResults)
            .Skip(skip).Take(take)
            .Select(x => new DirectoryChoice(First(x, "name", "Unknown"), First(x, "sAMAccountName", string.Empty),
                string.Join(" | ", new[] { First(x, "dNSHostName", string.Empty), First(x, "operatingSystem", string.Empty) }.Where(s => s.Length > 0)),
                First(x, "distinguishedName", string.Empty)))
            .ToList();
    }

    public Dictionary<string, string> GetUser(string distinguishedName)
    {
        var row = FindOne($"(&(objectCategory=person)(objectClass=user)(distinguishedName={Escape(distinguishedName)}))", UserProperties)
            ?? throw new InvalidOperationException("The selected user was not found in Active Directory.");
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Add(string label, string property, string? fallback = null) => values[label] = First(row, property, fallback ?? "—");

        Add("Name", "displayName");
        Add("User ID", "sAMAccountName");
        Add("First name", "givenName");
        Add("Last name", "sn");
        Add("Email", "mail");
        Add("Telephone", "telephoneNumber");
        Add("Mobile", "mobile");
        Add("Title", "title");
        Add("Department", "department");
        Add("Company", "company");
        Add("Cost centre", "departmentNumber");
        Add("Building", "physicalDeliveryOfficeName");
        Add("City", "l");
        Add("Country", "co");
        Add("Enabled", string.Empty, IsEnabled(row) ? "Yes" : "No");
        Add("Account locked", string.Empty, IsLocked(row) ? "Yes" : "No");
        Add("Password never expires", string.Empty, HasFlag(row, 0x10000) ? "Yes" : "No");
        Add("Password expired", string.Empty, HasComputedFlag(row, 0x800000) ? "Yes" : "No");
        Add("Password last set", string.Empty, FileTime(row, "pwdLastSet"));
        Add("Password expires", string.Empty, PasswordExpiry(row));
        Add("Created", string.Empty, DateValue(row, "whenCreated"));
        Add("Last modified", string.Empty, DateValue(row, "whenChanged"));
        Add("Account expires", string.Empty, AccountExpiry(row));
        Add("Last sign-in", string.Empty, FileTime(row, "lastLogonTimestamp"));
        Add("Last bad password attempt", string.Empty, FileTime(row, "lastBadPasswordTime"));
        Add("Manager", string.Empty, ManagerName(First(row, "manager", string.Empty)));
        Add("Allowed logon computers", string.Empty, Multi(row, "logonWorkstations", "All computers"));
        Add("Home drive", "homeDrive");
        Add("Home directory", "homeDirectory");
        Add("Logon script", "scriptPath");

        var groups = Multi(row, "memberOf").Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Select(DnName).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        values["Direct groups"] = groups.Count == 0 ? "—" : string.Join(Environment.NewLine, groups);
        values["DirectGroupsRaw"] = string.Join("|", groups);
        Add("Employment type", "employeeType");

        var dn = First(row, "distinguishedName", string.Empty);
        if (dn.Length > 0)
        {
            var managed = Search($"(&(objectCategory=computer)(managedBy={Escape(dn)}))", ["name"], 200)
                .Select(x => First(x, "name", string.Empty)).Where(x => x.Length > 0).OrderBy(x => x).ToList();
            values["Managed computers"] = managed.Count == 0 ? "—" : string.Join(Environment.NewLine, managed);
        }

        // Domain-specific fields from the existing helper are preserved where their
        // source is a user attribute or direct group membership.
        var groupDns = Multi(row, "memberOf").Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        values["Distribution lists"] = JoinDnMatches(groupDns, "^CN=DL");
        values["Office 365 groups"] = JoinDnMatches(groupDns, "365");
        values["MFA"] = YesNoAny(groupDns, "^CN=MFA,");
        values["VPN"] = YesNoAny(groupDns, "^CN=Sesoin_Pgm_RAS_NC,");
        values["External VPN"] = YesNoAny(groupDns, "^CN=SesoIn_Pgm_RAS_NC_ext,");
        values["Mobile Sync"] = YesNoAny(groupDns, "^CN=Mobile EAS Users,");
        values["Mobile WLAN"] = YesNoAny(groupDns, "^CN=WLAN_Access_Mobile,");
        values["VW Access"] = YesNoAny(groupDns, "^CN=EntNe_Netmgmt_VWAccess,");
        values["Proxy Deny"] = YesNoAny(groupDns, @"^CN=(ProxyDeny\w{1,2}|\w{1,6}ProxyDeny),");
        values["Migrated to Office 365"] = First(row, "targetAddress", string.Empty).EndsWith("mail.onmicrosoft.com", StringComparison.OrdinalIgnoreCase) ? "Yes" : "No";
        values["Skype access"] = YesNoAny(groupDns, "^CN=Lync Group Chat Members,");
        values["Primus access"] = YesNoAny(groupDns, "^CN=Primus_PRD_UserAccess,");
        values["Primus desktop"] = YesNoAny(groupDns, "^CN=PrimusUsr_App_Desktop,");
        values["Filedrop"] = YesNoAny(groupDns, "^CN=Sesoin_Sesoco0939_repliweb,");
        values["Perforce"] = YesNoAny(groupDns, "^CN=Perforce_users,");
        values["Matris"] = JoinDnMatches(groupDns, "Matris");
        values["Catia"] = JoinDnMatches(groupDns, "Catia");
        values["3DExperience"] = JoinDnMatches(groupDns, "3DEXP");
        values["TESTiT"] = JoinDnMatches(groupDns, "TESTiT");
        values["OAS"] = JoinDnMatches(groupDns, "OAS");
        values["Maximo"] = JoinDnMatches(groupDns, "Maximo");
        values["REFLEX"] = JoinDnMatches(groupDns, "^CN=SGI");
        values["SAIL"] = JoinDnMatches(groupDns, "^CN=NE_ORG_SAIL");
        values["SAIL2"] = JoinDnMatches(groupDns, "^CN=SAIL_");
        var mappings = First(row, "msExchExtensionAttribute20", string.Empty).Split(';');
        values["Global User"] = MappingAt(mappings, 0);
        values["Global Admin"] = MappingAt(mappings, 1);
        values["XDS User"] = MappingAt(mappings, 2);
        values["XDS Admin"] = MappingAt(mappings, 3);
        values["VW"] = MappingAt(mappings, 4);
        values["Mobile for dial-in"] = First(row, "extensionAttribute14", "—");
        var vdi = Multi(row, "managedObjects").Split(Environment.NewLine)
            .Where(s => s.StartsWith("CN=VD", StringComparison.OrdinalIgnoreCase)).Select(DnName).ToList();
        values["VDI objects"] = vdi.Count == 0 ? "No VDI registered" : string.Join(Environment.NewLine, vdi);
        values["Home drive / script note"] = "If no home drive, this may be an older account. If there is no logon script, a GPO may provide it; otherwise contact Access Management.";

        var mailboxes = new List<string>();
        foreach (var mailboxGroup in groupDns.Where(x => x.StartsWith("CN=EntEx_Mail_", StringComparison.OrdinalIgnoreCase)))
        {
            var account = DnName(mailboxGroup)["EntEx_Mail_".Length..];
            var mailboxUser = FindOne($"(&(objectCategory=person)(objectClass=user)(sAMAccountName={Escape(account)}))", ["mail"]);
            mailboxes.Add($"{account} - {FirstOrDefault(mailboxUser, "mail", string.Empty)}".TrimEnd(' ', '-'));
        }

        values["Group mailbox access"] = mailboxes.Count == 0 ? "No group mailbox access found" : string.Join(Environment.NewLine, mailboxes);

        var claAccount = First(row, "sAMAccountName", string.Empty);
        var claUser = claAccount.Length == 0 ? null : FindOne($"(&(objectCategory=person)(objectClass=user)(sAMAccountName=CLA{Escape(claAccount)}))", ["distinguishedName"]);
        if (claUser is not null)
        {
            var claDn = First(claUser, "distinguishedName", string.Empty);
            var claGroups = Search($"(&(objectCategory=group)(member={Escape(claDn)})(sAMAccountName=CLA_*))", ["sAMAccountName"], 200)
                .Select(x => First(x, "sAMAccountName", string.Empty).Replace("CLA_", string.Empty, StringComparison.OrdinalIgnoreCase))
                .Where(x => x.Length > 0).OrderBy(x => x).ToList();
            values["CLA-related nodes"] = claGroups.Count == 0 ? "No CLA nodes found" : string.Join(Environment.NewLine, claGroups);
        }
        else values["CLA-related nodes"] = "No CLA user was found";
        return values;
    }

    public Dictionary<string, string> GetComputer(string distinguishedName)
    {
        var row = FindOne(
            $"(&(objectCategory=computer)(distinguishedName={Escape(distinguishedName)}))",
            ["name", "sAMAccountName", "dNSHostName", "description", "operatingSystem", "operatingSystemVersion",
                "managedBy", "userAccountControl", "lastLogonTimestamp", "whenCreated", "whenChanged", "memberOf", "distinguishedName"])
            ?? throw new InvalidOperationException("The selected computer was not found in Active Directory.");
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Computer name"] = First(row, "name", "—"), ["Account"] = First(row, "sAMAccountName", "—"),
            ["DNS name"] = First(row, "dNSHostName", "—"), ["Description"] = First(row, "description", "—"),
            ["Operating system"] = First(row, "operatingSystem", "—"),
            ["OS version"] = First(row, "operatingSystemVersion", "—"),
            ["Enabled"] = IsEnabled(row) ? "Yes" : "No", ["Managed by"] = ManagerName(First(row, "managedBy", string.Empty)),
            ["Last sign-in"] = FileTime(row, "lastLogonTimestamp"), ["Created"] = DateValue(row, "whenCreated"),
            ["Modified"] = DateValue(row, "whenChanged"),
            ["Direct groups"] = string.Join(Environment.NewLine, Multi(row, "memberOf").Split(
                Environment.NewLine,
                StringSplitOptions.RemoveEmptyEntries).Select(DnName).OrderBy(x => x)),
        };
        return result;
    }

    public List<DirectoryChoice> SearchGroups(string text, int skip = 0, int take = SearchPageSize)
    {
        var q = Escape(text.Trim());
        return Search(
            $"(&(objectCategory=group)(|(name=*{q}*)(sAMAccountName=*{q}*)(displayName=*{q}*)))",
            ["name", "sAMAccountName", "displayName", "description", "distinguishedName"], MaxSearchResults)
            .Skip(skip).Take(take)
            .Select(x => new DirectoryChoice(
                First(x, "displayName", First(x, "name", "Unknown")),
                First(x, "sAMAccountName", string.Empty), First(x, "description", string.Empty), First(x, "distinguishedName", string.Empty)))
            .ToList();
    }

    public List<DirectoryChoice> GetGroupMembers(string groupDn)
    {
        var result = new List<DirectoryChoice>();
        using var entry = CreateEntry(_root);
        using var searcher = new DirectorySearcher(entry)
        {
            Filter = $"(&(objectCategory=group)(distinguishedName={Escape(groupDn)}))",
            SearchScope = SearchScope.Subtree,
            PageSize = 1000,
            PropertiesToLoad = { "name", "member;range=0-1499", "distinguishedName" },
        };
        var group = searcher.FindOne() ?? throw new InvalidOperationException("The group could not be read.");
        var start = 0;
        while (true)
        {
            var rangeName = $"member;range={start}-{start + 1499}";
            using var rangedSearch = new DirectorySearcher(entry)
            {
                Filter = $"(distinguishedName={Escape(groupDn)})",
                SearchScope = SearchScope.Subtree,
                PropertiesToLoad = { rangeName },
            };
            var ranged = rangedSearch.FindOne();
            if (ranged is null)
            {
                break;
            }

            var returnedName = ranged.Properties.PropertyNames.Cast<string>()
                .FirstOrDefault(s => s.StartsWith("member;range=", StringComparison.OrdinalIgnoreCase));
            if (returnedName is null)
            {
                break;
            }

            var members = ranged.Properties[returnedName].Cast<object>().Select(x => x.ToString() ?? string.Empty).ToList();
            foreach (var memberDn in members)
            {
                var row = FindOne($"(distinguishedName={Escape(memberDn)})", ["name", "sAMAccountName", "objectClass"]);
                if (row is null)
                {
                    continue;
                }

                var classes = Multi(row, "objectClass");
                var type = classes.Contains("computer", StringComparison.OrdinalIgnoreCase) ? "Computer" :
                    classes.Contains("group", StringComparison.OrdinalIgnoreCase) ? "Group" : "User";
                result.Add(new DirectoryChoice(
                    First(row, "name", DnName(memberDn)),
                    First(row, "sAMAccountName", string.Empty), type, memberDn));
            }

            if (returnedName.EndsWith("-*", StringComparison.Ordinal))
            {
                break;
            }

            start += 1500;
        }

        return result.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ---- Enterprise safety constants --------------------------------------

    /// <summary>Maximum number of directory results returned per search.</summary>
    private const int MaxSearchResults = 200;

    /// <summary>Maximum time allowed for a single LDAP query.</summary>
    private static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(30);

    private List<SearchResult> Search(string filter, string[] properties, int limit, CancellationToken ct = default)
    {
        // Never return more than the safety cap, even if the caller asks for more.
        var effectiveLimit = Math.Min(limit, MaxSearchResults);
        using var root = CreateEntry(_root);
        using var searcher = new DirectorySearcher(root)
        {
            Filter = filter,
            SearchScope = SearchScope.Subtree,
            SizeLimit = effectiveLimit,
            PageSize = 500,
            ClientTimeout = SearchTimeout,
            ServerTimeLimit = SearchTimeout,
        };
        foreach (var property in properties)
        {
            searcher.PropertiesToLoad.Add(property);
        }

        ct.ThrowIfCancellationRequested();
        using var results = searcher.FindAll();
        return results.Cast<SearchResult>().ToList();
    }

    private SearchResult? FindOne(string filter, string[] properties, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        using var root = CreateEntry(_root);
        using var searcher = new DirectorySearcher(root)
        {
            Filter = filter,
            SearchScope = SearchScope.Subtree,
            SizeLimit = 1,
            ClientTimeout = SearchTimeout,
            ServerTimeLimit = SearchTimeout,
        };
        foreach (var property in properties)
        {
            searcher.PropertiesToLoad.Add(property);
        }

        return searcher.FindOne();
    }

    internal string ManagerName(string dn)
    {
        if (string.IsNullOrWhiteSpace(dn))
        {
            return "No manager registered";
        }

        var row = FindOne($"(distinguishedName={Escape(dn)})", ["sAMAccountName", "displayName"]);
        return row is null ? DnName(dn) : $"{First(row, "sAMAccountName", string.Empty)} - {First(row, "displayName", DnName(dn))}";
    }

    internal static string JoinDnMatches(IEnumerable<string> dns, string pattern) =>
        string.Join(Environment.NewLine, dns.Where(x => System.Text.RegularExpressions.Regex.IsMatch(x, pattern,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .Select(DnName).OrderBy(x => x, StringComparer.OrdinalIgnoreCase));

    internal static string YesNoAny(IEnumerable<string> dns, string pattern) => dns.Any(x =>
        System.Text.RegularExpressions.Regex.IsMatch(x, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase)) ? "Yes" : "No";

    internal static string MappingAt(string[] values, int index) => index < values.Length && !string.IsNullOrWhiteSpace(values[index]) ? values[index] : "—";

    internal static string Escape(string value) => value.Replace("\\", "\\5c").Replace("*", "\\2a")
        .Replace("(", "\\28").Replace(")", "\\29").Replace("\0", "\\00");

    internal static string First(SearchResult row, string property, string fallback = "—")
    {
        if (property.Length == 0 || !row.Properties.Contains(property) || row.Properties[property].Count == 0)
        {
            return fallback;
        }

        return Convert.ToString(row.Properties[property][0], CultureInfo.InvariantCulture) ?? fallback;
    }

    internal static string FirstOrDefault(SearchResult? row, string property, string fallback = "—") =>
        row is null ? fallback : First(row, property, fallback);

    internal static string Multi(SearchResult row, string property, string? fallback = null)
    {
        if (!row.Properties.Contains(property) || row.Properties[property].Count == 0)
        {
            return fallback ?? string.Empty;
        }

        return string.Join(Environment.NewLine, row.Properties[property].Cast<object>()
            .Select(x => Convert.ToString(x, CultureInfo.InvariantCulture) ?? string.Empty));
    }

    internal static bool HasFlag(SearchResult row, int flag) =>
        int.TryParse(First(row, "userAccountControl", "0"), out var flags) && (flags & flag) != 0;

    internal static bool IsEnabled(SearchResult row) => CheckEnabled(int.TryParse(First(row, "userAccountControl", "0"), out var flags) ? flags : 0);

    internal static bool IsLocked(SearchResult row) => HasComputedFlag(row, 0x10);

    internal static bool HasComputedFlag(SearchResult row, int flag) =>
        int.TryParse(First(row, "msDS-User-Account-Control-Computed", "0"), out var flags) && (flags & flag) != 0;

    internal static string FileTime(SearchResult row, string property)
    {
        var value = First(row, property, "0");
        return FormatFileTime(value);
    }

    internal static string PasswordExpiry(SearchResult row)
    {
        return FormatPasswordExpiry(
            HasFlag(row, 0x10000),
            HasComputedFlag(row, 0x800000),
            First(row, "msDS-UserPasswordExpiryTimeComputed", "0"));
    }

    internal static string AccountExpiry(SearchResult row)
    {
        return FormatAccountExpiry(First(row, "accountExpires", "0"));
    }

    internal static string DateValue(SearchResult row, string property)
    {
        var value = First(row, property, string.Empty);
        return FormatDateValue(value);
    }

    internal static string DnName(string dn)
    {
        var first = dn.Split(',').FirstOrDefault() ?? dn;
        var equal = first.IndexOf('=');
        return equal >= 0 ? first[(equal + 1)..] : first;
    }

    // ---- Pure, testable helpers -------------------------------------------

    internal static string FormatFileTime(string value)
    {
        if (!long.TryParse(value, out var filetime) || filetime <= 0 || filetime == long.MaxValue)
        {
            return "—";
        }

        try { return DateTime.FromFileTimeUtc(filetime).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); }
        catch (ArgumentOutOfRangeException) { return "—"; }
    }

    internal static string FormatPasswordExpiry(bool neverExpires, bool computedExpired, string computedValue)
    {
        if (neverExpires)
        {
            return "Never expires";
        }

        if (computedExpired)
        {
            return "Expired";
        }

        if (!long.TryParse(computedValue, out var filetime) || filetime <= 0 || filetime == long.MaxValue)
        {
            return "Not available";
        }

        try { return DateTime.FromFileTimeUtc(filetime).ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        catch (ArgumentOutOfRangeException) { return "Not available"; }
    }

    internal static string FormatAccountExpiry(string value)
    {
        if (!long.TryParse(value, out var filetime) || filetime <= 0 || filetime == long.MaxValue)
        {
            return "No expiry date";
        }

        try { return DateTime.FromFileTimeUtc(filetime).ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        catch (ArgumentOutOfRangeException) { return "No expiry date"; }
    }

    internal static string FormatDateValue(string value)
    {
        return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var date)
            ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "—";
    }

    internal static bool CheckEnabled(int userAccountControl) => (userAccountControl & 0x2) == 0;

    // ---- Account write actions --------------------------------------------

    /// <summary>
    /// Applies the ACCOUNTDISABLE flag (0x2) to a userAccountControl value.
    /// Pure function — no directory access.
    /// </summary>
    internal static int ApplyAccountEnabledFlag(int userAccountControl, bool enable)
    {
        if (enable)
        {
            return userAccountControl & ~0x2; // clear ACCOUNTDISABLE -> enabled
        }

        return userAccountControl | 0x2;      // set ACCOUNTDISABLE -> disabled
    }

    /// <summary>
    /// Enables or disables an Active Directory account by setting/clearing the
    /// ACCOUNTDISABLE flag (0x2) on userAccountControl.
    /// </summary>
    internal void SetAccountEnabled(string distinguishedName, bool enable)
    {
        using var entry = CreateEntry($"{_root}/{distinguishedName}");
        var uacValue = FirstProperty(entry, "userAccountControl", "512");
        if (!int.TryParse(uacValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var uac))
        {
            uac = 512; // normal enabled account default
        }

        uac = ApplyAccountEnabledFlag(uac, enable);
        entry.Properties["userAccountControl"].Value = uac;
        entry.CommitChanges();
    }

    /// <summary>
    /// Unlocks an Active Directory account by setting lockoutTime to 0.
    /// </summary>
    internal void UnlockAccount(string distinguishedName)
    {
        using var entry = CreateEntry($"{_root}/{distinguishedName}");
        entry.Properties["lockoutTime"].Value = 0;
        entry.CommitChanges();
    }

    private static string FirstProperty(DirectoryEntry entry, string property, string fallback)
    {
        if (!entry.Properties.Contains(property) || entry.Properties[property].Value is null)
        {
            return fallback;
        }

        return Convert.ToString(entry.Properties[property].Value, CultureInfo.InvariantCulture) ?? fallback;
    }

    // ---- Group write actions ------------------------------------------------

    /// <summary>
    /// Adds a member to an Active Directory group by appending the member's DN
    /// to the group's member attribute.
    /// </summary>
    internal void AddGroupMember(string groupDistinguishedName, string memberDistinguishedName)
    {
        using var entry = CreateEntry($"{_root}/{groupDistinguishedName}");
        var members = entry.Properties["member"];
        if (members.Value is not null && members.Value is System.Collections.IEnumerable enumerable)
        {
            foreach (var existing in enumerable)
            {
                if (Convert.ToString(existing, CultureInfo.InvariantCulture) == memberDistinguishedName)
                {
                    return; // already a member
                }
            }
        }

        members.Add(memberDistinguishedName);
        entry.CommitChanges();
    }

    /// <summary>
    /// Removes a member from an Active Directory group by removing the member's DN
    /// from the group's member attribute.
    /// </summary>
    internal void RemoveGroupMember(string groupDistinguishedName, string memberDistinguishedName)
    {
        using var entry = CreateEntry($"{_root}/{groupDistinguishedName}");
        var members = entry.Properties["member"];
        var toRemove = new List<string>();
        if (members.Value is not null && members.Value is System.Collections.IEnumerable enumerable)
        {
            foreach (var existing in enumerable)
            {
                var dn = Convert.ToString(existing, CultureInfo.InvariantCulture);
                if (dn == memberDistinguishedName)
                {
                    toRemove.Add(dn);
                }
            }
        }

        foreach (var dn in toRemove)
        {
            members.Remove(dn);
        }

        entry.CommitChanges();
    }
}

# CS Little Helper — Project Documentation

## Management summary

**Tool owner:** Musa Bushi. The owner is included in the executable's Windows version information and assembly metadata.

CS Little Helper C# is a modernized, separate implementation of the existing PowerShell-based directory lookup utility. It provides a refreshed Windows interface and a Visual Studio/C# codebase for looking up Scania directory information. The existing PowerShell application remains unchanged.

Project repository: <https://gitlab.scania.com/MBU4QP/CSlittlehelperV2>

The C# version has been published successfully as a self-contained Windows x64 executable. This confirms that the project builds and packages; it does not by itself confirm full functional parity, security approval, code signing, or approval for broad distribution.

## Goals and expected benefits

- Make common support lookups easier to navigate with a clearer layout and dedicated sections.
- Search for users, computers, and groups from one place.
- Compare selected user accounts and copy a concise support overview.
- Provide a C#/.NET project that can be maintained and built in Visual Studio.

These are expected usability and maintenance benefits. No measured time savings or production impact has been established yet.

## Implemented scope

- User lookup by user ID, name, or email, with profile and account information.
- Computer lookup by computer name, account name, DNS name, or description.
- Group search with direct-member listing, filtering, and copy actions.
- Comparison of selected account properties and direct group memberships.
- An account alert summary for disabled or locked accounts, expired passwords, passwords expiring within 14 days, accounts expiring within 30 days, and passwords configured to never expire. The last item is presented as a setting to review, not as a confirmed policy violation.
- Computer status alerts for disabled computer accounts, a missing last-sign-in timestamp, or a last recorded sign-in older than 90 days. Older timestamps are presented as a prompt to check the computer, not proof that it is unused.
- A Client Center for Configuration Manager-managed computers. It displays the `CcmExec` service state and start mode, ConfigMgr client version, assigned site, automatic site-assignment setting, and query/access errors. With an explicit confirmation, it can request or evaluate machine and user policy, trigger hardware inventory and DDR, start a software update scan or assignment evaluation, evaluate application deployments, and run computer-policy GPUpdate.
- A read-only Client Center health and log view: pending reboot state, `CcmExec` process uptime, inventory and discovery cycle history, client cache size, system drive space, and a tail of any log file in the target's `CCM\Logs` folder. The log view supports an errors-and-warnings filter, copy, and save.
- A **Collect case file** action for a selected computer. It writes one timestamped text file containing the directory record, Configuration Manager client status, health details, excerpts of error and warning lines from a fixed set of client logs, and the installed software list, together with a companion CSV of the software entries.
- GLOBAL and XDS directory selection, including XDS domain-controller selection.
- A refreshed WinForms interface with a Scania-blue icon navigation rail, a command bar, rounded information cards, a status bar, and toast notifications. Layout uses layout panels rather than fixed coordinates, and the application is per-monitor DPI aware.
- Keyboard shortcuts: **Ctrl+K** focuses the search field; **F5** refreshes the active view.
- An Installed software page that reads device-wide 32-bit and 64-bit uninstall entries from the target's Windows registry over the configured WinRM connection. It displays name, version, publisher, install date, and architecture, with filtering and sortable columns.
- A **Client tools** group of read-only pages for a selected ConfigMgr-managed computer, built on the same WinRM/PowerShell connection:
  - **Event logs:** list and read System and Application logs with level, time, source, and message, and export the current view to CSV.
  - **Network diagnostics:** ping, DNS lookup, trace route, and common or custom TCP port tests against the target.
  - **File browser:** browse fixed drives and folders on the target and view file and folder details.
  - **Scheduled tasks:** list scheduled tasks, including ConfigMgr tasks, with state, last run, next run, and last result.
  - **Process manager:** list processes with CPU and memory, filter by name, and terminate a selected process after an explicit confirmation.
  - **Certificates:** inspect local machine stores, list expiring certificates, show SMS/ConfigMgr certificates, and export a selected public certificate to the desktop.
  - **Update compliance:** list installed, missing, and non-compliant updates, deployment status, and scan history.
  - **Driver inventory:** list signed drivers and devices, highlight unsigned drivers, and show devices with configuration-manager error codes.
  - **Content distribution:** show distribution-point content, client package distribution state, content library usage, and verify a package hash.
- A **Report Generator** page that renders the currently loaded directory record as an HTML, CSV, or JSON report, with save-to-file and copy-to-clipboard actions.
- A copy-support-overview action for support workflows.

## Technical design

- **Installed software:** Installed software is read directly from the target's machine-wide uninstall registry keys in a read-only remote PowerShell session. It does not trigger a Configuration Manager inventory cycle and does not query Win32_Product, which can initiate Windows Installer consistency checks. Per-user installs and portable applications may not be included.
- **Client tools:** The Event Log, Network Diagnostics, File Browser, Scheduled Tasks, Process Manager, Certificate, Update Compliance, Driver Inventory, and Content Distribution pages each use a small service class that runs read-only queries in a remote PowerShell session over WinRM. Each service reuses the selected computer and connection settings, and cached services are dropped when the selected computer or connection changes. Process termination is the only state-changing action in this group; it requires a confirmation dialog. Certificate export writes only the selected public certificate to the local desktop. Report generation happens locally and does not contact the target.
- **Language and UI:** C# with Windows Forms.
- **Target framework:** .NET 10 for Windows (`net10.0-windows`).
- **Directory access:** LDAP queries through `System.DirectoryServices`, using the current Windows user's domain credentials.
- **Configuration Manager access:** The Client Center uses the Microsoft Management Infrastructure API to read the WMI provider under `root\ccm` and the `CcmExec` service under `root\cimv2` through WinRM/WSMan. ConfigMgr actions and computer-policy GPUpdate run in a remote Windows PowerShell session over WinRM. Port 5985 is the default, with optional HTTPS. The user can supply an approved personal `DOMAIN\username` admin credential with target permissions (Scania's `CDA_GlobalClients_Admin` access) or use the current Windows account. Passwords are not persisted to disk.
- **Operations:** Directory lookups remain read-only. Client Center actions invoke ConfigMgr client cycles after a confirmation prompt. GPUpdate targets computer policy only and does not request an automatic restart. The application does not implement account/group/computer changes, policy reset, client repair/reinstallation, cache deletion, or site-assignment changes.
- **Client health and logs:** Health details are read through the same WinRM session using read-only WMI/CIM queries (`CCM_ClientUtilities.DetermineIfRebootPending`, `Win32_Process`, `InventoryActionStatus`, `Win32_LogicalDisk`) plus a size check of the client cache folder. Each item is best-effort, so one failing check is shown as unavailable rather than hiding the rest. The log viewer lists `.log` files in the target's `CCM\Logs` folder, validates the selected file name, reads only the requested tail, and reformats the client's log markup. Log content is displayed locally and is copied or saved only on request; it is not transmitted anywhere else.
- **Case file:** The case file composes data the application already collects. It adds no new remote access or query type; the only addition is a single read of error and warning lines from a fixed list of well-known client logs. The file is written only to the location the user chooses, and the software CSV is written beside it. Failures of individual sections are recorded in a notes section instead of aborting the file.
- **Account alerts:** The interface derives alerts from the account status and expiry values returned by Active Directory. It does not change accounts or recommend a specific remediation.
- **Computer alerts:** The interface checks the computer account's enabled state and the `lastLogonTimestamp` value returned by Active Directory. A missing or old timestamp can reflect how directory data is maintained, so the alert is informational and must be confirmed before taking action.
- **Main components:** `MainForm.cs` contains the main user interface and navigation, `DirectoryService.cs` handles directory queries, `GroupLookupForm.cs` contains group lookup UI, and `Program.cs` starts the application. Each client tool pairs a page class (for example `EventLogPage.cs`) with a service class (`EventLogService.cs`) that owns its remote PowerShell session.

The application still depends on Scania network/DNS connectivity, directory-controller availability, and the signed-in user's existing directory permissions. The Client Center additionally requires a ConfigMgr client on the target, an enabled WinRM listener reachable on the configured port, and approved WMI namespace/provider permissions for the selected account. Packaging the .NET runtime does not grant additional access. For devices managed only through Intune/Azure, a separate supported integration will be needed.

## Build and publish

Open `CSLittleHelper.csproj` in Visual Studio with the .NET desktop development workload and .NET 10 SDK installed. To create a self-contained single-file Windows x64 publish from PowerShell in the project folder, run:

```powershell
dotnet publish .\CSLittleHelper.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

The publish output is normally under `bin\Release\net10.0-windows\win-x64\publish`. The executable is architecture-specific to Windows x64. The `.pdb` file, if present, is for debugging and is not required to run the app.

## Validation and release status

- **Build/publish:** Completed successfully for Windows x64.
- **Directory behavior:** Validate important fields and results against the currently approved PowerShell version in both GLOBAL and XDS before relying on this version for support decisions.
- **Client Center behavior:** Validate read-only queries and each client action against a Scania-approved ConfigMgr test computer. WinRM listener, port, namespace permissions, and client availability vary by environment; no remote computer was queried as part of implementing this feature.
- **Client health and log view:** The health queries and log reader were validated against a local ConfigMgr client, including the log markup parser and file-name validation. Remote behavior over WinRM, and the cache-size row without local administrator rights, still need confirmation on an approved test computer.
- **Installed software:** Validate the returned machine-wide entries against an approved test computer. WinRM permissions are required; per-user installations and portable applications may not appear.
- **Client tools:** The Event Log, Network Diagnostics, File Browser, Scheduled Tasks, Process Manager, Certificate, Update Compliance, Driver Inventory, and Content Distribution pages compile cleanly, but their queries have not yet been validated against an approved remote ConfigMgr client. Validate each page on a test computer with the required WinRM and WMI permissions, and confirm that process termination and certificate export follow local change-control rules.
- **Feature parity:** This C# version is a migration baseline; domain-specific report rules from the PowerShell implementation may not all be reproduced.
- **Release controls:** Have the appropriate Scania application/security owners review LDAP access, data handling, executable signing, and the distribution method before broad colleague use. This project documentation does not claim Scania approval.

## Suggested next steps

1. Review and validate the C# results with authorized test accounts and computers.
2. Record any field differences or missing PowerShell-specific rules and resolve them.
3. Complete the required internal security/application review and code-signing process.
4. Publish the reviewed source and approved executable through the agreed Scania distribution channel.

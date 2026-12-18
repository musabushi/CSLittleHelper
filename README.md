# CS Little Helper — C# / Visual Studio migration

See [PROJECT_DOCUMENTATION.md](PROJECT_DOCUMENTATION.md) for the management summary, scope, technical design, deployment notes, and remaining validation items.

This is a separate C# Windows Forms project. The existing PowerShell project is unchanged.

Project repository: <https://gitlab.scania.com/MBU4QP/CSlittlehelperV2>

## Open in Visual Studio

1. Install Visual Studio 2026 (version 18.0 or newer) with the **.NET desktop development** workload and the .NET 10 SDK.
2. Open `CSLittleHelper.csproj` in Visual Studio.
3. Press **F5** to run, or use **Build > Build Solution**.

The program uses the current Windows user's domain credentials to make read-only LDAP queries. It needs a Scania-connected computer, access to the selected directory, and DNS/network access to the domain controllers. It does not need PowerShell, SAPIEN, or the RSAT Active Directory PowerShell module.

## Included in this C# port

- Refreshed Windows Forms interface with a Scania-blue navigation rail and app bar, a command bar with search and actions, rounded cards, per-monitor DPI scaling, a status bar, and toast notifications for background results
- Keyboard shortcuts: **Ctrl+K** jumps to the search field and **F5** refreshes the current view
- User lookup by ID, name, or email; account overview and direct groups
- Computer lookup by name, account, DNS name, or description
- Group search, direct member listing, filtering, and copy actions
- Comparison of common account properties and direct group memberships
- Visible account alerts for disabled or locked accounts, expired or soon-to-expire passwords/accounts, and passwords configured to never expire
- Computer status alerts for disabled computer accounts, missing last-sign-in timestamps, or a last recorded sign-in older than 90 days
- A Client Center page for the Configuration Manager service state, client version, assigned site, and automatic site-assignment setting
- A read-only client health and log view in Client Center: pending reboot state, CcmExec process uptime, inventory and discovery cycle history, client cache size, system drive space, and a tail of any file in the target's `CCM\Logs` folder with an errors-and-warnings filter, copy, and save
- A **Collect case file** action that writes a timestamped text summary for a computer (directory data, client status, health, log excerpts with errors and warnings, installed software) plus a companion software CSV, so the result can be attached to a support case
- An Installed software page that reads machine-wide installed application entries from the target's registry, with filtering and sortable columns
- A **Client tools** group of read-only pages: event logs with CSV export, network diagnostics (ping, DNS, trace route, port tests), remote file browsing, scheduled tasks, a process list with confirmed process termination, certificate store inspection with public-certificate export, update compliance, driver and device inventory, and content distribution status with package hash verification
- A **Software distribution** page with the client's applications, program deployments and execution history, and confirmed install, uninstall, repair and content-download actions that are written to the audit log
- A **Case file bundle** page that collects device snapshot, client info, client health, installed software, software distribution, client settings, compliance/state and key client logs into a single timestamped zip for a ServiceNow ticket, with per-section results and an open-folder action
- A **WinRM readiness** page that runs a read-only preflight against the selected computer - DNS, ICMP, WinRM/RPC/SMB/RDP ports, a PowerShell session (identity, local admin rights, clock skew), CIM/WMI namespaces (`root\cimv2`, `root\ccm`), the WinRM and CcmExec services and remote UAC token filtering - and shows per-check pass, warning or blocker rows with a fix hint, localized access-denied diagnosis, a copyable report and an AI-ready brief
- A **Policy & collections** page with the client's policy agent settings (authority, download method, polling, policy expiry) and the policy assignments that reached the client - applications, software updates and compliance baselines with their targeted items, start and deadline - with a filter, grouped text report and per-row copy
- A **Log brief** page that scans the tails of the key Configuration Manager client logs in one read-only pass, collapses repeated errors and warnings into one row each with a count and latest timestamp, filters them, and copies a ticket report or an AI-ready troubleshooting brief
- A **PowerShell Runner** with an editable script area, a per-user script library, open/export for `.ps1` files, stop and timeout controls, and a full-script confirmation before execution by default
- A **Report Generator** page that renders the loaded directory record as an HTML, CSV, or JSON report and can save or copy it
- Confirmed remote client actions for machine and user policy, hardware inventory, DDR, software update scan/evaluation, application deployment evaluation, and computer-policy GPUpdate
- A **Bulk actions** page that searches users or computers, lets you tick many targets, and runs one confirmed action across all of them (unlock/enable/disable accounts, or client cycles and ping for computers) with a per-target result column and an audit entry per attempt
- Light and dark themes with a sidebar toggle; the choice is saved per Windows user under `%LOCALAPPDATA%\CSLittleHelper\settings.json`
- GLOBAL and XDS directory selection, with XDS controller discovery

The Client Center reads status using the Microsoft Management Infrastructure API and invokes ConfigMgr WMI actions in a remote Windows PowerShell session over WinRM (port 5985 by default). Use **Connection…** to choose the current Windows account or enter a personal, approved `DOMAIN\username` admin account with the required target permissions (Scania's `CDA_GlobalClients_Admin` access). A supplied password stays in application memory only and is not saved in the project or to disk. The target must have the Configuration Manager client and an approved WinRM/PowerShell remoting configuration. Client actions prompt for confirmation and can cause the target to process policy, inventory, update scans, application deployments, or computer Group Policy. GPUpdate is limited to computer policy and does not request an automatic restart. The page does not repair or reinstall the client or change its site assignment. Intune-only devices without the Configuration Manager client need a separate integration.

The **PowerShell Runner** can edit scripts directly, open existing `.ps1` files, save scripts to the current Windows user's `%APPDATA%\CSLittleHelper\Scripts\scripts.json` library, and export scripts as `.ps1` files. Scripts run remotely on the selected computer under the configured WinRM identity. Review the complete script in the confirmation window before execution; the confirmation can be disabled per script. Treat scripts as privileged code and do not store passwords or tokens in them. The script library is user data and is not committed to this repository.

Selecting **Read client status** also collects read-only health details and loads the target's `CCM\Logs` folder. The log viewer shows the last lines of one selected log, can filter to errors and warnings, and can copy or save what is displayed. Log lines stay on the machine or in the saved file; nothing is uploaded. Reading the client cache size requires local administrator rights on the target, and the row reports access denied rather than a size when they are missing.

The **Log brief** page is built for pasting into an AI assistant. **Scan logs** reads the last 1,500 lines of the key `CCM\Logs` files (CcmExec, PolicyAgent, PolicyEvaluator, App*, CAS, ContentTransferManager, DataTransferService, UpdatesDeployment, WUAHandler, ScanAgent, StateMessage, Inventory*, dcmagent, CIAgent, ExecMgr, LocationServices, ClientIDManagerStartup and ccmsetup) in one remote PowerShell call, keeps only warnings and errors (by the log's embedded type, or error keywords for non-CCM formats), and collapses repeated messages into one row with a count and latest timestamp. Multi-line entries are joined so stack traces do not split rows. The grid shows severity, log, count, last seen, component and message; filter it, double-click a row to copy that issue, **Copy report** for a plain ticket summary, or **Copy AI brief** for a ready-to-paste prompt plus the brief. Scanning is read-only and nothing leaves the machine until you paste the copied text.

The PowerShell app has additional domain-specific report rules. Treat this as a migration baseline, not as confirmed one-for-one parity. Before colleagues use it, verify each important GLOBAL/XDS field against the approved PowerShell version and have Scania IT review the LDAP access, application signing, and distribution method.

The **Installed software** page uses the configured WinRM connection to read the target's 64-bit and 32-bit machine-wide uninstall registry entries. It is read-only and does not run a Configuration Manager inventory cycle or Win32_Product. Filter the list by name, version, or publisher, or click a column header to sort it. Per-user installations and portable applications may not be listed.

The **Client tools** pages use the same selected computer and WinRM connection. Except for terminating a process (which asks for confirmation), they read data only. They need target-side WinRM and WMI permissions, so some sections can be unavailable on locked-down clients. The Event Log CSV export and certificate export write files on the local computer; the Report Generator renders the loaded directory record locally.

The **Software distribution** page reads the applications and classic program deployments that policy delivered to the client, together with the client's software distribution execution history. Reading is read-only. The page can also start an application action on the target — install, uninstall, repair or download content — through the Configuration Manager client. Those actions change the target, so each one asks for confirmation, is limited to the actions the client reports as allowed, runs with immediate enforcement and normal priority without requesting a restart, and is written to `logs/audit.jsonl`. A required deployment can be enforced again by policy after the action, so check the deployment type before you use this on a user-facing machine.

The **Case file bundle** page gathers the selected sections from the active computer and saves them as one zip under `%LOCALAPPDATA%\CSLittleHelper\casefiles` (named `<computer>-casefile-<timestamp>.zip`). Choose which sections to include before creating the bundle. Client info and the summary are always included; the summary lists what was written and any sections that could not be read. Collection is read-only and best-effort: a failed provider or missing log adds a warning row instead of discarding the rest of the bundle. Policy secrets and credential-like collection variables are masked at the source. **Open folder** selects the new zip in Explorer and **Copy path** copies its full path for attaching to a ServiceNow ticket.

The **Policy & collections** page shows what policy reached the selected client. The top card describes the policy agent configuration (`CCM_PolicyAgent_Configuration`): management authority, download method and whether downloads are batched, user policy polling and internet policy, policy expiry and the actual-config refresh delay. The grid lists every policy assignment in the client's policy store (`root\ccm\Policy\Machine`): applications, software updates and compliance baselines, with the items each assignment targets, its start time and enforcement deadline. The site server owns the collection names and membership; the client receives the assignments those collections target at it, so the page reports the targeted items and count rather than a collection browser. Everything is read-only: filter the grid, double-click a row to copy that assignment, or **Copy report** to copy the agent settings and assignments grouped by kind for a ticket.

The **WinRM readiness** page answers "why does remote work fail on this computer?" before you start. **Run checks** runs a read-only preflight over the selected computer: DNS resolution, ICMP ping, the configured WinRM port (and the alternate WinRM port when the configured one is closed), RPC 135, SMB 445 and RDP 3389, a remote PowerShell session that reports the signed-in identity, whether it is a local administrator and the target's clock skew (over 5 minutes breaks Kerberos/Negotiate), CIM access to `root\cimv2` and `root\ccm`, the WinRM and CcmExec service states and the target's `LocalAccountTokenFilterPolicy` (remote UAC token filtering for local accounts). Each row is **READY**, **WARNING** (something degrades but does not block remote work, such as ICMP being blocked or a non-admin account) or **BLOCKER** (something stops remote work, such as a closed WinRM port or denied access), with the detail and a concrete fix hint. When CIM works but the PowerShell shell is rejected, the page diagnoses it as a shell-permission problem (Remote Management Users/Administrators, remote UAC, PowerShell endpoint) instead of a network problem; localized access-denied messages are recognized. **Copy report** copies the full text report for a ticket and **Copy AI brief** copies a ready-to-paste prompt plus the report for an AI assistant.

The **Bulk actions** page loads up to 200 matches per search. Targets are processed one at a time, a confirmation lists what will run before anything starts, and **Stop** finishes the current target and leaves the rest untouched. Each row shows its own result and every attempt is written to `logs/audit.jsonl` with the actor and machine name. Bulk account changes are high-impact: check the selection before confirming.

## Build a standalone EXE

The project creates a regular .NET Windows application, not a SAPIEN wrapper. To publish a self-contained x64 build from a Developer PowerShell terminal in this folder:

```powershell
dotnet publish .\CSLittleHelper.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

The output is under `bin\Release\net10.0-windows\win-x64\publish`. A self-contained EXE includes the .NET runtime, but it still needs Scania network access and any required corporate software approval/signing. The EXE should be signed with Scania's approved code-signing certificate before distribution.

## Deploy to GitLab

The GitLab project is <https://gitlab.scania.com/MBU4QP/CSlittlehelperV2>. This is a desktop application, so there is no web deployment: "deploy" means hosting the source in GitLab and publishing the built EXE as a release asset that colleagues can download.

### Push the source (one time)

GitLab does not accept your normal account password over HTTPS. Create a personal access token with the `write_repository` scope and use it as the password when Git prompts. The project remote is named `gitlab`:

```powershell
git remote add gitlab https://gitlab.scania.com/MBU4QP/CSlittlehelperV2.git
git push -u gitlab master
```

If `origin` already points at GitLab in your clone, push `origin` instead. To keep GitHub and GitLab in sync, push both remotes.

### Publish a release

Create a personal access token with the `api` scope, then run:

```powershell
$env:GITLAB_TOKEN = '<personal access token>'
.\build\publish-gitlab.ps1 -Version 1.0.0
```

The script publishes the self-contained `win-x64` EXE, writes `artifacts\CSLittleHelper-1.0.0-win-x64.zip`, creates the `v1.0.0` tag, and creates a GitLab release with the ZIP attached. Use `-SkipRelease` to build the ZIP without uploading it.

To sign during the release, set `CODESIGN_PFX_BASE64` (the PFX file encoded as base64) and `CODESIGN_PASSWORD` before running the script. The certificate is decoded to a temporary file, used for signing, and deleted afterwards.

### Optional CI pipeline

`.gitlab-ci.yml` builds, tests, and packages the application on a Windows runner with the .NET 10 SDK. It runs only when started manually from **Build > Pipelines > Run pipeline**, or when a version tag is pushed. Change the `windows` runner tag in the file to match your GitLab runner. The manual `release` job also needs a masked `GITLAB_TOKEN` CI/CD variable with the `api` scope.

A GitLab release is a download location, not a managed rollout. Distributing the application to colleagues still goes through the approved Scania channel (for example Software Center or Intune) after security review and code signing.

## Code Signing

The EXE must be code-signed before distribution, per Scania security policy. Code signing is integrated into the publish process via MSBuild and PowerShell.

### Prerequisites

- **Windows SDK** with `signtool.exe` (typically installed with Visual Studio)
- **Code-signing certificate** (PFX file) from Scania's approved certificate authority
- Certificate password

### Sign during publish

Pass signing properties to `dotnet publish`:

```powershell
dotnet publish .\CSLittleHelper.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:CodeSignEnabled=true `
  -p:CodeSignCertificatePath=".\cert\scania-codesign.pfx" `
  -p:CodeSignCertificatePassword="<certificate-password>"
```

The certificate password can also be provided via the `CODESIGN_PASSWORD` environment variable:

```powershell
$env:CODESIGN_PASSWORD = "<certificate-password>"
dotnet publish .\CSLittleHelper.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:CodeSignEnabled=true `
  -p:CodeSignCertificatePath=".\cert\scania-codesign.pfx"
```

### Sign manually

To sign an already-published EXE without republishing:

```powershell
.\build\sign-code.ps1 -ExePath .\bin\Release\net10.0-windows\win-x64\publish\CS Little Helper.exe `
  -PfxPath .\cert\scania-codesign.pfx
```

### Verify the signature

```powershell
# Using signtool
signtool.exe verify /pa /v "bin\Release\net10.0-windows\win-x64\publish\CS Little Helper.exe"

# Using PowerShell
Get-AuthenticodeSignature "bin\Release\net10.0-windows\win-x64\publish\CS Little Helper.exe"
```

### MSBuild Properties

| Property | Description | Default |
|----------|-------------|---------|
| `CodeSignEnabled` | Enable code signing during publish | `false` |
| `CodeSignCertificatePath` | Path to the PFX certificate file | *(required)* |
| `CodeSignCertificatePassword` | PFX password (or use `CODESIGN_PASSWORD` env var) | *(required)* |
| `CodeSignTimeStampServer` | RFC 3161 timestamp server | `http://timestamp.digicert.com` |
| `CodeSignDescription` | Description embedded in signature | `CS Little Helper - Scania IT Support Tool` |
| `CodeSignDescriptionUrl` | URL with more information | `https://gitlab.scania.com/MBU4QP/CSlittlehelperV2` |
| `SignToolPath` | Path to `signtool.exe` | Auto-detected from Windows SDK |

### Certificate Storage

Store the PFX certificate and password securely:
- **Never commit** the PFX file or password to Git
- Add `*.pfx` to `.gitignore`
- Use a secrets manager or Scania's approved certificate storage
- The password should be provided via environment variable (`CODESIGN_PASSWORD`) at build time

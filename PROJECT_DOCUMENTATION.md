# CS Little Helper — Project Documentation

## Management summary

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
- GLOBAL and XDS directory selection, including XDS domain-controller selection.
- A refreshed WinForms interface with section navigation, information cards, and a Scania icon.
- A copy-support-overview action for support workflows.

## Technical design

- **Language and UI:** C# with Windows Forms.
- **Target framework:** .NET 10 for Windows (`net10.0-windows`).
- **Directory access:** LDAP queries through `System.DirectoryServices`, using the current Windows user's domain credentials.
- **Operations:** The implementation reads directory attributes and memberships; it does not implement account, group, or computer write operations.
- **Main components:** `MainForm.cs` contains the main user interface, `DirectoryService.cs` handles directory queries, `GroupLookupForm.cs` contains group lookup UI, and `Program.cs` starts the application.

The application still depends on Scania network/DNS connectivity, directory-controller availability, and the signed-in user's existing directory permissions. Packaging the .NET runtime does not grant additional access.

## Build and publish

Open `CSLittleHelper.csproj` in Visual Studio with the .NET desktop development workload and .NET 10 SDK installed. To create a self-contained single-file Windows x64 publish from PowerShell in the project folder, run:

```powershell
dotnet publish .\CSLittleHelper.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

The publish output is normally under `bin\Release\net10.0-windows\win-x64\publish`. The executable is architecture-specific to Windows x64. The `.pdb` file, if present, is for debugging and is not required to run the app.

## Validation and release status

- **Build/publish:** Completed successfully for Windows x64.
- **Directory behavior:** Validate important fields and results against the currently approved PowerShell version in both GLOBAL and XDS before relying on this version for support decisions.
- **Feature parity:** This C# version is a migration baseline; domain-specific report rules from the PowerShell implementation may not all be reproduced.
- **Release controls:** Have the appropriate Scania application/security owners review LDAP access, data handling, executable signing, and the distribution method before broad colleague use. This project documentation does not claim Scania approval.

## Suggested next steps

1. Review and validate the C# results with authorized test accounts and computers.
2. Record any field differences or missing PowerShell-specific rules and resolve them.
3. Complete the required internal security/application review and code-signing process.
4. Publish the reviewed source and approved executable through the agreed Scania distribution channel.

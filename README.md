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

- Refreshed Windows Forms interface with a Scania-blue search header, left-side section navigation, account summary banner, two-column information cards, and Scania icon
- User lookup by ID, name, or email; account overview and direct groups
- Computer lookup by name, account, DNS name, or description
- Group search, direct member listing, filtering, and copy actions
- Comparison of common account properties and direct group memberships
- GLOBAL and XDS directory selection, with XDS controller discovery

The PowerShell app has additional domain-specific report rules. Treat this as a migration baseline, not as confirmed one-for-one parity. Before colleagues use it, verify each important GLOBAL/XDS field against the approved PowerShell version and have Scania IT review the LDAP access, application signing, and distribution method.

## Build a standalone EXE

The project creates a regular .NET Windows application, not a SAPIEN wrapper. To publish a self-contained x64 build from a Developer PowerShell terminal in this folder:

```powershell
dotnet publish .\CSLittleHelper.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The output is under `bin\Release\net10.0-windows\win-x64\publish`. A self-contained EXE includes the .NET runtime, but it still needs Scania network access and any required corporate software approval/signing. The EXE should be signed with Scania's approved code-signing certificate before distribution.

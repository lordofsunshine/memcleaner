# MemCleaner for Windows Vista

This build targets Windows Vista SP2 and uses WinForms with .NET Framework 3.5. Install .NET Framework 3.5 SP1 before installing the application. Use an Inno Setup release that still supports Windows Vista to compile the installer.

## Build

From the repository root run `dotnet build windows-vista/source/MemCleanerLegacy/MemCleanerLegacy.csproj -c Release`. The project compiles the shared sources in `shared/MemCleanerLegacy`. The installer script is `windows-vista/source/installer/legacy-vista.iss`.

## Platform behavior

Startup tasks are managed through the Task Scheduler COM API. Working sets, standby, modified pages and the system cache are available when the OS exposes the required APIs and permissions.

Settings, history and logs are stored under `%ProgramData%\MemCleaner\Users\<SID>`, with access restricted to Administrators and SYSTEM.

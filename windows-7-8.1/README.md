# MemCleaner for Windows 7 and Windows 8.1

This build targets Windows 7 SP1 and Windows 8.1 and uses WinForms with .NET Framework 3.5. Use an Inno Setup release compatible with Windows 7 or newer to compile the installer.

## Build

From the repository root run `dotnet build windows-7-8.1/source/MemCleanerLegacy/MemCleanerLegacy.csproj -c Release`. The project compiles the shared sources in `shared/MemCleanerLegacy`. The installer script is `windows-7-8.1/source/installer/legacy-win7.iss`.

## Platform behavior

Startup tasks are managed through the Task Scheduler COM API. Available cleanup operations are detected from the APIs exposed by the operating system.

Settings, history and logs are stored under `%ProgramData%\MemCleaner\Users\<SID>`, with access restricted to Administrators and SYSTEM.

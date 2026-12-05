# MemCleaner for Windows XP

This build targets Windows XP SP3 and uses WinForms with .NET Framework 3.5. Install .NET Framework 3.5 SP1 before installing the application. The XP installer is built with an Inno Setup release that still supports Windows XP.

## Build

From the repository root run `dotnet build windows-xp/source/MemCleanerLegacy/MemCleanerLegacy.csproj -c Release`. The project compiles the shared sources in `shared/MemCleanerLegacy`. The installer script is `windows-xp/source/installer/legacy-xp.iss`.

## Platform behavior

XP uses the current user's Run registry key for startup. Working-set trimming uses `PROCESS_QUERY_INFORMATION` and `PROCESS_SET_QUOTA`, which are available on XP. Standby and modified-page operations are unavailable on XP. System file cache cleanup is shown only on 64-bit XP.

Settings, history and logs are stored under `%ProgramData%\MemCleaner\Users\<SID>`, with access restricted to Administrators and SYSTEM.

# MemCleaner for Windows 10 and Windows 11

This build targets Windows 10 version 1809 or newer and Windows 11 on x64, using WPF and .NET 10.

## Build

From the repository root run `dotnet publish windows-10-11/source/src/MemCleaner/MemCleaner.csproj -c Release -o windows-10-11/source/publish`. The installer script is `source/installer/memcleaner.iss`; the compiled installer is placed in this version directory's `installer` folder.

## Data and security

Settings, history and logs are stored in `%ProgramData%\MemCleaner\Users\<SID>`. The application starts elevated because memory cleanup and Task Scheduler configuration require administrative rights. Data directories are protected by ACLs for Administrators and SYSTEM, and file access rejects reparse points.

## Metrics

Available physical memory, standby, modified and cache values are shown separately. Cleanup results report the measured increase in available physical memory, without adding working-set reductions a second time.

The global shortcut is `Ctrl+Shift+M`. Russian is selected automatically only for Russian UI culture; all other system cultures default to English.

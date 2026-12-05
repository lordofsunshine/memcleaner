# Project status

The current implementation includes protected per-user data storage, reparse-point checks for file access, atomic settings writes, field-level settings validation, COM-based startup task management, corrected memory reporting, bounded logging, history caching and background persistence.

## Automatic cleanup

- Threshold cleanup requires two consecutive pressure samples.
- The pressure check uses available memory and reclaimable cache/standby information.
- A 5 percentage-point recovery band prevents repeated threshold cleanup while pressure remains high.
- Failed operations do not update the last successful cleanup timestamp; retry attempts are rate limited.

## Security and storage

- The elevated application stores data in `%ProgramData%\MemCleaner\Users\<SID>`.
- The storage root DACL is restricted to Administrators and SYSTEM. The current user SID is part of the path, not an additional writable ACL entry.
- Files are opened without following reparse points and writes use a unique temporary file plus atomic replacement.
- Migration from legacy profile folders validates source paths and reads source files through protected handles.
- Native imports are restricted to System32 search paths.

## Startup and lifecycle

- Task Scheduler is accessed through its COM API. Task names are derived from the current user's SID.
- On startup the requested setting is reconciled with the actual scheduled task and executable path.
- Tray startup does not construct the WPF window until it is opened. Background sampling slows while hidden.
- Pending settings are flushed on exit and session ending; cleanup cancellation is signaled during shutdown.

## Performance and maintainability

- History is cached in memory and persisted off the UI thread.
- Logging failures are rate limited.
- Sparkline geometry is rebuilt only when the data or size changes.
- Duplicate animation logic was removed.
- Shared logic has automated checks in `tests/MemCleaner.Tests`.
- Source and installer structure is validated by `tools/validate_project.py`; CI is defined in `.github/workflows/ci.yml`.

## Release checks

Run `Build.ps1` on Windows with .NET 10 SDK and Python installed. Build installers with compatible Inno Setup compilers. `Sign-And-Hash.ps1` generates SHA-256 checksums and signs binaries only when a code-signing PFX is configured.

Real-device testing on all supported Windows releases, installer compilation with the appropriate Inno Setup versions, performance benchmarking and trusted code signing remain release-validation tasks.

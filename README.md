<div align="center">

# MemCleaner

**Memory monitoring and controlled cleanup for Windows.**

[Download releases](https://github.com/lordofsunshine/memcleaner/releases)

Version 1.1.0 · MIT License

</div>

## English

MemCleaner shows how physical memory is being used and can clean selected memory areas, either on demand or automatically. Cleanup can slow the system down for a moment because Windows may need to read discarded pages back from storage, so keep automatic cleanup conservative.

List of Changes in v1.1.0
1. Fixed the paths to files and folders used to build installers for Windows XP, Vista, 7, and 8.1. Added checks to verify the presence of required license files, application icons, and correct output directories.

2. Fixed process access permissions on Windows XP and Server 2003. Removed the limited process information query method, which is not supported on these operating systems.

3. Improved application path validation when configuring startup on 64-bit versions of Windows Vista, 7, and 8.1. Both Program Files directories are now checked, along with the executable location, reparse points, and folder permissions.

4. Fixed the calculation of freed physical memory in the WPF version. Removed double-counting of the same memory changes, so the result now reflects only the actual increase in available physical memory.

5. Fixed the initialization of data storage and logging paths. Errors that occur before storage initialization is complete are now recorded without risking recursive calls to the logging service.

6. Changed how the activation signal for an already running application is handled. Removed unnecessary signaling during application shutdown. System object names are now protected by a random key and restricted access permissions.

7. Improved automatic memory cleanup. The last successful cleanup timestamp is updated only after an operation completes without errors and produces a measurable increase of at least 1 MiB in available physical memory.

8. Removed the use of schtasks.exe for managing startup tasks. The built-in Windows Task Scheduler API is now used instead, allowing these operations to run without blocking the application.

9. Fixed result handling for Windows Task Scheduler operations. Connection, access, and deletion errors are now correctly reported in the interface and log instead of being treated as successful operations.

10. Improved automatic cleanup threshold handling. Simply changing the threshold no longer triggers another cleanup. Two consecutive memory pressure measurements and a recovery hysteresis of 5 percentage points have been introduced.

11. Improved settings preservation when the application is closed quickly or a Windows session ends. Pending changes are now saved before shutdown through a temporary file and a safe replacement of the previous file.

12. Fixed handling of corrupted settings. Each field in the settings file is now validated separately, so an error in one parameter does not cause the loss of other valid settings.

13. Added validation of selected cleanup areas before an operation starts. If no cleanup areas have been selected, the application displays a warning and does not start the cleanup.

14. Added validation of acceptable cleanup area values. Unknown parameters are discarded, and features unsupported by older Windows versions are automatically excluded.

15. Improved security when creating Windows named event objects with restricted access permissions. Error handling, a safe fallback mechanism, and diagnostic logging have been added.

16. Fixed the application relaunch process when administrator privileges are required. The application now verifies whether elevated permissions were actually granted and prevents an endless loop of repeated elevation attempts.

17. Synchronized the startup setting with the actual state of Windows Task Scheduler. At startup, the application checks whether its task exists and creates, updates, or removes it when necessary.

18. Changed how startup task names are generated. They are now based on the unique Windows account identifier rather than the username.

19. Fixed detection of tasks belonging to MemCleaner. Task Scheduler errors are no longer treated as proof that a task does not exist. Only tasks that actually belong to the application are removed.

20. Changed how installers handle startup task removal. They now launch the application's executable with the appropriate command, allowing the application itself to identify and remove its own tasks.

21. Improved Windows permission checks before using system privileges. The application now verifies whether the required permissions have actually been granted.

22. Fixed restoration of the process's original privileges after operations are completed. The application saves the initial privilege state and restores it afterward, including when errors occur.

23. Removed unnecessary system privileges. Required permissions are now enabled only for operations that actually need them.

24. Fixed error handling when retrieving physical memory information. If a memory query fails, the application no longer uses fabricated or partially populated data. It retains the latest valid measurements and records the error in the log.

25. Improved error handling during cleanup. Each memory area is processed separately, so an ordinary error in one operation does not prevent the remaining operations from running.

26. Added cancellation support throughout the main stages of the cleanup process. When the application is closing, cancellation is requested through the normal shutdown procedure.

27. Improved tracking of process handling results. Successful and failed attempts are recorded separately, the number of skipped processes is displayed, and partial results are no longer presented as completely successful cleanup operations.

28. Fixed memory graph behavior while the application is minimized. Measurements continue to be collected in the background, so the graph displays actual intermediate values when the window is opened again.

29. Reduced the number of repeated warnings related to failures when retrieving extended memory information. The log is no longer filled with identical warnings on every check.

30. Fixed detection of system file cache cleanup support. The application now checks whether the required Windows system function actually exists instead of relying only on the operating system version.

31. Fixed a memory leak involving fonts in the legacy version. Fonts are now reused, and temporary or no longer needed objects are properly released.

32. Optimized operation history storage in the legacy version. New entries are appended to the file, and old entries are fully trimmed only when the configured limit is exceeded.

33. Optimized history handling in the WPF version. Entries are now cached in memory, so the entire history file no longer needs to be reloaded every time a new entry is added.

34. Moved settings and history file reading and writing operations from the main UI thread to background execution. This reduces the likelihood of the interface freezing during file operations.

35. Added verification of history saving results. If writing fails, the user receives a warning and the reason for the failure is recorded in the log.

36. Centralized the history entry limits. The WPF version uses a single limit of 40 entries, while the legacy version has a limit of 200 entries.

37. Removed duplicated automatic cleanup state management. The interface and application operations now use a single setting instead of maintaining separate copies of the same state.

38. Unified automatic language selection rules. Russian is selected only when the system locale is Russian. English is used for all other system languages. A manually selected language in the settings always takes priority.

39. Updated README and TODO. Information about keyboard shortcuts, memory metrics, system privileges, protected data locations, localization, building, and release limitations has been brought into line with the current application version.

40. Updated and corrected the application's keyboard shortcut. Ctrl+Shift+M is now used for the corresponding command.

41. Optimized logging in the WPF version. The log file remains open while the application is running, entries are grouped before being written to disk, a maximum file size is enforced, and automatic rotation of old log files has been added.

42. Eliminated repeated process list retrieval during a single cleanup operation. The process list is now retrieved once and reused throughout the operation.

43. Changed how the WPF version starts in system tray mode. The main window is now created only when the user requests it to be opened, rather than immediately when the application starts.

44. Reduced CPU usage while the application is minimized. Memory checks now run every 5 seconds when automatic cleanup is enabled and every 10 seconds when it is disabled. When the window is visible, measurements are updated every 1.5 seconds.

45. Optimized the Sparkline and RingGauge graphical components. Existing graphical objects, brushes, and lines are reused, and unnecessary animation has been removed.

46. Disabled compression of the application's single-file executable to avoid additional startup overhead.

47. Consolidated the shared source files of all three legacy versions into a separate shared/MemCleanerLegacy directory. The Windows XP, Vista, and 7/8.1 versions now use the same source code, localization files, and icons while retaining their separate build configurations and installers.

48. Improved protection of application data. Settings, history, and logs have been moved from LocalAppData to the protected ProgramData\MemCleaner\Users directory, with separate access permissions for Administrators and SYSTEM.

49. Improved the security of migrating old settings. Source folders and files are checked before copying, reparse points are prohibited, data size is limited, and saving is performed through a temporary file followed by a safe replacement.

50. Strengthened executable file validation. The application now checks whether the executable is located in Program Files, whether its path contains reparse points, and whether the file and its parent directories have appropriate access permissions.

51. Removed the fallback mechanism that previously allowed data to be saved in the shared Windows temporary directory. If the protected ProgramData directory cannot be created or verified, the application stops initialization and displays an error instead of saving data in an unsafe location.

52. Improved protection against DLL hijacking. The current directory has been excluded from the standard DLL search path in legacy versions, while the WPF version explicitly restricts system library loading to System32.

53. Added a separate tools/Sign-And-Hash.ps1 script for generating SHA-256 checksums of executable files.

54. Improved protection of startup tasks against tampering and accidental deletion. A unique user identifier and specific ownership markers are now used to determine whether a task belongs to the application.

55. Added support for a unified memory metrics model. The application now displays AvailablePhysical, SystemCache, Standby, Modified, and Commit separately. The documentation also explains that SystemCache partially overlaps with Standby and that these values must not be added together.

56. Improved the logic used to determine when memory cleanup is necessary. It now takes into account two consecutive measurements, available memory, Standby size, and a recovery threshold of 5 percentage points.

57. Added minimum Standby size requirements for starting cleanup and performing subsequent checks. The limits are 128 MiB for the threshold and 64 MiB for the interval.

58. Reworked settings and log file handling. SafeFileStore has been created for WPF, and LegacyStorage for older versions of Windows. Added reparse point checks, protected storage, unique temporary filenames, safe file replacement, and disk write flushing.

59. Improved cleanup result handling. The application now distinguishes between successful completion, partial results, errors, and cancelled operations. Failed processes and problematic memory areas are also recorded separately.

60. Added installer compatibility for different generations of Windows. Separate Inno Setup versions are specified for each group of operating systems: 5.6.1 for XP, 6.2.2 for Vista, and 7.1.1 for Windows 7/8.1 and Windows 10/11.

61. Changed the XML structure used for Windows Task Scheduler tasks. Version 1.2 is now used to maintain compatibility with older versions of Windows Task Scheduler.

62. Further improved validation of startup entries in the Registry. Before removing an entry, the application checks whether its command actually points to the MemCleaner executable.

63. Created a separate Build.ps1 script for building the application and its installers.

64. Added tools/validate_project.py for checking the project structure, paths, and required files before building.

65. Added a separate test project covering settings, cleanup areas, thresholds, retry attempts, memory metrics, and excluded process handling.

66. Created a GitHub Actions workflow for automatically building all three legacy versions and the WPF application, running checks, and compiling all four installers using pinned Inno Setup versions.

67. Updated .gitignore. Added exclusions for build directories, compiled installers, and checksum files to prevent temporary build results from being included in the source repository.

68. Fixed application version information in executable file properties. VersionInfoVersion is now taken from the actual executable version rather than a separately defined value.

69. All four installers now support both English and Russian.

70. Unified the names of output files and installer directories, as well as the documentation and project structure.

71. Improved settings handling in the legacy version. Parameters are processed individually, errors are recorded in the log, and the settings file is saved through safe file replacement.

72. Added a size limit for the legacy log file and automatic backup creation during log rotation.

73. Removed precompiled EXE, DLL, and PDB files from the source archive. Executables and installers are now generated as separate build and release artifacts.

74. Log messages have been standardized in English to simplify diagnostics, while the application interface continues to support separate English and Russian localizations.

75. Implemented removal of MemCleaner-owned startup tasks and checking of user Registry entries on Windows XP. However, entries belonging to user profiles that are not currently loaded into the system cannot be removed automatically without first loading those profiles.

76. Added cancellation support throughout the main cleanup stages, including cancellation during application shutdown. However, a separate button that would allow users to manually cancel an ongoing cleanup has not yet been added.

77. Added a check for the actual availability of the system function responsible for file cache management. However, compatibility with Windows XP x64 and Server 2003 still needs to be tested directly on these operating systems.

78. Added SHA-256 generation for executable files and checksum generation for builds and installers in CI. Support for Authenticode signing of EXE files using a PFX certificate and SignTool has also been prepared. However, the certificate is not included in the project, so actual digital signing cannot be performed without one.

79. Added tests/PLATFORM-TEST-MATRIX.txt containing instructions for testing the application on Windows XP, Vista, 7, 8.1, 10, and 11. Automated builds and checks are performed on a modern Windows system, but comprehensive testing on all the listed operating system versions has not yet been carried out.

80. Single-file executable compression has been disabled. However, comparative measurements of cold startup time and ReadyToRun performance have not yet been performed, as they require a complete Windows build and testing environment.

81. In the WPF version, the main window is created only when it is first opened, reducing resource usage when the application starts in system tray mode. In the legacy version, the hidden WinForms window is still created at startup because it currently handles both system tray functionality and the Windows message loop. Separating these responsibilities into independent components remains a potential improvement for future optimization.

82. Added an update check. The application reads the latest release of the project on GitHub, compares it with its own version and shows a notice with a link to the download page when a newer release is available.

83. Added an Updates section to Settings. It shows the installed version, a manual check button and the result of the last check. The check runs once at startup, never blocks the interface, and does nothing when the network or GitHub is unavailable.

84. Updated the application version to 1.1.0 and refreshed the release notes for all builds.

85. Fixed startup task registration in the WPF version. A missing legacy startup task is no longer treated as a failure, so enabling autostart now reports success and keeps the created task.

### Supported builds

| Directory | Operating systems | Technology |
|---|---|---|
| `windows-10-11` | Windows 10 version 1809 or newer, Windows 11, x64 | WPF, .NET 10 |
| `windows-7-8.1` | Windows 7 SP1, Windows 8.1 | WinForms, .NET Framework 3.5 |
| `windows-vista` | Windows Vista SP2 | WinForms, .NET Framework 3.5 |
| `windows-xp` | Windows XP SP3 | WinForms, .NET Framework 3.5 |

Legacy applications share their source code in `shared/MemCleanerLegacy`; each platform directory contains its own build configuration, manifest and installer. Windows XP uses the current user's Run registry key for startup. Vista and newer use Task Scheduler through its COM API.

### Behavior and metrics

- The interface reports available physical memory, standby pages, modified pages and system cache. The system-cache total includes standby pages, so these indicators overlap and must not be added together.
- The cleanup result is the measured increase in available physical memory. Working-set reductions are not added to that value, because that would count pages more than once.
- Automatic threshold cleanup requires two consecutive pressure readings, a reclaimable-cache minimum and a 5 percentage-point recovery band. Failed attempts do not reset the last successful-cleanup time and are subject to a retry delay.
- The global cleanup shortcut is `Ctrl+Shift+M`.
- Russian is selected automatically only when the system UI language is Russian. Other system languages default to English; an explicit in-app choice takes precedence.
- Settings, history and logs are stored under `%ProgramData%\MemCleaner\Users\<SID>`. Storage directories are restricted to Administrators and SYSTEM.
- The update check requests the public GitHub releases API once at startup and on demand. It sends no personal data, and when a newer release exists the app only offers the download page: it never installs an update by itself.

### Build and test

Run the following from the repository root in an elevated PowerShell session with the .NET 10 SDK and Python installed:

```powershell
.\Build.ps1
```

The script publishes the modern application, builds all three legacy targets, runs the logic checks and validates project, localization and installer paths. Add `-BuildInstallers` to compile installers after configuring the compiler paths in `ISCC_XP`, `ISCC_VISTA`, `ISCC_WIN7` and `ISCC_MODERN`.

Use these compiler versions when building the installers: Inno Setup 5.6.1 for XP, Inno Setup 6.2.2 for Vista, and Inno Setup 7.1.1 for Windows 7/8.1 and Windows 10/11. Later Inno Setup 6 releases no longer support Vista, while Inno Setup 7 supports Windows 7 and newer. The compiler paths are supplied through `ISCC_XP`, `ISCC_VISTA`, `ISCC_WIN7` and `ISCC_MODERN`; `Build.ps1 -BuildInstallers` checks their versions before compiling.

The CI workflow builds and tests all application targets and compiles all four installers using separate, pinned compiler versions. SHA-256 hashes are generated for the build outputs and installers.

### Code signing

`tools/Sign-And-Hash.ps1` generates `SHA256SUMS.txt`. To sign binaries, provide a code-signing PFX through `MEMCLEANER_SIGNING_CERTIFICATE` and its password through `MEMCLEANER_SIGNING_PASSWORD`, and install the Windows SDK SignTool. No private signing certificate is included in this repository. A trusted publisher signature is therefore not produced until the project owner configures a certificate.

## Русский

MemCleaner показывает, как расходуется физическая память, и умеет очищать выбранные области вручную или автоматически. Очистка может на время замедлить систему: Windows иногда приходится снова читать отброшенные страницы с диска, поэтому автоочистку лучше настраивать осторожно.

### Список изменений в v.1.1.0:
1. Исправлены пути к файлам и папкам сборки установщиков для Windows XP, Vista, 7 и 8.1. Добавлены проверки наличия необходимых файлов лицензии, значков и правильности выходных каталогов.

2. Исправлена работа с правами доступа к процессам в Windows XP и Server 2003. Удалён неподдерживаемый в этих системах способ запроса ограниченной информации о процессах.

3. Улучшена проверка расположения программ при настройке автоматического запуска на 64-разрядных версиях Windows Vista, 7 и 8.1. Проверяются оба системных каталога Program Files, и расположение исполняемого файла, специальные ссылки и права доступа к папкам.

4. Исправлен расчёт освобождённой физической памяти в WPF-версии. Устранён двойной учёт одних и тех же изменений, поэтому результат теперь отражает фактическое увеличение доступной физической памяти.

5. Исправлена инициализация путей хранения данных и журнала. Ошибки, возникающие ещё до завершения настройки хранилища, фиксируются без риска повторного вызова самого журнала.

6. Изменена работа с сигналом активации уже запущенного приложения. Устранена лишняя отправка сигнала при закрытии программы, а имена системных объектов защищены случайным ключом и ограниченными правами доступа.

7. Улучшена работа автоматической очистки памяти. Время последней успешной очистки обновляется только после операции без ошибок, если действительно удалось увеличить доступную физическую память как минимум на 1 МиБ.

8. Удалено использование schtasks.exe для управления заданиями автоматического запуска. Вместо него применяется встроенный интерфейс Windows Task Scheduler, который не блокирует приложение при выполнении операций.

9. Исправлена обработка результатов работы с заданиями Планировщика Windows. Ошибки подключения, доступа и удаления теперь правильно отображаются в интерфейсе и журнале, а не воспринимаются как успешное выполнение.

10. Изменена работа порога автоматической очистки. Простое изменение порога больше не запускает повторную очистку. Добавлены два последовательных измерения нагрузки на память и механизм восстановления с разницей в 5 процентных пунктов.

11. Улучшено сохранение настроек при быстром закрытии приложения и завершении сеанса Windows. Перед выходом отложенные изменения записываются через временный файл с безопасной заменой предыдущего файла.

12. Исправлена обработка повреждённых настроек. Каждое поле файла настроек проверяется отдельно, поэтому ошибка в одном параметре не приводит к потере остальных корректных значений.

13. Добавлена проверка выбранных областей очистки перед запуском операции. Если пользователь не выбрал ни одной области, программа показывает предупреждение и не начинает очистку.

14. Добавлена проверка допустимых значений областей очистки. Неизвестные параметры отбрасываются, а неподдерживаемые возможности старых версий Windows исключаются автоматически.

15. Улучшена защита при создании системных событий Windows с ограниченными правами доступа. Добавлена обработка ошибок, безопасный резервный вариант и запись диагностической информации.

16. Исправлена повторная попытка запуска приложения с правами администратора. Программа проверяет, действительно ли права были получены, и не запускает бесконечный цикл повторного повышения привилегий.

17. Синхронизирована настройка автоматического запуска с реальным состоянием Планировщика Windows. При запуске приложение проверяет существование своей задачи и при необходимости создаёт, обновляет или удаляет её.

18. Изменён способ формирования имени задачи автоматического запуска. Оно зависит от уникального идентификатора учётной записи Windows, а не от имени пользователя.

19. Исправлено определение задач, принадлежащих MemCleaner. Ошибки работы Планировщика больше не принимаются за отсутствие задачи, а удаляются только задания, которые действительно относятся к приложению.

20. Изменена работа установщиков при удалении автоматического запуска. Они обращаются к исполняемому файлу приложения с соответствующей командой, а само приложение определяет принадлежащие ему задачи.

21. Улучшена проверка прав Windows перед использованием системных привилегий. Программа определяет, действительно ли необходимое разрешение было предоставлено.

22. Исправлено восстановление первоначальных прав процесса после выполнения операций. Программа запоминает исходное состояние системных разрешений и возвращает его после завершения работы, включая ситуации с ошибками.

23. Удалены ненужные системные привилегии. Необходимые разрешения включаются только для тех операций, которым они действительно требуются.

24. Исправлена обработка ошибок получения информации о физической памяти. При неудачном запросе программа больше не использует фиктивные или частично заполненные данные, а сохраняет последние корректные показатели и записывает ошибку в журнал.

25. Улучшена обработка ошибок очистки. Каждая область памяти обрабатывается отдельно, поэтому обычная ошибка в одной операции не мешает выполнению остальных.

26. Добавлена передача механизма отмены операции через основные этапы очистки. При завершении приложения отмена запрашивается штатным способом.

27. Улучшен учёт результатов обработки процессов. Программа отдельно фиксирует успешные и неудачные попытки, показывает количество пропущенных процессов и не выдаёт частичный результат за полностью успешную очистку.

28. Исправлена работа графика памяти при свёрнутом приложении. Измерения продолжают собираться в фоновом режиме, поэтому после открытия окна график отображает реальные промежуточные значения.

29. Уменьшено количество повторяющихся сообщений об ошибках получения расширенной информации о памяти. Журнал больше не заполняется одинаковыми предупреждениями при каждой проверке.

30. Исправлена проверка поддержки очистки системного файлового кэша. Программа проверяет фактическое наличие необходимой системной функции Windows, а не ориентируется только на версию операционной системы.

31. Устранена утечка памяти при работе со шрифтами в legacy-версии. Шрифты теперь повторно используются, а временные и больше не нужные объекты освобождаются.

32. Оптимизировано сохранение истории операций в legacy-версии. Новые записи добавляются в конец файла, а полная очистка старых записей выполняется только при превышении установленного ограничения.

33. Оптимизирована работа с историей WPF-версии. Записи хранятся в памяти, поэтому при каждом добавлении новой записи файл больше не перечитывается целиком.

34. Перенесены операции чтения и записи настроек и истории из основного потока интерфейса в фоновое выполнение. Это уменьшает вероятность зависания окна во время работы с файлами.

35. Добавлена проверка результата сохранения истории. При неудачной записи пользователь получает предупреждение, а причина ошибки фиксируется в журнале.

36. Централизованы ограничения на количество записей истории. Для WPF используется единое значение 40 записей, а для legacy-версии установлено ограничение в 200 записей.

37. Устранено дублирование состояния автоматической очистки. Интерфейс и основные операции используют одну настройку, без создания отдельного хранилища одинаковых данных.

38. Выровнены правила автоматического выбора языка. Русский язык устанавливается только при использовании русской системной локали, а для остальных языков применяется английский. Ручной выбор языка в настройках имеет приоритет.

39. Обновлены README и TODO. Информация о горячих клавишах, показателях памяти, системных разрешениях, расположении защищённых данных, локализации, сборке и ограничениях приложения приведена в соответствие с текущей версией программы.

40. Исправлена и обновлена горячая клавиша приложения. Для соответствующей команды используется Ctrl+Shift+M.

41. Оптимизировано ведение журнала WPF-версии. Файл журнала остаётся открытым во время работы, записи группируются перед сохранением, установлен максимальный размер файла и добавлена автоматическая ротация старого журнала.

42. Устранено повторное получение списка процессов во время одной операции очистки. Список формируется один раз и используется на протяжении всей операции.

43. Изменён запуск WPF-версии в режиме работы через системный трей. Главное окно теперь создаётся только при первом запросе на его открытие, а не сразу после запуска приложения.

44. Снижена нагрузка на процессор при работе приложения в свёрнутом режиме. Частота проверки памяти уменьшена до одного измерения в 5 секунд при включённой автоочистке и одного измерения в 10 секунд без неё. В открытом окне обновление выполняется каждые 1,5 секунды.

45. Оптимизирована работа графических элементов Sparkline и RingGauge. Повторно используются уже созданные графические объекты, кисти и линии, а ненужная анимация удалена.

46. Отключено сжатие единого исполняемого файла приложения, чтобы избежать дополнительной нагрузки при запуске.

47. Объединены общие исходные файлы трёх legacy-версий в отдельную папку shared/MemCleanerLegacy. Версии для Windows XP, Vista и 7/8.1 используют общий набор исходного кода, локализации и значков, сохраняя собственные настройки сборки и установщиков.

48. Усилена защита пользовательских данных приложения. Настройки, история и журналы перенесены из LocalAppData в защищённый каталог ProgramData\MemCleaner\Users с отдельными правами доступа для администраторов и SYSTEM.

49. Улучшена безопасность переноса старых настроек. Перед копированием проверяются исходные папки и файлы, запрещается использование специальных ссылок, ограничивается размер данных, а сохранение выполняется через временный файл с последующей безопасной заменой.

50. Усилена проверка исполняемого файла приложения. Проверяется его расположение в Program Files, специальные ссылки в пути, права доступа к самому файлу и промежуточным папкам.

51. Удалён резервный путь сохранения данных в общей временной папке Windows. Если защищённый каталог ProgramData невозможно создать или проверить, приложение прекращает запуск и сообщает об ошибке вместо сохранения данных в небезопасное место.

52. Усилена защита от подмены системных библиотек DLL. Для legacy-версий исключён текущий каталог из стандартного поиска библиотек, а WPF использует явный поиск системных библиотек в System32.

53. Добавлен отдельный скрипт tools/Sign-And-Hash.ps1 для формирования контрольных сумм SHA-256 исполняемых файлов.

54. Улучшена защита заданий автоматического запуска от подмены и случайного удаления. Для определения принадлежности задания приложению используются уникальный идентификатор пользователя и специальные признаки владения.

55. Добавлена поддержка единой модели показателей памяти. Программа отдельно отображает доступную физическую память, системный кэш, память Standby, Modified и Commit. В документации поясняется, что системный кэш частично пересекается с Standby и эти значения нельзя складывать.

56. Уточнена логика определения необходимости очистки памяти. Учитываются два последовательных измерения, объём доступной памяти, размер Standby и восстановительный порог в 5 процентных пунктов.

57. Добавлены минимальные значения Standby для запуска очистки и повторных проверок. Используются ограничения 128 МиБ для порога и 64 МиБ для интервала.

58. Переработана работа с файлами настроек и журналами. Для WPF создан SafeFileStore, а для старых версий Windows LegacyStorage. Добавлены проверки специальных ссылок, защищённое хранение, уникальные временные имена, безопасная замена файлов и фиксация данных на диске.

59. Улучшена обработка результатов очистки. Программа различает полное выполнение, частичный результат, ошибку и отмену операции, и отдельно записывает неудачные процессы и проблемные области памяти.

60. Добавлена совместимость установщиков с разными поколениями Windows. Для каждой группы систем закреплены подходящие версии Inno Setup: 5.6.1 для XP, 6.2.2 для Vista и 7.1.1 для Windows 7/8.1 и Windows 10/11.

61. Изменена структура XML-файла заданий Планировщика Windows. Используется версия 1.2, подходящая для совместимости со старыми версиями Windows Task Scheduler.

62. Дополнительно улучшена проверка файлов автозапуска в реестре. Перед удалением записи проверяется, что указанная в ней команда действительно запускает исполняемый файл MemCleaner.

63. Создан отдельный скрипт Build.ps1 для сборки приложения и установщиков.

64. Добавлен инструмент tools/validate_project.py для проверки структуры проекта, путей и необходимых файлов перед сборкой.

65. Добавлен отдельный тестовый проект с проверками настроек, областей очистки, порогов, повторных попыток, показателей памяти и обработки исключённых процессов.

66. Создан GitHub Actions workflow для автоматической сборки трёх legacy-версий и WPF-приложения, выполнения проверок и компиляции четырёх установщиков с закреплёнными версиями Inno Setup.

67. Обновлён .gitignore. Добавлены исключения для папок сборки, готовых установщиков и файлов с контрольными суммами, чтобы временные результаты не попадали в исходный репозиторий.

68. Исправлено формирование версии приложения в свойствах исполняемого файла. Теперь VersionInfoVersion берётся из фактической версии EXE, а не из отдельно заданного значения.

69. Все четыре установщика получили поддержку английского и русского языков.

70. Приведены к единому виду имена выходных файлов и папок установщиков, документация и структура проекта.

71. Улучшена работа с настройками legacy-версии. Параметры обрабатываются отдельно, ошибки записываются в журнал, а сохранение файла выполняется безопасной заменой.

72. Добавлено ограничение размера журнала legacy-версии и автоматическое создание резервных копий при ротации.

73. Удалены готовые EXE, DLL и PDB из исходного архива. Исполняемые файлы и установщики формируются как отдельные результаты сборки и релиза.

74. Тексты журналов приведены к английскому языку для упрощения диагностики, а интерфейс приложения продолжает поддерживать отдельные английский и русский варианты.

75. Реализовано удаление принадлежащих MemCleaner задач автоматического запуска и проверка пользовательских записей в реестре Windows XP. Однако записи из профилей пользователей, которые в данный момент не загружены в систему, автоматически удалить нельзя без предварительной загрузки этих профилей.

76. Добавлена передача механизма отмены операций через основные этапы очистки, и отмена при завершении приложения. Отдельная кнопка для ручной отмены очистки пользователем пока не добавлена.

77. Добавлена проверка фактического наличия системной функции, отвечающей за работу с файловым кэшем. Однако её совместимость с Windows XP x64 и Server 2003 ещё необходимо проверить непосредственно на этих системах.

78. Добавлено создание SHA-256 для исполняемых файлов и контрольных сумм для сборок и установщиков в CI. Также подготовлена возможность цифровой подписи EXE через Authenticode при наличии PFX-сертификата и SignTool. Сам сертификат в проект не включён, поэтому фактическая цифровая подпись без него не создаётся.

79. Добавлена таблица tests/PLATFORM-TEST-MATRIX.txt с инструкциями по проверке программы на Windows XP, Vista, 7, 8.1, 10 и 11. Автоматическая сборка и проверки выполняются на современной Windows, однако полноценное тестирование на всех перечисленных версиях операционной системы ещё не проводилось.

80. Отключено сжатие единого исполняемого файла. При этом сравнительные измерения скорости холодного запуска и производительности ReadyToRun пока не проводились, поскольку для них необходима полноценная сборка и тестирование на Windows.

81. В WPF-версии главное окно создаётся только при первом открытии, что уменьшает расход ресурсов при запуске через системный трей. В legacy-версии скрытая форма WinForms пока создаётся при запуске, поскольку она одновременно отвечает за работу системного трея и обработку системных сообщений. Разделение этих функций на отдельные компоненты остаётся задачей для дальнейшей оптимизации.

82. Добавлена проверка обновлений. Программа читает информацию о последнем релизе проекта на GitHub, сравнивает его со своей версией и при наличии более новой версии показывает уведомление со ссылкой на страницу загрузки.

83. В настройках появился раздел «Обновления». Он показывает установленную версию, кнопку ручной проверки и результат последней проверки. Проверка выполняется один раз при запуске, не блокирует интерфейс и ничего не делает, если сеть или GitHub недоступны.

84. Версия программы обновлена до 1.1.0, а список изменений актуализирован для всех сборок.

85. Исправлена регистрация задачи автозапуска в WPF-версии. Отсутствие старой задачи больше не считается ошибкой, поэтому включение автозапуска завершается успешно, а созданная задача сохраняется.

### Поддерживаемые сборки

| Каталог | Системы | Технология |
|---|---|---|
| `windows-10-11` | Windows 10 версии 1809 и новее, Windows 11, x64 | WPF, .NET 10 |
| `windows-7-8.1` | Windows 7 SP1, Windows 8.1 | WinForms, .NET Framework 3.5 |
| `windows-vista` | Windows Vista SP2 | WinForms, .NET Framework 3.5 |
| `windows-xp` | Windows XP SP3 | WinForms, .NET Framework 3.5 |

Исходники legacy-версий объединены в `shared/MemCleanerLegacy`. В каталогах отдельных Windows остаются конфигурации сборки, манифесты и установщики. В XP автозапуск использует раздел Run текущего пользователя, а в Vista и более новых системах используется COM API Планировщика заданий.

### Поведение и показатели

- Интерфейс показывает доступную физическую память, список ожидания, изменённые страницы и системный кэш. Общий размер системного кэша включает страницы из списка ожидания, поэтому эти показатели пересекаются и не складываются.
- Результат очистки равен измеренному приросту доступной физической памяти. Уменьшение рабочих наборов отдельно к этой цифре не прибавляется, чтобы не учитывать одни и те же страницы повторно.
- Автоочистка по порогу требует двух последовательных измерений давления на память, минимального объёма доступного для возврата кэша и восстановления с гистерезисом в 5 процентных пунктов. Неудачная попытка не считается успешной очисткой и не сдвигает время последнего успешного запуска.
- Глобальная горячая клавиша очистки: `Ctrl+Shift+M`.
- Русский язык выбирается автоматически только для русской локали Windows. Для остальных локалей используется английский язык, ручной выбор в приложении имеет приоритет.
- Настройки, история и журналы хранятся в `%ProgramData%\MemCleaner\Users\<SID>`. Доступ к каталогам хранения предоставлен только Administrators и SYSTEM.
- Проверка обновлений обращается к публичному API релизов GitHub один раз при запуске и по запросу. Личные данные не передаются, а при наличии новой версии программа только предлагает страницу загрузки и никогда не устанавливает обновление сама.

### Сборка и тестирование

Из корня репозитория запустите PowerShell с установленными .NET 10 SDK и Python:

```powershell
.\Build.ps1
```

Скрипт публикует современную версию, собирает все три legacy-проекта, запускает проверки логики и проверяет пути проектов, локализации и установщиков. Для сборки установщиков добавьте `-BuildInstallers` и укажите пути к Inno Setup Compiler в переменных `ISCC_XP`, `ISCC_VISTA`, `ISCC_WIN7` и `ISCC_MODERN`.

Для сборки установщиков используются отдельные версии компилятора: Inno Setup 5.6.1 для XP, Inno Setup 6.2.2 для Vista и Inno Setup 7.1.1 для Windows 7/8.1 и Windows 10/11. Более новые версии Inno Setup 6 больше не поддерживают Vista, а Inno Setup 7 рассчитан на Windows 7 и новее. Пути к компиляторам указываются через `ISCC_XP`, `ISCC_VISTA`, `ISCC_WIN7` и `ISCC_MODERN`; перед сборкой `Build.ps1 -BuildInstallers` проверяет их версии.

CI собирает и тестирует все варианты приложения, и компилирует все четыре установщика отдельными закреплёнными версиями Inno Setup. Для файлов сборки и установщиков формируются контрольные суммы SHA-256.

### Подпись файлов

`tools/Sign-And-Hash.ps1` создаёт `SHA256SUMS.txt`. Для цифровой подписи нужно предоставить сертификат подписи кода PFX через `MEMCLEANER_SIGNING_CERTIFICATE`, пароль через `MEMCLEANER_SIGNING_PASSWORD` и установить Windows SDK SignTool. Закрытый сертификат в репозиторий не добавлялся, поэтому доверенная подпись появится только после настройки сертификата владельцем проекта.

## License

MIT License. See `LICENSE`.

import argparse
import json
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
VERSIONS = ("windows-xp", "windows-vista", "windows-7-8.1")


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def validate_json_files():
    paths = sorted(ROOT.glob("windows-10-11/source/src/MemCleaner/Localization/Lang/*.json"))
    require(paths, "Файлы локализации не найдены.")
    for path in paths:
        json.loads(path.read_text(encoding="utf-8"))


def validate_localization_coverage():
    modern_source = ROOT / "windows-10-11/source/src/MemCleaner"
    modern_files = sorted(modern_source.rglob("*.cs"))
    modern_keys = set()
    pattern = re.compile(r"Loc\.(?:T|F)\s*\(\s*\"([^\"]+)\"")
    conditional = re.compile(r"Loc\.T\s*\([^)]*?\?\s*\"([^\"]+)\"\s*:\s*\"([^\"]+)\"")
    for path in modern_files:
        text = path.read_text(encoding="utf-8")
        modern_keys.update(pattern.findall(text))
        for pair in conditional.findall(text):
            modern_keys.update(pair)

    modern_resources = {}
    for language in ("en", "ru"):
        path = modern_source / "Localization/Lang" / f"{language}.json"
        modern_resources[language] = set(json.loads(path.read_text(encoding="utf-8")))
    require(modern_resources["en"] == modern_resources["ru"], "Наборы ключей современной локализации EN и RU различаются.")
    missing_modern = sorted(modern_keys - modern_resources["en"])
    require(not missing_modern, "В современной локализации отсутствуют ключи: " + ", ".join(missing_modern))

    legacy_source = ROOT / "shared/MemCleanerLegacy"
    legacy_pattern = re.compile(r"L\.(?:T|F)\s*\(\s*\"([^\"]+)\"")
    legacy_conditional = re.compile(r"L\.T\s*\([^)]*?\?\s*\"([^\"]+)\"\s*:\s*\"([^\"]+)\"")
    legacy_keys = set()
    for path in sorted(legacy_source.glob("*.cs")):
        text = path.read_text(encoding="utf-8")
        legacy_keys.update(legacy_pattern.findall(text))
        for pair in legacy_conditional.findall(text):
            legacy_keys.update(pair)

    legacy_resources = {}
    for language in ("en", "ru"):
        path = legacy_source / "Lang" / f"{language}.ini"
        keys = set()
        for line in path.read_text(encoding="utf-8").splitlines():
            value = line.strip()
            if value and not value.startswith("#") and "=" in value:
                keys.add(value.split("=", 1)[0].strip())
        legacy_resources[language] = keys
    require(legacy_resources["en"] == legacy_resources["ru"], "Наборы ключей legacy-локализации EN и RU различаются.")
    missing_legacy = sorted(legacy_keys - legacy_resources["en"])
    require(not missing_legacy, "В legacy-локализации отсутствуют ключи: " + ", ".join(missing_legacy))

def validate_project_files():
    require((ROOT / "LICENSE").is_file(), "Корневой файл лицензии не найден.")
    require("Ctrl+Shift+M" in (ROOT / "README.md").read_text(encoding="utf-8"), "README не содержит актуальную горячую клавишу.")
    projects = [ROOT / "windows-10-11/source/src/MemCleaner/MemCleaner.csproj"]
    projects.extend(ROOT / version / "source/MemCleanerLegacy/MemCleanerLegacy.csproj" for version in VERSIONS)
    projects.append(ROOT / "tests/MemCleaner.Tests/MemCleaner.Tests.csproj")
    for path in projects:
        require(path.is_file(), f"Проект не найден: {path.relative_to(ROOT)}")
        ET.parse(path)

    slnx = ROOT / "windows-10-11/source/MemCleaner.slnx"
    ET.parse(slnx)
    xml_paths = set(ROOT.glob("windows-*/source/src/MemCleaner/**/*.xaml"))
    xml_paths.update(ROOT.glob("windows-*/source/MemCleanerLegacy/*.config"))
    xml_paths.update(ROOT.glob("windows-*/source/MemCleanerLegacy/*.manifest"))
    xml_paths.update(ROOT.glob("windows-*/source/src/MemCleaner/*.manifest"))
    for path in sorted(xml_paths):
        ET.parse(path)


def validate_legacy_sources():
    shared = ROOT / "shared/MemCleanerLegacy"
    sources = sorted(shared.glob("*.cs"))
    require(sources, "Общий legacy-код не найден.")
    require((shared / "Lang/en.ini").is_file(), "Английская локализация legacy не найдена.")
    require((shared / "Lang/ru.ini").is_file(), "Русская локализация legacy не найдена.")
    require((shared / "Assets/app.ico").is_file(), "Общий значок legacy не найден.")

    required = {"Autostart.cs", "LegacyStorage.cs", "LegacySettings.cs", "MemoryEngine.cs", "NativeMethods.cs", "TaskSchedulerBridge.cs"}
    require(required.issubset({path.name for path in sources}), "В общем legacy-каталоге отсутствуют необходимые исходники.")

    for version in VERSIONS:
        project = ROOT / version / "source/MemCleanerLegacy/MemCleanerLegacy.csproj"
        text = project.read_text(encoding="utf-8")
        require("shared\\MemCleanerLegacy\\*.cs" in text, f"{version}: проект не подключает общие исходники.")
        require("shared\\MemCleanerLegacy\\Lang\\*.ini" in text, f"{version}: проект не подключает общую локализацию.")
        require("shared\\MemCleanerLegacy\\Assets\\app.ico" in text, f"{version}: проект не подключает общий значок.")

    native = (shared / "NativeMethods.cs").read_text(encoding="utf-8")
    require("ProcessQueryInformation" in native, "Для XP не задан совместимый PROCESS_QUERY_INFORMATION.")
    require("ProcessQueryLimitedInformation" not in native, "В legacy-коде остался PROCESS_QUERY_LIMITED_INFORMATION.")
    require("FlushFileBuffers" in native, "Legacy-запись не выполняет принудительную фиксацию атомарных файлов на диске.")
    for path in sources:
        text = path.read_text(encoding="utf-8")
        require("String.IsNullOrWhiteSpace" not in text, f"{path.name}: API отсутствует в .NET Framework 3.5.")
        require("Environment.TickCount64" not in text, f"{path.name}: API отсутствует в .NET Framework 3.5.")
    autostart = (shared / "Autostart.cs").read_text(encoding="utf-8")
    require("TaskSchedulerBridge" in autostart, "Legacy-автозапуск не использует COM API Планировщика.")
    require("RunSchtasks" not in autostart, "В legacy-автозапуске остался вызов schtasks.exe.")
    legacy_task_xml = autostart[autostart.index("private static string BuildTaskXml"):]
    require('Task version=\\"1.2\\"' in legacy_task_xml, "Legacy-автозапуск использует неподдерживаемую версию XML Планировщика.")

    modern_autostart = (ROOT / "windows-10-11/source/src/MemCleaner/Services/AutostartService.cs").read_text(encoding="utf-8")
    require('<Task version="1.2"' in modern_autostart, "Современный автозапуск использует неподдерживаемую версию XML Планировщика.")



def resolve_relative(script, value):
    return (script.parent / value.replace("\\", "/")).resolve()


def validate_installers(built):
    scripts = sorted(ROOT.glob("windows-*/source/installer/*.iss"))
    require(len(scripts) == 4, "Ожидалось четыре сценария Inno Setup.")
    for script in scripts:
        text = script.read_text(encoding="utf-8")
        for key in ("OutputDir", "LicenseFile", "SetupIconFile", "OutputBaseFilename"):
            require(re.search(rf"^{key}=", text, re.MULTILINE) is not None, f"В {script.name} отсутствует {key}.")
        license_value = re.search(r"^LicenseFile=(.+)$", text, re.MULTILINE).group(1).strip()
        icon_value = re.search(r"^SetupIconFile=(.+)$", text, re.MULTILINE).group(1).strip()
        require(resolve_relative(script, license_value).is_file(), f"LicenseFile не найден в {script.name}.")
        require(resolve_relative(script, icon_value).is_file(), f"SetupIconFile не найден в {script.name}.")
        output_value = re.search(r"^OutputDir=(.+)$", text, re.MULTILINE).group(1).strip()
        output_path = resolve_relative(script, output_value)
        require(output_path == (script.parents[2] / "installer").resolve(), f"Неверная папка вывода в {script.name}.")
        require('Name: "english"' in text and 'Name: "russian"' in text, f"В {script.name} нет обоих языков.")
        require("--remove-autostart" in text, f"{script.name} не удаляет автозапуск при деинсталляции.")

        if script.parts[-4] == "windows-10-11":
            source_dir = resolve_relative(script, r"..\publish")
            require("MemCleaner-Setup-win10-win11" in text, "Имя современного установщика не согласовано с README.")
        else:
            source_dir = resolve_relative(script, r"..\MemCleanerLegacy\bin\Release")
        if built:
            require(source_dir.is_dir(), f"Нет каталога опубликованных файлов для {script.name}: {source_dir}")
            require((source_dir / "MemCleaner.exe").is_file(), f"Нет MemCleaner.exe для {script.name}.")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--built", action="store_true")
    args = parser.parse_args()

    validate_json_files()
    validate_localization_coverage()
    validate_project_files()
    validate_legacy_sources()
    validate_installers(args.built)
    print("Проверки структуры, локализации, XAML, проектов и установщиков пройдены.")


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        print("Ошибка проверки:", error, file=sys.stderr)
        sys.exit(1)

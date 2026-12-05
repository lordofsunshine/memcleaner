[CmdletBinding()]
param(
    [switch]$BuildInstallers,
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$modernProject = Join-Path $root 'windows-10-11/source/src/MemCleaner/MemCleaner.csproj'
$modernPublish = Join-Path $root 'windows-10-11/source/publish'
$testProject = Join-Path $root 'tests/MemCleaner.Tests/MemCleaner.Tests.csproj'

function Invoke-Tool {
    param(
        [Parameter(Mandatory = $true)][string]$Executable,
        [Parameter(Mandatory = $true)][string[]]$Arguments
    )

    & $Executable @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Executable завершился с кодом $LASTEXITCODE."
    }
}

function Get-InnoCompilerVersion {
    param([Parameter(Mandatory = $true)][string]$Compiler)

    $directory = Join-Path ([System.IO.Path]::GetTempPath()) ('memcleaner-inno-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $directory | Out-Null
    $probe = Join-Path $directory 'probe.iss'

    Set-Content -LiteralPath $probe -Encoding ASCII -Value @(
        '[Setup]',
        'AppName=version probe',
        'AppVerName=version probe',
        'DefaultDirName={tmp}\memcleaner-version-probe',
        ("OutputDir=" + $directory),
        'OutputBaseFilename=probe'
    )

    try {
        $output = (& $Compiler $probe 2>&1 | Out-String)
    }
    finally {
        Remove-Item -LiteralPath $directory -Recurse -Force -ErrorAction SilentlyContinue
    }

    $match = [regex]::Match($output, 'Compiler engine version: Inno Setup (\d+\.\d+\.\d+)')
    if (-not $match.Success) {
        throw "Не удалось определить версию Inno Setup Compiler: $Compiler"
    }
    return $match.Groups[1].Value
}

Invoke-Tool 'dotnet' @('publish', $modernProject, '-c', 'Release', '-o', $modernPublish)

foreach ($version in @('windows-xp', 'windows-vista', 'windows-7-8.1')) {
    $project = Join-Path $root "$version/source/MemCleanerLegacy/MemCleanerLegacy.csproj"
    Invoke-Tool 'dotnet' @('build', $project, '-c', 'Release')
}

if (-not $SkipTests) {
    Invoke-Tool 'dotnet' @('run', '--project', $testProject, '-c', 'Release')
}

Invoke-Tool 'python' @((Join-Path $root 'tools/validate_project.py'), '--built')

if ($BuildInstallers) {
    $installers = @(
        @{ Name = 'Windows XP'; Variable = 'ISCC_XP'; Version = '5.6.1'; Script = 'windows-xp/source/installer/legacy-xp.iss' },
        @{ Name = 'Windows Vista'; Variable = 'ISCC_VISTA'; Version = '6.2.2'; Script = 'windows-vista/source/installer/legacy-vista.iss' },
        @{ Name = 'Windows 7 / 8.1'; Variable = 'ISCC_WIN7'; Version = '7.1.1'; Script = 'windows-7-8.1/source/installer/legacy-win7.iss' },
        @{ Name = 'Windows 10 / 11'; Variable = 'ISCC_MODERN'; Version = '7.1.1'; Script = 'windows-10-11/source/installer/memcleaner.iss' }
    )

    foreach ($item in $installers) {
        $compiler = [Environment]::GetEnvironmentVariable($item.Variable)
        if ([string]::IsNullOrWhiteSpace($compiler) -or -not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
            throw "Для сборки $($item.Name) установщика укажите путь к Inno Setup Compiler в переменной $($item.Variable)."
        }

        $actualVersion = Get-InnoCompilerVersion -Compiler $compiler
        if ($actualVersion -notmatch ('^' + [regex]::Escape($item.Version) + '(\.|$)')) {
            throw "$($item.Name): требуется Inno Setup $($item.Version), найден $actualVersion."
        }

        $script = Join-Path $root $item.Script
        Invoke-Tool $compiler @($script)
    }
}

& (Join-Path $root 'tools/Sign-And-Hash.ps1') -Root $root

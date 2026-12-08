<#
.SYNOPSIS
Installs the repo-auditor tool and copies its skill to the folder of each supported agent tool.
No marketplace and no vendor command: it uses `dotnet tool` and copies files.

.PARAMETER Source
Folder with the repo-auditor package. Default: pack it from this repository.
.PARAMETER ToolPath
Install the tool in this folder instead of globally.
.PARAMETER SkillFolder
Also copy the skill to these skills folders.
.PARAMETER HomeFolder
Home folder that ~ means in skill-targets.txt. Default: the user's home.
.PARAMETER SkipTool
Only copy the skill.
.PARAMETER DryRun
Show what would be done and change nothing.
#>
[CmdletBinding()]
param(
    [string]$Source,
    [string]$ToolPath,
    [string[]]$SkillFolder = @(),
    [string]$HomeFolder = [Environment]::GetFolderPath('UserProfile'),
    [switch]$SkipTool,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

function Invoke-Step {
    param([string]$Command, [string[]]$Arguments)
    if ($DryRun) {
        Write-Output "[dry run] $Command $($Arguments -join ' ')"
        return
    }
    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Command failed with exit code $LASTEXITCODE."
    }
}

if (-not $SkipTool) {
    if (-not $Source) {
        $Source = Join-Path ([IO.Path]::GetTempPath()) ("repo-auditor-" + [Guid]::NewGuid().ToString('N'))
        Invoke-Step 'dotnet' @('pack', (Join-Path $PSScriptRoot 'src/RepoAuditor.Cli'), '--configuration', 'Release', '--output', $Source)
    }
    # @() keeps a single argument as a list: splatting a string would pass one letter at a time.
    $location = @(if ($ToolPath) { '--tool-path', $ToolPath } else { '--global' })
    # `dotnet tool update` keeps the installed files when the version does not change, so remove them first.
    if ((& dotnet tool list @location) -match '^repo-auditor\s') {
        Invoke-Step 'dotnet' (@('tool', 'uninstall', 'repo-auditor') + $location)
    }
    Invoke-Step 'dotnet' (@('tool', 'install', 'repo-auditor', '--add-source', $Source) + $location)
}

$folders = @()
foreach ($line in Get-Content (Join-Path $PSScriptRoot 'skill-targets.txt')) {
    if ($line.Trim() -eq '' -or $line.TrimStart().StartsWith('#')) { continue }
    $name, $folder = $line.Split('=', 2)
    if ($folder.StartsWith('~')) { $folder = $HomeFolder + $folder.Substring(1) }
    $parent = Split-Path -Parent $folder
    if (Test-Path -LiteralPath $parent -PathType Container) {
        $folders += $folder
    } else {
        Write-Output "Skipped ${name}: $parent does not exist."
    }
}
$folders += $SkillFolder

if ($folders.Count -eq 0) {
    Write-Output 'No skills folder found. Use -SkillFolder <path> to copy the skill to the folder of your tool.'
}

foreach ($folder in $folders) {
    $target = Join-Path $folder 'repo-auditor'
    if ($DryRun) {
        Write-Output "[dry run] copy skill to $target"
    } else {
        New-Item -ItemType Directory -Force -Path $target | Out-Null
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'skill/SKILL.md') -Destination (Join-Path $target 'SKILL.md') -Force
        Write-Output "Skill copied to $target"
    }
}

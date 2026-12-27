param(
    [Parameter(Mandatory = $true)]
    [string]$ProjectRoot,

    [Parameter(Mandatory = $true)]
    [string]$CatalogPath,

    [Parameter(Mandatory = $true)]
    [string]$IconDirectory,

    [Parameter(Mandatory = $true)]
    [string]$OutputFile,

    [Parameter(Mandatory = $true)]
    [string]$ChangeFlagFile
)

$ErrorActionPreference = 'Stop'

$projectPath = [IO.Path]::GetFullPath($ProjectRoot)
$catalogFile = [IO.Path]::GetFullPath($CatalogPath)
$iconsPath = [IO.Path]::GetFullPath($IconDirectory)
$outputPath = [IO.Path]::GetFullPath($OutputFile)
$changeFlagPath = [IO.Path]::GetFullPath($ChangeFlagFile)
$objRoot = [IO.Path]::GetFullPath((Join-Path $projectPath 'obj')) +
    [IO.Path]::DirectorySeparatorChar

if (-not $catalogFile.StartsWith(
    $projectPath + [IO.Path]::DirectorySeparatorChar,
    [StringComparison]::OrdinalIgnoreCase)) {
    throw "App catalog must be inside the project directory: $catalogFile"
}

if (-not $outputPath.StartsWith(
    $objRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Icon manifest must be written under the project obj directory: $outputPath"
}

if (-not $changeFlagPath.StartsWith(
    $objRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Icon change flag must be written under the project obj directory: $changeFlagPath"
}

if (-not (Test-Path -LiteralPath $catalogFile -PathType Leaf)) {
    throw "App catalog does not exist: $catalogFile"
}

if (-not (Test-Path -LiteralPath $iconsPath -PathType Container)) {
    throw "Icon directory does not exist: $iconsPath"
}

$availableIcons = New-Object 'System.Collections.Generic.Dictionary[string,string]' `
    ([StringComparer]::OrdinalIgnoreCase)
$iconsRoot = $iconsPath.TrimEnd(
    [char[]]@([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar))
$iconsRootPrefix = $iconsRoot + [IO.Path]::DirectorySeparatorChar
foreach ($iconFile in Get-ChildItem -LiteralPath $iconsPath -File -Recurse) {
    $relativePath = $iconFile.FullName.Substring($iconsRootPrefix.Length)
    $relativePath = $relativePath.Replace([IO.Path]::DirectorySeparatorChar, '/')
    $relativePath = $relativePath.Replace([IO.Path]::AltDirectorySeparatorChar, '/')
    $availableIcons[$relativePath] = $iconFile.FullName
}

$source = [IO.File]::ReadAllText($catalogFile)
$callMatches = [regex]::Matches(
    $source, '(?m)^[ \t]*new[ \t]+ProgramItem[ \t]*\(')
$referencedIcons = New-Object 'System.Collections.Generic.List[string]'
$seenIcons = New-Object 'System.Collections.Generic.HashSet[string]' `
    ([StringComparer]::OrdinalIgnoreCase)

foreach ($callMatch in $callMatches) {
    $arguments = New-Object 'System.Collections.Generic.List[string]'
    $argumentBuilder = New-Object System.Text.StringBuilder
    $insideString = $false
    $escapedCharacter = $false
    $nestedParentheses = 0
    $callClosed = $false

    for ($index = $callMatch.Index + $callMatch.Length;
         $index -lt $source.Length;
         $index++) {
        $character = $source[$index]

        if ($insideString) {
            [void]$argumentBuilder.Append($character)
            if ($escapedCharacter) {
                $escapedCharacter = $false
            } elseif ($character -eq '\') {
                $escapedCharacter = $true
            } elseif ($character -eq '"') {
                $insideString = $false
            }
            continue
        }

        if ($character -eq '"') {
            $insideString = $true
            [void]$argumentBuilder.Append($character)
        } elseif ($character -eq '(') {
            $nestedParentheses++
            [void]$argumentBuilder.Append($character)
        } elseif ($character -eq ')') {
            if ($nestedParentheses -eq 0) {
                $arguments.Add($argumentBuilder.ToString())
                $callClosed = $true
                break
            }
            $nestedParentheses--
            [void]$argumentBuilder.Append($character)
        } elseif ($character -eq ',' -and $nestedParentheses -eq 0) {
            $arguments.Add($argumentBuilder.ToString())
            [void]$argumentBuilder.Clear()
        } else {
            [void]$argumentBuilder.Append($character)
        }
    }

    if (-not $callClosed) {
        throw 'Found an unterminated ProgramItem entry in AppCatalog.cs.'
    }

    if ($arguments.Count -lt 5) {
        continue
    }

    $iconArgument = $arguments[4].Trim()
    if ($iconArgument -eq 'null') {
        continue
    }

    if ($iconArgument -notmatch '^"(?<value>(?:\\.|[^"\\])*)"$') {
        throw "ProgramItem iconFileName must be a string literal or null: $iconArgument"
    }

    $iconFileName = [regex]::Unescape($Matches['value'])
    if ([string]::IsNullOrWhiteSpace($iconFileName)) {
        continue
    }

    $normalizedIconPath = $iconFileName.Replace('\', '/')
    if ([IO.Path]::IsPathRooted($normalizedIconPath) -or
        $normalizedIconPath.Contains(':')) {
        throw "Icon path must be relative to assets\icons: $iconFileName"
    }

    $pathSegments = $normalizedIconPath.Split('/')
    foreach ($segment in $pathSegments) {
        if ([string]::IsNullOrWhiteSpace($segment) -or
            $segment -eq '.' -or $segment -eq '..') {
            throw "Icon path contains an invalid directory segment: $iconFileName"
        }
    }

    $extension = [IO.Path]::GetExtension($normalizedIconPath)
    if ($extension -ine '.png' -and $extension -ine '.ico') {
        throw "Unsupported icon format for '$iconFileName'; use PNG or ICO."
    }

    if (-not $availableIcons.ContainsKey($normalizedIconPath)) {
        Write-Warning "AppCatalog icon '$iconFileName' is missing from $iconsPath; it will not be embedded."
        continue
    }

    $manifestPath = 'assets\icons\' + $normalizedIconPath.Replace('/', '\')
    if ($seenIcons.Add($manifestPath)) {
        $referencedIcons.Add($manifestPath)
    }
}

$outputDirectory = Split-Path -Parent $outputPath
if (-not (Test-Path -LiteralPath $outputDirectory -PathType Container)) {
    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
}

$manifestChanged = -not (Test-Path -LiteralPath $outputPath -PathType Leaf)
if (-not $manifestChanged) {
    $previousIcons = [IO.File]::ReadAllLines($outputPath)
    if ($previousIcons.Length -ne $referencedIcons.Count) {
        $manifestChanged = $true
    } else {
        for ($index = 0; $index -lt $previousIcons.Length; $index++) {
            if (-not [string]::Equals(
                $previousIcons[$index], $referencedIcons[$index],
                [StringComparison]::OrdinalIgnoreCase)) {
                $manifestChanged = $true
                break
            }
        }
    }
}

if ($manifestChanged) {
    [IO.File]::WriteAllLines($outputPath, [string[]]$referencedIcons)
}

[IO.File]::WriteAllText(
    $changeFlagPath, $manifestChanged.ToString().ToLowerInvariant())

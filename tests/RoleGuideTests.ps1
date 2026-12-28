# Run with pwsh -File tests/RoleGuideTests.ps1. No game or microphone is needed.
$ErrorActionPreference = 'Stop'
$addon = Join-Path (Split-Path $PSScriptRoot -Parent) 'addon'
$scripts = Get-ChildItem -LiteralPath "$addon/Scripts" -File -Filter '*.cs'
$guides = ($scripts | Where-Object Name -Like 'RoleGuide*.cs' | Get-Content -Raw -Encoding utf8) -join "`n"
$labels = [regex]::Matches($guides, '"([a-z]+\.[a-zA-Z]+)"') |
    ForEach-Object { 'tanuki.guide.' + $_.Groups[1].Value } | Sort-Object -Unique
$roles = @()
foreach ($file in $scripts) {
    $code = Get-Content -LiteralPath $file.FullName -Raw -Encoding utf8
    foreach ($part in ($code -split '(?m)(?=^public sealed class )')) {
        if ($part -notmatch '^public sealed class \w+ : Defined\w+Template[^\r\n]*, (DefinedRole|DefinedAllocatableModifier)\b') { continue }
        if ($part -notmatch 'IAnimatedRoleDocument\.DrawGuide\(RoleGuide guide\) => guide\.(\w+)\(') {
            throw "Missing guide in $($file.Name)"
        }
        $method = $Matches[1]
        if ($guides -notmatch "internal void $method\(") { throw "Missing animation $method" }
        if ($part -notmatch ':\s*base\("(tanuki\w+)"') { throw "Unknown role ID in $($file.Name)" }
        $roles += $Matches[1]
    }
}
if ($roles.Count -lt 18 -or ($roles | Sort-Object -Unique).Count -ne $roles.Count) { throw "Unexpected role list $roles" }

foreach ($language in 'Japanese', 'English') {
    $required = @($labels)
    foreach ($role in $roles) {
        foreach ($suffix in 'name', 'generalBlurb', 'doc', 'guide', 'tips') { $required += "role.$role.$suffix" }
    }
    $found = @{}
    Get-ChildItem -LiteralPath "$addon/Language/$language" -Filter '*.dat' | Get-Content -Encoding utf8 |
        ForEach-Object {
            if ($_ -cmatch '^"([^"]+)"\s*:\s*"([^"]+)"\s*$') {
                $key = $Matches[1]
                if ($key -clike 'tanuki.guide.*' -and $key -cnotin $labels) { throw "Unused $language caption $key" }
                if ($key -cin $required) {
                    if ($found.ContainsKey($key)) { throw "Duplicate $language key $key" }
                    $found[$key] = $true
                }
            }
        }
    foreach ($key in $required) {
        if (!$found.ContainsKey($key)) { throw "Missing $language text $key" }
    }
    Write-Output "PASS $language — $($roles.Count) role pages, $($labels.Count) animation captions"
}

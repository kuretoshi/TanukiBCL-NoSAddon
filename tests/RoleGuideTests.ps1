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

# Keep actors separate from the HUD art. Ability visuals can still use their own sprites.
foreach ($name in 'Sonar', 'Stone', 'Laser', 'Interview', 'Jam', 'Megaphone') {
    $body = [regex]::Match($guides, "(?ms)^    internal void $name\(\).*?^    \}").Value
    # The portable megaphone's small switch indicator sits above the player.
    $actors = $body -replace 'Art\(VoiceRoleIcons\.PortableMegaphone, [^,]+, \.49f, \.39f, [^;]+;', ''
    if ($actors -notmatch '\bCrew\(' -or $actors -match 'VoiceRoleIcons\.|VoiceStoneVisual\.Icon|MegaphoneVisual\.Icon|InterviewerVisual\.Icon') {
        throw "$name must use a native crew actor in the role guide."
    }
    if ($name -in 'Interview', 'Megaphone' -and [regex]::Matches($body, 'Crew\(WhiteCrew,').Count -ne 2) {
        throw "$name must keep the same white crew member in both scenes."
    }
    if ($name -eq 'Sonar' -and ($body -notmatch 'Radar\.Sweep' -or $body -notmatch 'At\(hit\)\)\.Show\(')) {
        throw 'Sonar must use the radar sweep and time the signal to the speaker bearing.'
    }
    if ($name -eq 'Stone' -and ($body -match 'Label\("stone\.text"|\.RotateTo\(|\bBox\(' -or
        $body -notmatch 'VoiceStonePath\.LetterCenters' -or $body -notmatch 'StoneArt\.Letter\(word, i, false\)' -or
        [regex]::Matches($body, 'StoneArt\.Letter\(word, i, true\)').Count -ne 2)) {
        throw 'Show the drag preview and upright rock letters in both stone scenes.'
    }
    if ($name -eq 'Laser' -and ($body -notmatch 'Part\.Megaphone' -or $body -match '\.Die\(true\)')) {
        throw 'Laser must show the handheld megaphone and avoid the melee kill effect.'
    }
}

# Both sides of a duel are local wardrobe previews. The transform button is a
# separate input illustration and should stay visible before transformation.
$combat = Get-Content -LiteralPath "$addon/Scripts/RoleGuide.Combat.cs" -Raw -Encoding utf8
$hero = $combat.Substring(0, $combat.IndexOf('internal void Laser('))
$visual = Get-Content -LiteralPath "$addon/Scripts/HeroGuideVisual.cs" -Raw -Encoding utf8
if (($hero + $visual) -match 'VoiceRoleIcons\.(SuperHero|EvilHero)' -or
    $hero -notmatch 'HeroApproach\(costume,' -or $hero -notmatch 'HeroApproach\(opponent,' -or
    $hero -notmatch 'HeroVisual\.SuperTransformIcon' -or $hero -notmatch 'HeroVisual\.EvilTransformIcon' -or
    $visual -notmatch 'HeroCostumeWardrobe\.Selected\(kind\)' -or $visual -notmatch 'SameAs\(selection\)') {
    throw 'Hero guides must show equipped costumes, including the opponent, and retain the ability button.'
}
if ([regex]::Matches($hero, 'HeroY\)?, HeroSize[,)]').Count -ne 5 -or
    $hero -notmatch 'ScaleTo\(1, \.25f\)') {
    throw 'Transform, attack, guard and duel poses must share the same crew-sized height and baseline.'
}
$justice = [regex]::Match($hero, '(?s)if \(!evil\)\s*\{\s*Scene\("hero\.justice".*?\}').Value
if (!$justice -or $hero.IndexOf($justice) -ge $hero.IndexOf('"hero.misfire"') -or
    $justice -notmatch 'Crew\(RedCrew,.*\.Die\(true\)' -or
    $justice -notmatch 'Label\("hero\.impostor"' -or
    $justice -notmatch 'Cue\("hero\.killImpostor", .*success: true\)') {
    throw 'Super Hero must demonstrate a successful Impostor kill before the Crewmate misfire.'
}
$guard = [regex]::Match($hero, '(?ms)^    private void HeroGuard\(.*?^    \}').Value
if ($hero -notmatch 'HeroGuard\(evil, costume\);\s*Scene\(evil \? "hero\.superBreak" : "hero\.evilBreak"' -or
    $guard -notmatch 'Scene\(evil \? "hero\.sheriffGuard" : "hero\.impostorGuard"' -or
    $guard -notmatch 'Art\(costume\.Idle,' -or $guard -notmatch 'Crew\(evil \? YellowCrew : RedCrew,' -or
    $guard -notmatch 'Label\(evil \? "hero\.sheriff" : "hero\.impostor"' -or $guard -match '\.Die\(' -or
    $guard -notmatch 'Cue\("hero\.bothSurvive", .*success: true\)') {
    throw 'Both heroes must block the appropriate ordinary attack before the opposing hero breaks through.'
}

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
                    $found[$key] = $Matches[2]
                }
            }
        }
    foreach ($key in $required) {
        if (!$found.ContainsKey($key)) { throw "Missing $language text $key" }
    }
    $sheriff = $found['tanuki.guide.hero.sheriff']
    $tips = $found['role.tanukiEvilHero.tips']
    if (!$found['role.tanukiEvilHero.doc'].Contains($sheriff) -or !$tips.Contains($sheriff) -or
        !$tips.Contains($found['role.tanukiSuperHero.name'])) {
        throw "The $language Evil Hero entry needs the Sheriff example and the Super Hero exception."
    }
    $ordinary = if ($language -eq 'Japanese') { '通常のインポスター' } else { 'regular Impostor' }
    $tips = $found['role.tanukiSuperHero.tips']
    if (!$found['role.tanukiSuperHero.doc'].Contains($ordinary) -or !$tips.Contains($ordinary) -or
        !$tips.Contains($found['role.tanukiEvilHero.name'])) {
        throw "The $language Super Hero entry needs the regular Impostor example and the Evil Hero exception."
    }
    $stoneWord = [string]$found['tanuki.guide.stone.text']
    if ([Globalization.StringInfo]::new($stoneWord).LengthInTextElements -ne 2 -or
        !$found['tanuki.guide.stone.word'].Contains($stoneWord)) {
        throw "The $language example needs the same two letters in speech and stone."
    }
    Write-Output "PASS $language — $($roles.Count) role pages, $($labels.Count) animation captions"
}

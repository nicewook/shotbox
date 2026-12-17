# 새 버전 릴리스: 배포 전용 공개 저장소(nicewook/shotbox-releases)에 exe와 latest.json을 올린다.
# 쓰는 법: 1) src/ShotBox/ShotBox.csproj의 <Version>을 올린다 2) CHANGELOG.md에 "## 버전" 절을 쓴다 3) 커밋·push 4) pwsh ./release.ps1
# 실행 중인 shotbox와 dist는 건드리지 않는다. -DryRun은 파일만 만들고 올리지 않는다.
param([switch]$DryRun)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = 'nicewook/shotbox-releases'
Set-Location $root

$version = ([xml](Get-Content 'src/ShotBox/ShotBox.csproj' -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$tag = "v$version"
$log = (Get-Content 'CHANGELOG.md' -Raw) -replace "`r`n", "`n"
$m = [regex]::Match($log, "(?ms)^## $([regex]::Escape($version))\s*\n(.*?)(?=^## |\z)")
if (-not $m.Success -or -not $m.Groups[1].Value.Trim()) { throw "CHANGELOG.md에 '## $version' 절이 없다" }
$notes = $m.Groups[1].Value.Trim()

if (-not $DryRun) {
    if (git status --porcelain) { throw '커밋하지 않은 변경이 있다' }
    git fetch -q origin
    if ((git rev-parse HEAD) -ne (git rev-parse '@{u}')) { throw 'origin과 다르다. 먼저 push한다' }
    if ((git tag -l $tag) -and (git rev-parse "$tag^{commit}") -ne (git rev-parse HEAD)) { throw "태그 $tag 이 다른 커밋에 있다. <Version>을 올린다" }
    if ((gh release list -R $repo --json tagName --jq '.[].tagName') -contains $tag) { throw "릴리스 $tag 이 이미 있다. <Version>을 올린다" }
}

$out = Join-Path $root 'src/ShotBox/obj/release-out'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish 'src/ShotBox' -c Release -r win-x64 --no-self-contained -p:PublishSingleFile=true -o $out
if ($LASTEXITCODE -ne 0) { throw "dotnet publish 실패 (exit $LASTEXITCODE)" }
$exe = Join-Path $out 'shotbox.exe'
$fv = (Get-Item $exe).VersionInfo.FileVersion
if ($fv -ne "$version.0") { throw "exe 버전이 다르다: $fv" }

# 공개되는 파일이므로 Windows 계정 이름과 소스 경로가 들어 있으면 멈춘다.
$bytes = [IO.File]::ReadAllBytes($exe)
$ansi = [Text.Encoding]::Latin1.GetString($bytes)
$wide = [Text.Encoding]::Unicode.GetString($bytes) + [Text.Encoding]::Unicode.GetString($bytes, 1, $bytes.Length - 1)
foreach ($s in @($env:USERNAME, $root)) {
    foreach ($t in @($ansi, $wide)) { if ($t.Contains($s, [StringComparison]::OrdinalIgnoreCase)) { throw "exe 안에 '$s'가 들어 있다" } }
}

$manifest = Join-Path $out 'latest.json'
[ordered]@{ version = $version; sha256 = (Get-FileHash $exe -Algorithm SHA256).Hash; size = $bytes.Length; notes = $notes } |
    ConvertTo-Json | Set-Content $manifest -Encoding utf8NoBOM
$notesFile = Join-Path $out 'notes.md'
"$notes`n`n실행하려면 Windows 10/11 64비트와 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)이 필요합니다." | Set-Content $notesFile -Encoding utf8NoBOM
if ($DryRun) { Write-Host "DryRun: $out"; Get-Content $manifest; return }

# 태그를 먼저 올린다. 뒤에서 실패해도 같은 커밋이면 그대로 다시 실행할 수 있다.
if (-not (git tag -l $tag)) { git tag $tag }
git push -q origin $tag
if ($LASTEXITCODE -ne 0) { throw '태그 push 실패' }
gh release create $tag $exe $manifest -R $repo --title "shotbox $version" --notes-file $notesFile --latest
if ($LASTEXITCODE -ne 0) { throw "gh release create 실패 (exit $LASTEXITCODE)" }

# 앱이 쓰는 주소로 로그인 없이 다시 받아 확인한다.
$check = Join-Path $out 'check.exe'
foreach ($i in 1..6) {
    $live = Invoke-RestMethod "https://github.com/$repo/releases/latest/download/latest.json"
    if ($live.version -eq $version) { break }
    Start-Sleep -Seconds 5 # 최신 표시가 바뀌는 데 잠깐 걸릴 수 있다
}
Invoke-WebRequest "https://github.com/$repo/releases/download/$tag/shotbox.exe" -OutFile $check
if ($live.version -ne $version -or (Get-FileHash $check -Algorithm SHA256).Hash -ne $live.sha256) { throw "올라간 파일이 다르다. 확인: https://github.com/$repo/releases/tag/$tag" }
Write-Host "릴리스 완료: https://github.com/$repo/releases/tag/$tag"

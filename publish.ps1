# shotbox 배포본 생성: framework-dependent 단일 exe → dist/shotbox.exe
# 실행 PC에는 .NET 10 Desktop Runtime이 필요하다(없으면 exe가 설치 안내를 띄운다).
# 실행 중인 shotbox가 dist/shotbox.exe를 잠그고 있으면 복사가 조용히 실패해 옛 파일이 남는다(2026-11-08 실제 발생). 먼저 멈춘다.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root 'dist'
$running = Get-Process shotbox -ErrorAction SilentlyContinue
if ($running) { $running | Stop-Process -Force; Start-Sleep -Seconds 1; Write-Host "실행 중이던 shotbox를 멈췄다(pid $($running.Id -join ','))." }
dotnet publish (Join-Path $root 'src\ShotBox') -c Release -r win-x64 --no-self-contained -p:PublishSingleFile=true -o $out
if ($LASTEXITCODE -ne 0) { throw "dotnet publish 실패 (exit $LASTEXITCODE)" }
$exe = Get-Item (Join-Path $out 'shotbox.exe')
if ((Get-Date) - $exe.LastWriteTime -gt [TimeSpan]::FromMinutes(2)) { throw "dist\shotbox.exe가 갱신되지 않았다 (수정 시각 $($exe.LastWriteTime))" }
Get-ChildItem $out | Select-Object Name, @{n='MB';e={[math]::Round($_.Length/1MB,2)}}, LastWriteTime

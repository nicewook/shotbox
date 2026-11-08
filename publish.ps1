# shotbox 배포본 생성: framework-dependent 단일 exe → dist/shotbox.exe
# 실행 PC에는 .NET 10 Desktop Runtime이 필요하다(없으면 exe가 설치 안내를 띄운다).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root 'dist'
dotnet publish (Join-Path $root 'src\ShotBox') -c Release -r win-x64 --no-self-contained -p:PublishSingleFile=true -o $out
Get-ChildItem $out | Select-Object Name, @{n='MB';e={[math]::Round($_.Length/1MB,2)}}

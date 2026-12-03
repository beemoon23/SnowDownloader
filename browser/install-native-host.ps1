param([Parameter(Mandatory=$true)][string]$AppPath,[Parameter(Mandatory=$true)][string]$ChromeExtensionId)
$ErrorActionPreference="Stop";if(!(Test-Path -LiteralPath $AppPath -PathType Leaf)){throw "SnowDownloader.exe não encontrado."};if($ChromeExtensionId -notmatch "^[a-p]{32}$"){throw "ID do Chrome inválido."}
$name="com.snowdownloader.bridge";$dir=Join-Path $env:LOCALAPPDATA "SnowDownloader\browser";New-Item -ItemType Directory -Force -Path $dir|Out-Null;$manifestPath=Join-Path $dir "native-host.json"
@{name=$name;description="SnowDownloader Native Messaging Host";path=(Resolve-Path -LiteralPath $AppPath).Path;type="stdio";allowed_origins=@("chrome-extension://$ChromeExtensionId/")}|ConvertTo-Json -Depth 4|Set-Content -LiteralPath $manifestPath -Encoding UTF8
$key="HKCU:\Software\Google\Chrome\NativeMessagingHosts\$name";New-Item -Force -Path $key|Out-Null;Set-Item -Path $key -Value $manifestPath
Write-Host "Host registrado para Chrome. O registro Firefox será configurado no próximo ciclo."

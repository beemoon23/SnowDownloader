param([Parameter(Mandatory=$true)][string]$BridgePath,[Parameter(Mandatory=$true)][string]$ChromeExtensionId)
$ErrorActionPreference="Stop"
if(!(Test-Path -LiteralPath $BridgePath -PathType Leaf)){throw "SnowDownloaderBridge.exe não encontrado."}
if($ChromeExtensionId -notmatch "^[a-p]{32}$"){throw "ID do Chrome inválido."}
$name="com.snowdownloader.bridge"
$dir=Join-Path $env:LOCALAPPDATA "SnowDownloader\browser"
New-Item -ItemType Directory -Force -Path $dir|Out-Null
$manifestPath=Join-Path $dir "native-host.json"
$manifest=@{
 name=$name
 description="SnowDownloader Native Messaging Host"
 path=(Resolve-Path -LiteralPath $BridgePath).Path
 type="stdio"
 allowed_origins=@("chrome-extension://$ChromeExtensionId/")
 allowed_extensions=@("snowdownloader@beemoon23.github.io")
}|ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText($manifestPath,$manifest,(New-Object System.Text.UTF8Encoding($false)))
$chromeKey="HKCU:\Software\Google\Chrome\NativeMessagingHosts\$name"
New-Item -Force -Path $chromeKey|Out-Null
Set-Item -Path $chromeKey -Value $manifestPath
$firefoxKey="HKCU:\Software\Mozilla\NativeMessagingHosts\$name"
New-Item -Force -Path $firefoxKey|Out-Null
Set-Item -Path $firefoxKey -Value $manifestPath
Write-Host "Host nativo registrado para Chrome e Firefox."

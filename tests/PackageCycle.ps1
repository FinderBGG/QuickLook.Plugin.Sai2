[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Samples,[string]$LegacyFolder,
    [string]$PreviousPackage,[string]$LogsDir,
    [string]$QuickLookDir=(Join-Path $env:LOCALAPPDATA 'Programs\QuickLook'))
$ErrorActionPreference='Stop'
if($LegacyFolder){$LegacyFolder=(Get-Item -LiteralPath $LegacyFolder).FullName}
$Samples=(Get-Item -LiteralPath $Samples).FullName
$root=Split-Path -Parent $PSScriptRoot
$package=Join-Path $root 'release\QuickLook.Plugin.Sai2-1.2.0.qlplugin'
$base=Join-Path $root ('fixture\host-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $base | Out-Null
if($LegacyFolder){
    $legacy=Join-Path $base 'baseline-1.0.0.qlplugin'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip=[IO.Compression.ZipFile]::Open($legacy,'Create')
    try{
        foreach($file in 'QuickLook.Plugin.Sai2.dll','QuickLook.Plugin.Metadata.config','SaiThumbs.dll','QuickLook.Common.dll'){
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $LegacyFolder $file),$file) | Out-Null
        }
    }finally{$zip.Dispose()}
}
if(!$LogsDir){$LogsDir=Join-Path $root 'logs'}
$logs=New-Item -ItemType Directory -Force -Path $LogsDir
New-Item -ItemType File -Path "$base\portable.lock" | Out-Null
Get-ChildItem -LiteralPath $QuickLookDir -File -Filter '*.dll' | Copy-Item -Destination $base
Copy-Item -LiteralPath "$QuickLookDir\QuickLook.exe","$QuickLookDir\QuickLook.Plugin\QuickLook.Plugin.PluginInstaller\QuickLook.Plugin.PluginInstaller.dll" -Destination $base
Copy-Item -LiteralPath "$QuickLookDir\QuickLook.exe.config" -Destination "$base\hostcheck.exe.config"
$csc=Get-ChildItem -Path 'C:\Program Files*\Microsoft Visual Studio\*\*\MSBuild\Current\Bin\Roslyn\csc.exe' -File | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
$fx=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
$refs=@('mscorlib','System','System.Core','System.Xaml','System.Xml','WindowsBase','PresentationCore','PresentationFramework') | ForEach-Object {"/r:$fx\$_.dll"}
& $csc /nologo /noconfig /nostdlib+ /langversion:latest /optimize+ /platform:x64 /target:exe "/out:$base\hostcheck.exe" @refs "/r:$base\QuickLook.Common.dll" "$PSScriptRoot\Host.cs"
if($LASTEXITCODE){throw 'Cannot compile host check'}
function Invoke-PortableCheck([string]$Label,[string[]]$Parameters){
    & "$base\hostcheck.exe" @Parameters | Tee-Object -FilePath (Join-Path $logs.FullName "$Label.txt")
    if($LASTEXITCODE){throw "Host test failed for $Label"}
}
$a1=Join-Path $Samples 'A01.sai2'
$panorama=Join-Path $Samples 'grid-10240x512.sai2'
$big=Join-Path $Samples 'grid-8192x4096.sai2'
Invoke-PortableCheck 'fresh' @('install',$package,'1.2.0')
Invoke-PortableCheck 'host-fresh' @($a1,$panorama,$big)
if($LegacyFolder){
    Invoke-PortableCheck 'rollback' @('install',$legacy,'1.0.0')
    Invoke-PortableCheck 'upgrade' @('install',$package,'1.2.0')
    Invoke-PortableCheck 'host-upgrade' @($a1,$panorama,$big)
}
if($PreviousPackage){
    $previous=(Get-Item -LiteralPath $PreviousPackage).FullName
    Invoke-PortableCheck 'previous' @('install',$previous,'1.1.0')
    Invoke-PortableCheck 'upgrade-110' @('install',$package,'1.2.0')
    Invoke-PortableCheck 'host-upgrade-110' @($a1,$panorama,$big)
}
foreach($f in 'QuickLook.Plugin.Sai2.dll','QuickLook.Plugin.Metadata.config','SaiThumbs.dll','THIRD-PARTY-NOTICES.txt'){
    $target=Join-Path $base "UserData\QuickLook.Plugin\QuickLook.Plugin.Sai2\$f"
    if((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath "$root\bin\$f").Hash){throw "Packaging mismatch for $f"}
}
Write-Output 'Installed bytes and build output match.'

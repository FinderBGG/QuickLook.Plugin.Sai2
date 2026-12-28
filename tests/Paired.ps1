[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Samples,[Parameter(Mandatory=$true)][string]$LegacyFolder,
    [string]$QuickLookDir=(Join-Path $env:LOCALAPPDATA 'Programs\QuickLook'))
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$base=Join-Path $root ('fixture\pair-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $base | Out-Null
$exe=Join-Path $base 'Paired.exe'
$csc=Get-ChildItem -Path 'C:\Program Files*\Microsoft Visual Studio\*\*\MSBuild\Current\Bin\Roslyn\csc.exe' -File | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
$fx=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
$refs=@('mscorlib','System','System.Core','System.Xaml','System.Xml','WindowsBase','PresentationCore','PresentationFramework') | ForEach-Object {"/r:$fx\$_.dll"}
& $csc /nologo /noconfig /nostdlib+ /langversion:latest /optimize+ /platform:x64 /target:exe "/out:$exe" @refs "/r:$QuickLookDir\QuickLook.Common.dll" "$PSScriptRoot\Paired.cs"
if($LASTEXITCODE){throw 'Compiler failed'}
foreach($ver in 'old','new'){
    $dest=New-Item -ItemType Directory -Path (Join-Path $base $ver)
    Get-ChildItem -LiteralPath $QuickLookDir -File -Filter '*.dll' | Where-Object {$_.Name -notlike 'QuickLook.Plugin.*' -and $_.Name -ne 'SaiThumbs.dll'} | Copy-Item -Destination $dest.FullName
    Copy-Item -LiteralPath $exe -Destination $dest.FullName
    Copy-Item -LiteralPath "$QuickLookDir\QuickLook.exe.config" -Destination "$($dest.FullName)\Paired.exe.config"
    New-Item -ItemType File -Path "$($dest.FullName)\portable.lock" | Out-Null
    if($ver -eq 'old'){Copy-Item -LiteralPath (Join-Path $LegacyFolder 'QuickLook.Plugin.Sai2.dll') -Destination $dest.FullName}
    else{Copy-Item -LiteralPath "$root\bin\QuickLook.Plugin.Sai2.dll","$root\bin\SaiThumbs.dll" -Destination $dest.FullName}
}
New-Item -ItemType Directory -Force -Path "$root\logs" | Out-Null
$csv=Join-Path $root 'logs\paired.csv'
'version,fixture,trial,prepare_ms,returned_ms,queued_ms,first_ms,ready_ms,before_mib,peak_mib,width,height' | Set-Content -LiteralPath $csv -Encoding ascii
$warm=Join-Path $Samples 'A01.sai2'
foreach($name in 'grid-2048x2048','grid-4096x4096','grid-8192x4096','grid-10240x512','grid-with-thumb'){
    foreach($ver in 'old','new'){
       $result=& "$base\$ver\Paired.exe" $warm (Join-Path $Samples "$name.sai2")
       if($LASTEXITCODE -or $result.Count -ne 5){throw "Failed paired test $name $ver"}
       $result | Add-Content -LiteralPath $csv -Encoding ascii
       Write-Output "$name $ver 5/5"
    }
}

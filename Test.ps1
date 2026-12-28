[CmdletBinding()]
param([string]$Samples,
      [string]$ReferenceManifest,
      [string]$LegacyFolder,
      [string]$PreviousPackage,
      [string]$QuickLookDir=(Join-Path $env:LOCALAPPDATA 'Programs\QuickLook'),
      [string]$Python='python')
$ErrorActionPreference='Stop'
if($Samples){$Samples=(Get-Item -LiteralPath $Samples).FullName}
if([bool]$Samples -ne [bool]$ReferenceManifest){throw 'Supply both -Samples and -ReferenceManifest, or neither.'}
$QuickLookDir=(Get-Item -LiteralPath $QuickLookDir).FullName
if($LegacyFolder){$LegacyFolder=(Get-Item -LiteralPath $LegacyFolder).FullName}
$tests=Join-Path $PSScriptRoot 'tests'
$base=Join-Path $PSScriptRoot ('fixture\test-'+[guid]::NewGuid().ToString('N'))
$images=(New-Item -ItemType Directory -Path "$base\samples").FullName
$runtime=(New-Item -ItemType Directory -Path "$base\runtime").FullName
$logRoot=if($Samples){"$PSScriptRoot\logs"}else{"$base\generated-logs"}
$logs=(New-Item -ItemType Directory -Path $logRoot -Force).FullName
# Do not generate data next to source artwork.
if($Samples){
    $manifest=Import-Csv -LiteralPath $ReferenceManifest | Sort-Object Name
    if(($manifest.Name -join ',') -ne 'A01.sai2,A02.sai2,A03.sai2,A04.sai2'){throw 'Expected four reference files A01 to A04'}
    $manifest.BGRA | Set-Content -LiteralPath "$images\reference.txt" -Encoding ascii
    $files=Get-ChildItem -LiteralPath $Samples -Filter '*.sai2' -File
    foreach($d in $manifest){
        $source=$files | Where-Object {$_.Length -eq [long]$d.Length -and (Get-FileHash -LiteralPath $_.FullName).Hash -eq $d.SHA256} | Select-Object -First 1
        if(!$source){throw "Missing source for $($d.Name). See tests\inputs.csv."}
        Copy-Item -LiteralPath $source.FullName -Destination (Join-Path $images $d.Name)
    }
    $scripts='Mosaic.py','Additional.py'
    $suites='images','legacy','alpha','ui','extended','dpi','language','stress'
}else{
    & $Python (Join-Path $tests 'Additional.py') $images --generated
    if($LASTEXITCODE){throw 'Generated fixture setup failed'}
    $scripts=@('Mosaic.py')
    Copy-Item -LiteralPath "$images\rgba-257x259.sai2" -Destination "$images\A02.sai2"
    $suites='legacy','alpha','rgba','ui','dpi','language','stress'
}
foreach($script in $scripts){
    & $Python (Join-Path $tests $script) $images
    if($LASTEXITCODE){throw "Fixture generation failed in $script"}
}
Get-ChildItem -LiteralPath $images -File | Sort-Object Name | ForEach-Object {
    [pscustomobject]@{Name=$_.Name;Length=$_.Length;SHA256=(Get-FileHash -LiteralPath $_.FullName).Hash}
} | Export-Csv -Path "$logs\fixtures.csv" -Encoding ascii
$csc=Get-ChildItem -Path 'C:\Program Files*\Microsoft Visual Studio\*\*\MSBuild\Current\Bin\Roslyn\csc.exe' -File | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
$pkg=& "$PSScriptRoot\Build.ps1" -QuickLookDir $QuickLookDir -Compiler $csc -Pack
Write-Output "Package SHA256 $($pkg.Hash)"
Get-ChildItem -LiteralPath $QuickLookDir -File -Filter '*.dll' | Where-Object {$_.Name -notlike 'QuickLook.Plugin.*' -and $_.Name -ne 'SaiThumbs.dll'} | Copy-Item -Destination $runtime
Copy-Item -LiteralPath "$QuickLookDir\QuickLook.exe.config" -Destination "$runtime\Sai2Regression.exe.config"
New-Item -Path "$runtime\portable.lock" -ItemType File | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot\bin\QuickLook.Plugin.Sai2.dll","$PSScriptRoot\bin\SaiThumbs.dll" -Destination $runtime
$fx=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
$refs=@('mscorlib','System','System.Core','System.Xaml','System.Xml','WindowsBase','PresentationCore','PresentationFramework','System.IO.Compression','System.IO.Compression.FileSystem') | ForEach-Object {"/r:$fx\$_.dll"}
$refs+="/r:$runtime\QuickLook.Plugin.Sai2.dll"
$refs+="/r:$runtime\QuickLook.Common.dll"
$sources='Regression.cs','LayerAndAlpha.cs','ViewportTests.cs','Extended.cs','Language.cs' | ForEach-Object {Join-Path $tests $_}
& $csc /nologo /utf8output /noconfig /nostdlib+ /langversion:latest /optimize+ /target:exe /platform:x64 "/out:$runtime\Sai2Regression.exe" @refs @sources
if($LASTEXITCODE){throw 'Cannot compile test runner'}
function Invoke-RegressionGroup([string]$Label,[string[]]$Parameters){
    & "$runtime\Sai2Regression.exe" @Parameters | Tee-Object -FilePath (Join-Path $logs "$Label.txt") | Where-Object {$_ -match '^(DONE|EXPORT|STRESS|.*Exception)'}
    if($LASTEXITCODE){throw "Failed $Label. See logs\$Label.txt"}
}
foreach($name in $suites){
    Invoke-RegressionGroup $name @($name,$images)
}
foreach($name in 'grid-2048x2048','grid-4096x4096','grid-8192x4096','grid-10240x512'){
    Invoke-RegressionGroup "export-$name" @('large',$images,$name)
}
& "$tests\PackageCycle.ps1" -QuickLookDir $QuickLookDir -Samples $images -LegacyFolder $LegacyFolder -PreviousPackage $PreviousPackage -LogsDir $logs
if($LegacyFolder -and $Samples){
    & "$tests\Paired.ps1" -QuickLookDir $QuickLookDir -Samples $images -LegacyFolder $LegacyFolder
}
Write-Output "Checks completed. Logs: $logs"

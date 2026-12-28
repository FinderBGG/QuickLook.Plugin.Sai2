[CmdletBinding()]
param([string]$QuickLookDir=(Join-Path $env:LOCALAPPDATA 'Programs\QuickLook'),[string]$Compiler,[switch]$Pack)
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot 'src'
$bin=Join-Path $PSScriptRoot 'bin'
$fx=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
if(!$Compiler){
 $Compiler=Get-ChildItem -Path 'C:\Program Files*\Microsoft Visual Studio\*\*\MSBuild\Current\Bin\Roslyn\csc.exe' -File | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if(!$Compiler -or !(Test-Path -LiteralPath "$fx\mscorlib.dll")){throw 'Requires Visual Studio 2022 Build Tools, Roslyn and .NET Framework 4.8 targeting pack.'}
New-Item -ItemType Directory -Path $bin -Force | Out-Null
$refs=@('mscorlib','System','System.Core','System.Xaml','System.Xml','WindowsBase','PresentationCore','PresentationFramework') | ForEach-Object {"/reference:$fx\$_.dll"}
$refs+="/reference:$QuickLookDir\QuickLook.Common.dll"
$files=@(Get-ChildItem -LiteralPath $src -File -Filter '*.cs' | Sort-Object Name | ForEach-Object {$_.FullName})
$plugin='QuickLook.Plugin.Sai2.dll'
$meta='QuickLook.Plugin.Metadata.config'
& $Compiler /nologo /noconfig /nostdlib+ /utf8output /deterministic+ /optimize+ /target:library /platform:x64 /langversion:latest /warn:4 /warnaserror+ "/out:$bin\$plugin" @refs @files
if($LASTEXITCODE -ne 0){throw 'Plugin compilation failed'}
Copy-Item -LiteralPath "$src\$meta" -Destination $bin -Force
$native=Join-Path $PSScriptRoot 'vendor\SaiThumbs.dll'
if ((Get-FileHash -LiteralPath $native).Hash -ne '25F56B9701FDFF5CAE833095ABA1FB4F6B74A6BD81C1C6E3CD6700C68B3D265B'){throw 'Unexpected thumbnail provider version'}
Copy-Item -LiteralPath $native -Destination $bin -Force
$notices='THIRD-PARTY-NOTICES.txt'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot $notices) -Destination $bin -Force
if($Pack){
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $out=New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot 'release')
    $package=Join-Path $out.FullName 'QuickLook.Plugin.Sai2-1.2.0.qlplugin'
    $temp=Join-Path $out.FullName ([guid]::NewGuid().ToString('N')+'.zip')
    $zip=[IO.Compression.ZipFile]::Open($temp,'Create')
    try {
        foreach($file in @($meta,$plugin,'SaiThumbs.dll',$notices)){
            $e=$zip.CreateEntry($file,[IO.Compression.CompressionLevel]::Optimal)
            $e.LastWriteTime=[DateTimeOffset]::new(2026,12,29,0,0,0,[TimeSpan]::Zero)
            $dest=$e.Open()
            try{
                $bytes=[IO.File]::ReadAllBytes("$bin\$file")
                $dest.Write($bytes,0,$bytes.Length)
            }finally{$dest.Dispose()}
        }
    }finally{$zip.Dispose()}
    Move-Item -LiteralPath $temp -Destination $package -Force
    Get-FileHash -LiteralPath $package
}

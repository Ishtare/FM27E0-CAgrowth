# Build the independent companion. Does not load the native plugin.
param([Parameter(Mandatory)][string]$OutputFolder,[string]$TestPluginFolder)
$ErrorActionPreference='Stop'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$dest=[IO.Directory]::CreateDirectory($OutputFolder).FullName
$common=@('-nologo','-optimize','-codepage:65001','-platform:x64','-r:System.Core.dll','-r:System.Drawing.dll','-r:System.Windows.Forms.dll',
    (Join-Path (Split-Path -Parent $PSScriptRoot) 'PositionFreeConfig.cs'),(Join-Path $PSScriptRoot 'PositionFreeManager.cs'))
if($TestPluginFolder){
    $test=Join-Path $dest ("check-"+[guid]::NewGuid().ToString('N')+'.exe')
    try{
        & $compiler -target:exe "-out:$test" -main:Fm24Editor.PositionFreeManagerTests @common (Join-Path $PSScriptRoot 'PositionFreeManagerTests.cs')
        if($LASTEXITCODE){throw 'Manager test compilation failed.'}
        & $test $TestPluginFolder
        if($LASTEXITCODE){throw 'Manager checks failed.'}
    }finally{if(Test-Path -LiteralPath $test){Remove-Item -LiteralPath $test}}
}
$exe=Join-Path $dest 'PositionFreeManager.exe'
$editor=Join-Path (Split-Path -Parent $PSScriptRoot) 'FmEditor.cs'
$version=[regex]::Match([IO.File]::ReadAllText($editor),'public const string Version = "(\d+\.\d+\.\d+)";').Groups[1].Value
if(!$version){throw 'Missing editor version.'}
$stamp=Join-Path $dest ('version-'+[guid]::NewGuid().ToString('N')+'.cs')
try{
    [IO.File]::WriteAllText($stamp,('[assembly:System.Reflection.AssemblyInformationalVersion("{0}")]' -f $version))
    & $compiler -target:winexe "-out:$exe" @common $stamp
    if($LASTEXITCODE){throw 'Manager compilation failed.'}
}finally{if(Test-Path -LiteralPath $stamp){Remove-Item -LiteralPath $stamp}}
Write-Output $exe

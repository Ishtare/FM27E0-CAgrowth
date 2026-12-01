$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

# Load the real package guards without running the release workflow.
$releaseScript = Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts/release.ps1'
$parseErrors = $null
$releaseAst = [System.Management.Automation.Language.Parser]::ParseFile($releaseScript,[ref]$null,[ref]$parseErrors)
if ($parseErrors.Count -ne 0) { throw 'Release script could not be parsed.' }
$guardFunctions = @('Assert-SourcePrivacy','Get-PackageHashes','Read-ZipHashes','Get-SafeFiles','Get-Sha256')
$guardVariables = @('personalRuntimePath','privacyPatterns','binaryPathPattern','utf8')
foreach ($statement in $releaseAst.EndBlock.Statements) {
    if (($statement -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $statement.Name -in $guardFunctions) -or
        ($statement -is [System.Management.Automation.Language.AssignmentStatementAst] -and
         $statement.Left -is [System.Management.Automation.Language.VariableExpressionAst] -and
         $statement.Left.VariablePath.UserPath -in $guardVariables)) {
        . ([scriptblock]::Create($statement.Extent.Text))
    }
}

$assertions = 0
function Assert-Isolation([bool]$Condition,[string]$Message) {
    if (-not $Condition) { throw $Message }
    $script:assertions++
}

function Assert-Excluded([scriptblock]$Action,[string]$Expected) {
    $rejected = $false
    try { $null = & $Action }
    catch {
        if ($_.Exception.Message -notlike ('*'+$Expected+'*')) { throw }
        $rejected = $true
    }
    Assert-Isolation $rejected "The release guard permitted $relative."
}

function New-FixtureZip([string]$Path,[string]$Entry,[string]$Content='offline fixture') {
    $zip = [IO.Compression.ZipFile]::Open($Path,[IO.Compression.ZipArchiveMode]::Create)
    try {
        $writer = [IO.StreamWriter]::new($zip.CreateEntry($Entry).Open())
        try { $writer.Write($Content) } finally { $writer.Dispose() }
    } finally { $zip.Dispose() }
}

$temp = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).ProviderPath
$fixture = New-Item -ItemType Directory -Path (Join-Path $temp ('fm27-release-isolation-'+[Guid]::NewGuid().ToString('N')))
try {
    $package = New-Item -ItemType Directory -Path (Join-Path $fixture.FullName 'package')
    $exeName = 'editor.exe'
    [IO.File]::WriteAllText((Join-Path $package.FullName $exeName),'offline build fixture')
    $publicFile = 'role-sample.xml'
    [IO.File]::WriteAllText((Join-Path $package.FullName $publicFile),'<public/>')
    Assert-SourcePrivacy $package.FullName @($publicFile)
    Assert-Isolation ((Get-PackageHashes $package.FullName $exeName).Count -eq 2) 'Public XML unexpectedly fails the package guard.'
    $publicZip = Join-Path $fixture.FullName 'public.zip'
    New-FixtureZip $publicZip "package/$publicFile"
    Assert-Isolation ((Read-ZipHashes $publicZip 'package/').ContainsKey($publicFile)) 'Public XML is accepted inside the share ZIP.'

    $index = 0
    foreach ($relative in @('attribute-optimizer-presets.xml','attribute-optimizer-presets.xml.lock',
        'attribute-optimizer-presets.xml.abcd.tmp','nested/example.fm27-attribute-preset.xml',
        'nested/example.fm27-attribute-preset.xml.abcd.tmp','nested/EXAMPLE.FM27-ATTRIBUTE-PRESET.XML.lock',
        'growth-preferences.xml','growth-preferences.xml.lock','growth-preferences.xml.abcd.tmp')) {
        $index++
        $private = Join-Path $package.FullName $relative
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $private))
        [IO.File]::WriteAllText($private,'private fixture')
        Assert-Excluded { Assert-SourcePrivacy $package.FullName @($relative) } 'runtime or generated file'
        Assert-Excluded { Get-PackageHashes $package.FullName $exeName } 'Unexpected runtime or empty file'
        $sourceZip = Join-Path $fixture.FullName "source-$index.zip"
        New-FixtureZip $sourceZip $relative
        Assert-Excluded { Read-ZipHashes $sourceZip } 'Unexpected personal configuration in a public ZIP'
        $shareZip = Join-Path $fixture.FullName "share-$index.zip"
        New-FixtureZip $shareZip "package/$relative"
        Assert-Excluded { Read-ZipHashes $shareZip 'package/' } 'Unexpected personal configuration in a public ZIP'
        Remove-Item -LiteralPath $private
    }

    $v2 = '<AttributeOptimizerPresets version="2"><Preset name="Weight test" mode="weighted" floor="6" strategy="smooth"><Attribute index="2" weight="8.5"/><Attribute index="7" weight="0"/></Preset></AttributeOptimizerPresets>'
    foreach ($relative in @('attribute-optimizer-presets.xml','nested/weighted.fm27-attribute-preset.xml')) {
        $index++
        $private = Join-Path $package.FullName $relative
        [IO.File]::WriteAllText($private,$v2)
        Assert-Excluded { Assert-SourcePrivacy $package.FullName @($relative) } 'runtime or generated file'
        Assert-Excluded { Get-PackageHashes $package.FullName $exeName } 'Unexpected runtime or empty file'
        $sourceZip = Join-Path $fixture.FullName "source-$index.zip"
        New-FixtureZip $sourceZip $relative $v2
        Assert-Excluded { Read-ZipHashes $sourceZip } 'Unexpected personal configuration in a public ZIP'
        $shareZip = Join-Path $fixture.FullName "share-$index.zip"
        New-FixtureZip $shareZip "package/$relative" $v2
        Assert-Excluded { Read-ZipHashes $shareZip 'package/' } 'Unexpected personal configuration in a public ZIP'
        Remove-Item -LiteralPath $private
    }
} finally {
    $item = Get-Item -LiteralPath $fixture.FullName
    $resolved = (Resolve-Path -LiteralPath $item.FullName).ProviderPath
    if ($resolved -ne $fixture.FullName -or $item.Parent.FullName.TrimEnd('\','/') -ne $temp.TrimEnd('\','/') -or
        ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Release test cleanup path changed.'
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
Write-Output "Release isolation: $assertions assertions passed."

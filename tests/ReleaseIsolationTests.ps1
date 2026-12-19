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

    # Exercise the publisher in a disposable project. No network, repository or login is used.
    $stub=Join-Path $fixture.FullName 'source/scripts'
    [void][IO.Directory]::CreateDirectory($stub)
    $publisher=Join-Path $stub 'publish-github.ps1'
    $scriptText=[IO.File]::ReadAllText((Join-Path (Split-Path -Parent $releaseScript) 'publish-github.ps1'))
    [IO.File]::WriteAllText($publisher,$scriptText.Replace('git -C $source','Invoke-FakeGit -C $source').Replace('Invoke-RestMethod','Invoke-FakeApi'),[Text.UTF8Encoding]::new($true))
    $releaseDir=Join-Path $fixture.FullName 'FM27E0-CAgrowth-releases'
    [void][IO.Directory]::CreateDirectory($releaseDir)
    $zipName='FM27E0-CAgrowth-v1.2.3.zip'
    Copy-Item -LiteralPath $publicZip -Destination (Join-Path $releaseDir $zipName)
    $fixtureHash=(Get-FileHash -LiteralPath $publicZip).Hash
    $copyPath=Join-Path $fixture.FullName 'GitHub Release-1.2.3.txt'
    [IO.File]::WriteAllLines((Join-Path $fixture.FullName 'source/论坛首楼文案-1.2.3.txt'),@('FM27E0 v1.2.3','更新说明','【使用与反馈】','论坛内容'))
    $fake=@{calls=0;uploads=0;published=0;failure='';release=$null}
    function Invoke-FakeGit {
        $script:LASTEXITCODE=0
        switch ($args[2]) {
            'rev-parse' { 'examplecommit' }
            'remote' { 'https://github.com/Ishtare/FM27E0-CAgrowth.git' }
            'branch' { 'main' }
            'credential' { $fake.calls++; 'password='+'fixture' }
            '-c' { $fake.calls++ }
            'status' {}
            'ls-files' {}
            default { throw 'Unexpected git command' }
        }
    }
    function Invoke-FakeApi($Uri,$Headers,$MaximumRedirection,$TimeoutSec,$Method,$Body,$ContentType) {
        $fake.calls++
        $base='https://api.github.com/repos/Ishtare/FM27E0-CAgrowth'
        if ($Uri -eq $base) { return @{full_name='Ishtare/FM27E0-CAgrowth';permissions=@{push=$true}} }
        if ($Uri -like "$base/git/ref/*") { return @{object=@{sha='examplecommit'}} }
        if ($Uri -like "$base/actions/*") {
            $outcome=if ($fake.failure -eq 'ci') {'failure'} else {'success'}
            return @{workflow_runs=@(
                [pscustomobject]@{head_branch='main';head_sha='examplecommit';status='completed';conclusion='success'}
                [pscustomobject]@{head_branch='v1.2.3';head_sha='examplecommit';status='completed';conclusion=$outcome}
            )}
        }
        if ($Uri -eq "$base/releases/latest") {return @{tag_name='v1.2.2'}}
        if ($Uri -eq "$base/releases?per_page=100") {return $fake.release}
        if ($Uri -eq "$base/releases" -and $Method -eq 'POST') {
            $draft=[Text.Encoding]::UTF8.GetString($Body) | ConvertFrom-Json
            if (!$draft.draft -or $draft.body -notmatch '更新说明' -or $draft.body -match '论坛内容') {throw 'Bad draft'}
            $fake.release=@{id=123;assets=@();draft=$true;name=$draft.name;body=$draft.body;tag_name=$draft.tag_name}
        } elseif ($Uri -eq "https://uploads.github.com/repos/Ishtare/FM27E0-CAgrowth/releases/123/assets?name=$zipName") {
            $fake.uploads++
            $item=@{name=$zipName;size=$Body.Length;digest="sha256:$fixtureHash";state='uploaded'}
            if ($fake.failure -eq 'hash') { $item.digest='bad' }
            $fake.release.assets=@($item)
            return $item
        } elseif ($Uri -eq "$base/releases/123" -and $Method -eq 'PATCH') {
            $fake.published++
            $fake.release.draft=$false
        } elseif ($Uri -notin @("$base/releases/123","$base/releases/tags/v1.2.3")) {throw "Unexpected URL $Uri"}
        return $fake.release
    }
    $null=& $publisher -Version 1.2.3 -ExpectedSha256 $fixtureHash -DryRun
    Assert-Isolation ($fake.calls -eq 0 -and !(Test-Path -LiteralPath $copyPath)) 'Dry run must remain offline.'
    Assert-Excluded { & $publisher -Version 1.2.3 -ExpectedSha256 ('0'*64) } 'ZIP changed'
    $fake.failure='ci'
    Assert-Excluded { & $publisher -Version 1.2.3 -ExpectedSha256 $fixtureHash } 'GitHub build failed'
    Assert-Isolation (!$fake.release) 'Failed CI must not create a draft.'
    $fake.failure='hash'
    Assert-Excluded { & $publisher -Version 1.2.3 -ExpectedSha256 $fixtureHash } 'attachment verification failed'
    Assert-Isolation ($fake.published -eq 0 -and $fake.release.draft) 'Unverified assets must remain private.'
    $fake.failure=''; $fake.release.assets=@()
    $null=& $publisher -Version 1.2.3 -ExpectedSha256 $fixtureHash
    $null=& $publisher -Version 1.2.3 -ExpectedSha256 $fixtureHash
    Assert-Isolation ($fake.published -eq 1 -and $fake.uploads -eq 2) 'Retries must not duplicate assets or releases.'

    $index = 0
    foreach ($relative in @('attribute-optimizer-presets.xml','attribute-optimizer-presets.xml.lock',
        'scout-workbench.xml','scout-workbench.xml.lock','nested/scout-workbench.xml.abc.tmp',
        'scout-workspaces/_career.xml','scout-workspaces/_career.xml.lock','nested/scout-workspaces/_other.xml.abc.tmp',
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

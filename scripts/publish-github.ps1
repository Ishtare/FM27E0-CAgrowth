#requires -Version 5.1
# Publish a checked local release to the project's fixed GitHub destination.
# Modified 2026-12-16. GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedSha256,
    [switch]$DryRun
)
$ErrorActionPreference='Stop'
$repo='Ishtare/FM27E0-CAgrowth'
$api="https://api.github.com/repos/$repo"
$tag="v$Version"
$source=Split-Path -Parent $PSScriptRoot
$root=Split-Path -Parent $source
$asset="FM27E0-CAgrowth-$tag.zip"
$path=Join-Path $root "FM27E0-CAgrowth-releases/$asset"
$notes=Join-Path $root "GitHub Release-$Version.txt"
$auth=@{Accept='application/vnd.github+json';'User-Agent'='FM27E0-CAgrowth-Publisher'}

function Invoke-PublishGit {
    & git -C $source @args
    if ($LASTEXITCODE -ne 0) { throw 'Git command failed. Check your GitHub sign-in and branch.' }
}
function Invoke-ReleaseApi([string]$Suffix,[string]$Method='GET',$Data=$null) {
    $request=@{Uri="$api/$Suffix";Headers=$auth;Method=$Method;MaximumRedirection=0;TimeoutSec=60}
    if ($null -ne $Data) {
        $request.Body=[Text.Encoding]::UTF8.GetBytes(($Data | ConvertTo-Json -Compress))
        $request.ContentType='application/json; charset=utf-8'
    }
    Invoke-RestMethod @request
}
function Assert-UploadedAsset($Item) {
    if ($Item.name -cne $asset -or $Item.state -ne 'uploaded' -or $Item.size -ne $bytes.Length -or
        $Item.digest -ne "sha256:$ExpectedSha256") { throw 'GitHub attachment verification failed. No asset was replaced.' }
}

$commit=Invoke-PublishGit rev-parse "refs/tags/$tag"
if ($commit -cne (Invoke-PublishGit rev-parse refs/heads/main) -or
    (Invoke-PublishGit branch --show-current) -cne 'main' -or
    (Invoke-PublishGit remote get-url --push --all origin) -cne "https://github.com/$repo.git" -or
    @(Invoke-PublishGit remote get-url --push --all origin).Count -ne 1) {
    throw 'Require a local main release tag and the project origin.'
}
if ((Invoke-PublishGit status --porcelain --untracked-files=all)) { throw 'Commit local changes first.' }
if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected ZIP link.' }
$bytes=[IO.File]::ReadAllBytes($path)
$sha=[Security.Cryptography.SHA256]::Create()
try { $digest=[BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','') } finally { $sha.Dispose() }
if (!$bytes.Length -or $digest -ne $ExpectedSha256) { throw 'ZIP changed since local verification.' }
# Only use the reviewed, tracked notes. Never publish untracked personal notes from the outer folder.
$forum="论坛首楼文案-$Version.txt"
$null=Invoke-PublishGit ls-files --error-unmatch -- $forum
$text=[IO.File]::ReadAllText((Join-Path $source $forum)).Trim() -replace '\r\n',"`n"
$parts=$text -split "`n",2
if ($parts.Count -ne 2 -or !$parts[0].Contains($tag) -or !$parts[1].Trim()) { throw 'Check the tracked release notes.' }
$title="FM27E0-CAgrowth $tag"
$body=($parts[1] -split '【使用与反馈】',2)[0].Trim()
if (!$body) { throw 'Missing release summary.' }
$body+="`n`n请下载 $asset 并完整解压，保留 third-party 文件夹。修改前请备份存档。包内含使用说明、校验清单、许可证及对应源码。"
$publicText=$title+"`n`n"+$body
if (Test-Path -LiteralPath $notes) {
    if (([IO.File]::ReadAllText($notes).Trim() -replace '\r\n',"`n") -cne $publicText) { throw 'Different GitHub notes already exist. Check before publishing.' }
} elseif (!$DryRun) {
    [IO.File]::WriteAllText($notes,$publicText.Replace("`n",[Environment]::NewLine),[Text.UTF8Encoding]::new($true))
}
Write-Output "GitHub $repo main $commit $tag $asset SHA256=$digest"
if ($DryRun) { Write-Output $publicText; Write-Output 'Offline preview only.'; return }

try {
    # Use Git's normal login for this HTTPS repository only. Never log or persist the result.
    $login=@('protocol=https','host=github.com',"path=$repo.git",'') | git -C $source credential fill
    $line=$login | Where-Object { $_ -clike 'password=*' } | Select-Object -First 1
    if ($LASTEXITCODE -ne 0 -or !$line) { throw 'Sign in to GitHub using Git Credential Manager.' }
    $auth.Authorization='Bearer '+$line.Substring(9)
    $login=$line=$null
    $info=Invoke-RestMethod -Uri $api -Headers $auth -MaximumRedirection 0 -TimeoutSec 45
    if ($info.full_name -cne $repo -or !$info.permissions.push) { throw 'Missing GitHub release access.' }
    $latest=Invoke-ReleaseApi 'releases/latest'
    if ($latest.tag_name -match '^v(\d+\.\d+\.\d+)$' -and [version]$Matches[1] -gt [version]$Version) {
        throw 'Refusing to replace a newer release.'
    }
    Invoke-PublishGit -c push.followTags=false push --atomic origin "refs/heads/main:refs/heads/main" "refs/tags/${tag}:refs/tags/$tag"
    foreach ($ref in @('heads/main',"tags/$tag")) {
        if ((Invoke-ReleaseApi "git/ref/$ref").object.sha -cne $commit) { throw "Unexpected remote revision $ref" }
    }
    $deadline=[DateTime]::UtcNow.AddMinutes(10)
    do {
        $runs=@((Invoke-ReleaseApi "actions/workflows/build.yml/runs?head_sha=$commit&event=push").workflow_runs |
            Where-Object { $_.head_sha -ceq $commit -and $_.head_branch -in @('main',$tag) })
        if ($runs | Where-Object { $_.status -eq 'completed' -and $_.conclusion -ne 'success' }) { throw 'GitHub build failed.' }
        if ('main' -in $runs.head_branch -and $tag -in $runs.head_branch -and
            !($runs | Where-Object { $_.conclusion -ne 'success' })) { break }
        if ([DateTime]::UtcNow -gt $deadline) { throw 'CI still pending. Retry publication once checks pass.' }
        Start-Sleep -Seconds 10
    } while ($true)

    $found=@((Invoke-ReleaseApi 'releases?per_page=100') | Where-Object { $_.tag_name -ceq $tag })
    if ($found.Count -gt 1) { throw 'Multiple releases share this tag.' }
    if (!$found.Count) {
        $release=Invoke-ReleaseApi 'releases' 'POST' @{tag_name=$tag;name=$title;body=$body;draft=$true;prerelease=$false;target_commitish=$commit}
    } else { $release=$found[0] }
    if ($release.name -cne $title -or ($release.body.Trim() -replace '\r\n',"`n") -cne $body -or
        $release.prerelease -or $release.tag_name -cne $tag -or $release.assets.Count -gt 1) { throw 'Existing release differs. Review it manually.' }
    $id=[long]$release.id
    if (!$release.assets.Count -and $release.draft) {
        $url="https://uploads.github.com/repos/$repo/releases/$id/assets?name=$asset"
        $uploaded=Invoke-RestMethod -Uri $url -Method Post -Headers $auth -MaximumRedirection 0 -TimeoutSec 300 -Body $bytes -ContentType 'application/zip'
        Assert-UploadedAsset $uploaded
    } else { Assert-UploadedAsset $release.assets[0] }
    if ($release.draft) {
        $check=Invoke-ReleaseApi "releases/$id"
        if (!$check.draft -or $check.assets.Count -ne 1 -or $check.tag_name -cne $tag -or
            $check.name -cne $title -or ($check.body.Trim() -replace '\r\n',"`n") -cne $body -or
            (Invoke-ReleaseApi "git/ref/tags/$tag").object.sha -cne $commit) { throw 'Draft changed during upload.' }
        Assert-UploadedAsset $check.assets[0]
        $release=Invoke-ReleaseApi "releases/$id" 'PATCH' @{draft=$false;make_latest='true'}
    }
    $public=Invoke-ReleaseApi "releases/tags/$tag"
    if ($public.draft -or $public.id -ne $id -or $public.assets.Count -ne 1) { throw 'Check public release.' }
    Assert-UploadedAsset $public.assets[0]
    Write-Output $public.html_url
    Write-Output $public.assets[0].browser_download_url
} finally {
    $auth.Clear()
    $login=$line=$null
}

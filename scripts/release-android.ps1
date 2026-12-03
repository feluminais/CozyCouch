<#
.SYNOPSIS
    Builds the signed release APKs of the Android app under a new version, commits that version and tags it.

.DESCRIPTION
    Refuses to run when the working tree has uncommitted changes, so the APKs always match a commit, and when the tag
    for the next version already exists. Then:

    1. Runs qualityCheck (detekt, Android lint, the unit tests).
    2. Raises versionCode by one and the patch of versionName by one in android/app/version.properties.
    3. Runs :app:assembleRelease. When the build fails, the old numbers go back and nothing is committed.
    4. Copies the arm64-v8a APK to reelcabin-<version>.apk and the armeabi-v7a one to
       reelcabin-<version>-armeabi-v7a.apk at the repository root, which git ignores.
    5. Commits the new numbers as "chore(release): android <version> (versionCode <n>)".
    6. Tags that commit android-v<version> (annotated). The Android app has its own version and its own GitHub
       releases, apart from the desktop app's.

    It pushes nothing and makes no GitHub release: it ends by naming the two files and the tag to publish.

    Signing needs RELEASE_KEYSTORE_PATH, RELEASE_STORE_PASSWORD, RELEASE_KEY_ALIAS and RELEASE_KEY_PASSWORD, in
    android/local.properties or as environment variables of the same names. Without them assembleRelease fails.
#>

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$android = Join-Path $root 'android'
$versionFile = Join-Path $android 'app/version.properties'
$apks = Join-Path $android 'app/build/outputs/apk/release'
$gradlew = if ($IsLinux -or $IsMacOS) { './gradlew' } else { '.\gradlew.bat' }
$utf8 = New-Object System.Text.UTF8Encoding $false

function Invoke-Gradle([string[]]$Tasks) {
    Push-Location -LiteralPath $android
    try {
        & $gradlew @Tasks
        if ($LASTEXITCODE -ne 0) { throw "Gradle failed: $($Tasks -join ' ')" }
    }
    finally {
        Pop-Location
    }
}

# The text of version.properties with both numbers raised, and the new numbers.
function Step-Version([string]$Text) {
    $code = [regex]::Match($Text, '(?m)^versionCode=(\d+)\r?$')
    $name = [regex]::Match($Text, '(?m)^versionName=(\d+)\.(\d+)\.(\d+)\r?$')
    if (-not $code.Success -or -not $name.Success) {
        throw "android/app/version.properties needs a versionCode=<n> line and a versionName=<major>.<minor>.<patch> line."
    }
    $newCode = [int]$code.Groups[1].Value + 1
    $newName = '{0}.{1}.{2}' -f $name.Groups[1].Value, $name.Groups[2].Value, ([int]$name.Groups[3].Value + 1)
    $raised = [regex]::Replace($Text, '(?m)^versionCode=\d+(?=\r?$)', "versionCode=$newCode")
    $raised = [regex]::Replace($raised, '(?m)^versionName=[\d.]+(?=\r?$)', "versionName=$newName")
    [pscustomobject]@{ Text = $raised; Code = $newCode; Name = $newName }
}

Push-Location -LiteralPath $root
try {

$dirty = git status --porcelain --untracked-files=all
if ($LASTEXITCODE -ne 0) { throw 'git status failed.' }
if ($dirty) { throw "The working tree has uncommitted changes. Commit or stash them first:`n$($dirty -join "`n")" }

$old = [System.IO.File]::ReadAllText($versionFile)
$new = Step-Version $old
$tag = "android-v$($new.Name)"
git rev-parse --quiet --verify "refs/tags/$tag" | Out-Null
if ($LASTEXITCODE -eq 0) { throw "The tag $tag already exists. Raise the version in android/app/version.properties past it first." }

Invoke-Gradle 'qualityCheck'

[System.IO.File]::WriteAllText($versionFile, $new.Text, $utf8)
Write-Host "Building $($new.Name) (versionCode $($new.Code))"

$built = $false
try {
    # An APK left from an earlier build must not be copied under the new name.
    if (Test-Path -LiteralPath $apks) { Remove-Item -LiteralPath $apks -Recurse -Force }
    Invoke-Gradle ':app:assembleRelease'
    $built = $true
}
finally {
    # Also when the build is stopped with Ctrl+C: no APK carries the new numbers, so they are free to use again.
    if (-not $built) {
        [System.IO.File]::WriteAllText($versionFile, $old, $utf8)
        Write-Host "Put back the old version in android/app/version.properties."
    }
}

$kept = "android/app/version.properties is left at $($new.Name) (versionCode $($new.Code)), which the built APKs carry. Commit it, or revert it and delete those APKs."
$copies = @(
    @{ From = 'app-arm64-v8a-release.apk'; To = "reelcabin-$($new.Name).apk" },
    @{ From = 'app-armeabi-v7a-release.apk'; To = "reelcabin-$($new.Name)-armeabi-v7a.apk" }
)
$written = foreach ($copy in $copies) {
    $from = Join-Path $apks $copy.From
    $to = Join-Path $root $copy.To
    try {
        if (-not (Test-Path -LiteralPath $from)) { throw "The build wrote no $($copy.From)." }
        Copy-Item -LiteralPath $from -Destination $to -Force
    }
    catch {
        throw "Copying $($copy.From) failed: $($_.Exception.Message) $kept"
    }
    $to
}

git commit -m "chore(release): android $($new.Name) (versionCode $($new.Code))" -- $versionFile
if ($LASTEXITCODE -ne 0) { throw "git commit failed. $kept" }
git tag -a $tag -m "Android $($new.Name) (versionCode $($new.Code))"
if ($LASTEXITCODE -ne 0) { throw "Tagging $tag failed. The version is committed; tag that commit by hand." }

Write-Host ''
Write-Host "To publish, push the commit and the tag $tag, and attach these files to a GitHub release on that tag:"
foreach ($file in $written) {
    $megabytes = [math]::Round((Get-Item -LiteralPath $file).Length / 1MB, 1)
    Write-Host "  $file ($megabytes MB)"
}

}
finally {
    Pop-Location
}

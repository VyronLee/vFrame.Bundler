param(
    [string]$Unity = 'C:/Program Files/Unity/Hub/Editor/2022.3.62f3/Editor/Unity.exe',
    [string]$OutputRoot = (Join-Path ([IO.Path]::GetTempPath()) ('vframe-sbp-assembly-gate-' + [guid]::NewGuid().ToString('N'))),
    [switch]$RunTests
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$fixture = Join-Path $PSScriptRoot 'fixture'
if (!(Test-Path $Unity)) { throw "Unity is not installed: $Unity" }
if (Test-Path $OutputRoot) { throw "Fresh-project gate requires a new output directory: $OutputRoot" }
New-Item -ItemType Directory -Path $OutputRoot | Out-Null
$OutputRoot = (Resolve-Path $OutputRoot).Path
$version = (Get-Item $Unity).VersionInfo.ProductVersion.Split('_')[0]
$revision = & git -C $repo rev-parse HEAD
$hashes = Get-ChildItem "$repo/Assets/vFrame.Bundler", $PSScriptRoot -File -Recurse |
    Where-Object { $_.Extension -in @('.cs', '.asmdef', '.ps1') } | ForEach-Object {
        @{ file = [IO.Path]::GetRelativePath($repo, $_.FullName); sha256 = (Get-FileHash $_.FullName -Algorithm SHA256).Hash }
    }
$results = @()
foreach ($state in @('absent', 'present')) {
    $project = Join-Path $OutputRoot $state
    New-Item -ItemType Directory -Path "$project/Assets/Editor", "$project/Packages", "$project/ProjectSettings" | Out-Null
    Copy-Item "$repo/Assets/vFrame.Bundler" "$project/Assets/vFrame.Bundler" -Recurse
    $optional = "$project/Assets/vFrame.Bundler/Editor/SBP"
    New-Item -ItemType Directory -Path $optional -Force | Out-Null
    Copy-Item "$fixture/OptionalAssemblyMarker.cs" $optional
    Copy-Item "$fixture/AssemblyGate.cs" "$project/Assets/Editor"
    $manifest = Get-Content "$repo/Packages/manifest.json" -Raw | ConvertFrom-Json
    # Keep required modules/UI/tests, not IDE or navigation packages tied to the repository's Editor version.
    foreach ($property in @($manifest.dependencies.PSObject.Properties)) {
        if ($property.Name -notmatch '^com\.unity\.modules\.' -and
            $property.Name -notin @('com.unity.ugui', 'com.unity.test-framework')) {
            $manifest.dependencies.PSObject.Properties.Remove($property.Name)
        }
    }
    if ($state -eq 'present') {
        $manifest.dependencies | Add-Member -NotePropertyName 'com.unity.scriptablebuildpipeline' -NotePropertyValue '1.20.1'
    }
    $manifest | ConvertTo-Json -Depth 10 | Set-Content "$project/Packages/manifest.json" -Encoding UTF8
    "m_EditorVersion: $version" | Set-Content "$project/ProjectSettings/ProjectVersion.txt" -Encoding UTF8
    $log = Join-Path $project 'import.log'
    $arguments = @('-batchmode', '-nographics', '-quit', '-projectPath', "`"$project`"",
        '-executeMethod', 'vFrame.Bundler.AssemblyGate.AssemblyGate.Run',
        '-sbpExpected', $state, '-logFile', "`"$log`"")
    $command = "`"$Unity`" " + ($arguments -join ' ')
    $command | Set-Content "$project/command.txt" -Encoding UTF8
    Write-Output "Running $state gate: $project"
    $process = Start-Process -FilePath $Unity -ArgumentList $arguments -PassThru -Wait
    $observation = $null
    if (Test-Path "$project/gate-result.json") {
        $observation = Get-Content "$project/gate-result.json" -Raw | ConvertFrom-Json
    }
    $passed = $process.ExitCode -eq 0 -and $null -ne $observation -and $observation.passed
    $tests = $null
    if ($passed -and $RunTests) {
        $testArgs = @('-batchmode', '-nographics', '-quit', '-projectPath', "`"$project`"",
            '-executeMethod', 'vFrame.Bundler.TestRunner.Editor.HeadlessTestRunner.RunAllEditMode',
            '-logFile', "`"$project/tests.log`"")
        $testCommand = "`"$Unity`" " + ($testArgs -join ' ')
        $testCommand | Set-Content "$project/test-command.txt" -Encoding UTF8
        $testProcess = Start-Process -FilePath $Unity -ArgumentList $testArgs -PassThru -Wait
        $xmlPath = "$project/TestResults/headless-editmode-results.xml"
        if (!(Test-Path $xmlPath)) {
            $passed = $false
            $tests = @{ exitCode = $testProcess.ExitCode; error = 'No test result XML'; command = $testCommand }
        } else {
            [xml]$xml = Get-Content $xmlPath -Raw
            $counts = $xml.'test-results'.assembly
            $passed = $testProcess.ExitCode -eq 0 -and [int]$counts.failed -eq 0 -and [int]$counts.passed -gt 0 -and [int]$counts.inconclusive -eq 0
            $tests = @{ exitCode = $testProcess.ExitCode; passed = [int]$counts.passed; failed = [int]$counts.failed
                skipped = [int]$counts.skipped; inconclusive = [int]$counts.inconclusive; command = $testCommand; result = $xmlPath }
        }
    }
    $results += [pscustomobject]@{
        state = $state; exitCode = $process.ExitCode; passed = $passed
        observation = $observation; project = $project; command = $command; tests = $tests
    }
    $results | ConvertTo-Json -Depth 10 | Set-Content "$OutputRoot/results.json" -Encoding UTF8
    Write-Output "State=$state ExitCode=$($process.ExitCode) Passed=$passed"
}
@{ sourceRevision = $revision; sourceHashes = $hashes; unity = $Unity; results = $results } |
    ConvertTo-Json -Depth 10 | Set-Content "$OutputRoot/evidence.json" -Encoding UTF8
Write-Output "Evidence: $OutputRoot/evidence.json"
if (@($results | Where-Object { !$_.passed }).Count -gt 0) { exit 1 }
exit 0

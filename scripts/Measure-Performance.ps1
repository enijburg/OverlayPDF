#requires -Version 7.0
[CmdletBinding()]
param(
    [int[]] $SectionCounts = @(1, 10, 100),
    [ValidateRange(1, 100)][int] $Iterations = 5,
    [switch] $SkipBuild
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($SectionCounts.Count -eq 0 -or ($SectionCounts | Where-Object { $_ -lt 1 -or $_ -gt 1000 })) {
    throw 'Section counts must be between 1 and 1000.'
}
$root = Split-Path -Parent $PSScriptRoot
$report = Join-Path $root ('artifacts/performance/' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $report -Force | Out-Null
$results = [System.Collections.Generic.List[object]]::new()
Push-Location $root
try {
    if (-not $SkipBuild) {
        & dotnet build src/OverlayPDF/OverlayPDF.csproj -c Release
        if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
    }
    $dll = Join-Path $root 'src/OverlayPDF/bin/Release/net11.0/OverlayPDF.dll'
    if (-not (Test-Path $dll)) { throw "Release executable not found: $dll" }
    $revision = & git rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot identify revision.' }
    $sdk = & dotnet --version
    if ($LASTEXITCODE -ne 0) { throw 'Cannot identify SDK.' }

    foreach ($sections in ($SectionCounts | Sort-Object -Unique)) {
        $input = Join-Path $report "markdown-$sections.md"
        $output = Join-Path $report "markdown-${sections}_no-template.pdf"
        $markdown = [System.Text.StringBuilder]::new()
        for ($i = 1; $i -le $sections; $i++) {
            if ($i -gt 1) { [void] $markdown.AppendLine("----`n") }
            [void] $markdown.AppendLine("# Section $i`n")
            [void] $markdown.AppendLine("This is deterministic benchmark content for document rendering, text layout and bookmarks.`n")
            [void] $markdown.AppendLine("| Key | Value |`n| --- | --- |`n| Section | $i |`n")
        }
        [IO.File]::WriteAllText($input, $markdown.ToString())

        # One unmeasured process warms OS filesystem caches; every sample is a fresh CLI process.
        & dotnet $dll --no-template $input 2>&1 | Set-Content (Join-Path $report "markdown-$sections-warmup.log")
        if ($LASTEXITCODE -ne 0) { throw "Warm-up failed for $sections sections." }

        $samples = [System.Collections.Generic.List[double]]::new()
        for ($iteration = 1; $iteration -le $Iterations; $iteration++) {
            $watch = [Diagnostics.Stopwatch]::StartNew()
            & dotnet $dll --no-template $input 2>&1 | Set-Content (Join-Path $report "markdown-$sections-$iteration.log")
            $exitCode = $LASTEXITCODE
            $watch.Stop()
            if ($exitCode -ne 0 -or -not (Test-Path $output) -or (Get-Item $output).Length -le 0) {
                throw "Rendering failed for $sections sections, iteration $iteration."
            }
            $samples.Add($watch.Elapsed.TotalMilliseconds)
        }
        $ordered = @($samples | Sort-Object)
        $middle = [int] [Math]::Floor($ordered.Count / 2)
        $median = if ($ordered.Count % 2 -eq 0) { ($ordered[$middle - 1] + $ordered[$middle]) / 2 } else { $ordered[$middle] }
        $result = [ordered] @{
            requestedSections = $sections
            iterations = $Iterations
            inputBytes = (Get-Item $input).Length
            outputBytes = (Get-Item $output).Length
            minimumMilliseconds = $ordered[0]
            medianMilliseconds = $median
            maximumMilliseconds = $ordered[-1]
            samplesMilliseconds = @($samples)
        }
        $results.Add($result)
        Write-Host ("{0} sections: median {1:F1} ms, PDF {2} bytes" -f $sections, $median, $result.outputBytes)
    }

    [ordered] @{
        revision = $revision
        sdk = $sdk
        measurement = 'End-to-end CLI subprocess elapsed time including startup, rendering, file I/O and publication after one cache warm-up.'
        scenarios = @($results)
    } | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $report 'summary.json')
    Write-Host "Performance reports: $report"
}
finally { Pop-Location }

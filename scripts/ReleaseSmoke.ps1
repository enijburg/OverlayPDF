# Invokes only the supplied native apphost or temporary .NET tool shim.
function Invoke-OverlayPdfReleaseSmoke {
    param([string] $Executable, [string] $Version, [string] $WorkingDirectory)

    New-Item -ItemType Directory -Path $WorkingDirectory | Out-Null
    Push-Location $WorkingDirectory
    try {
        $actualVersion = @(& $Executable --version)
        if ($LASTEXITCODE -ne 0 -or ($actualVersion -join "`n").Trim() -cne $Version) {
            throw "Incorrect CLI version from '$Executable': $($actualVersion -join ' ')"
        }
        $help = @(& $Executable --help)
        if ($LASTEXITCODE -ne 0 -or ($help -join "`n") -notmatch '--validate-templates') {
            throw "CLI help failed: $Executable"
        }
        & $Executable --list-templates
        if ($LASTEXITCODE -ne 0) { throw 'Installed template catalog failed.' }
        & $Executable --validate-templates --no-template
        if ($LASTEXITCODE -ne 0) { throw 'Installed standalone template validation failed.' }

        @'
{
  "PdfOverlayOptions": {
    "no_template": {
      "DefaultFontFamily": "Helvetica",
      "FirstPageTopMarginPoints": 90,
      "FirstPageBottomMarginPoints": 54,
      "AddPageNumbers": true,
      "NumberFirstPage": true
    },
    "smoke": {
      "TemplateDirectory": ".",
      "FirstPageTemplate": "stationery.pdf",
      "ContinuationPageTemplate": "stationery.pdf",
      "DefaultFontFamily": "Helvetica",
      "FirstPageTopMarginPoints": 100,
      "FirstPageBottomMarginPoints": 54,
      "MarkdownLayout": { "StylesheetPath": "layout.css" }
    }
  }
}
'@ | Set-Content -LiteralPath 'settings.json' -Encoding utf8
        '# Release smoke test' | Set-Content -LiteralPath 'report.md' -Encoding utf8
        '# Stationery' | Set-Content -LiteralPath 'stationery.md' -Encoding utf8
        'h1 { color: #17365d; }' | Set-Content -LiteralPath 'layout.css' -Encoding utf8

        & $Executable --no-template --config settings.json --no-overwrite -o stationery.pdf stationery.md
        if ($LASTEXITCODE -ne 0) { throw 'Stationery generation failed.' }
        & $Executable --validate-templates --config settings.json
        if ($LASTEXITCODE -ne 0) { throw 'Explicit template preflight failed.' }
        & $Executable --no-template --config settings.json --no-overwrite -o report.pdf report.md
        if ($LASTEXITCODE -ne 0) { throw 'Standalone rendering failed.' }
        & $Executable --template smoke --config settings.json --no-overwrite -o branded.pdf report.md
        if ($LASTEXITCODE -ne 0) { throw 'Branded rendering failed.' }
        & $Executable --template smoke --config settings.json --no-overwrite -o stamped.pdf report.pdf
        if ($LASTEXITCODE -ne 0) { throw 'Existing PDF stamping failed.' }
        & $Executable --compose --no-template --config settings.json --no-overwrite -o composed.pdf report.md report.pdf
        if ($LASTEXITCODE -ne 0) { throw 'Document composition failed.' }

        $hash = (Get-FileHash -LiteralPath 'report.pdf' -Algorithm SHA256).Hash
        & $Executable --no-template --config settings.json --no-overwrite -o report.pdf report.md
        if ($LASTEXITCODE -ne 6 -or (Get-FileHash -LiteralPath 'report.pdf' -Algorithm SHA256).Hash -cne $hash) {
            throw 'The installed CLI did not enforce no-overwrite publication.'
        }
        foreach ($name in @('stationery.pdf', 'report.pdf', 'branded.pdf', 'stamped.pdf', 'composed.pdf')) {
            $stream = [IO.File]::OpenRead((Join-Path $WorkingDirectory $name))
            try {
                $prefix = [byte[]]::new(5)
                $stream.ReadExactly($prefix, 0, $prefix.Length)
                if ([Text.Encoding]::ASCII.GetString($prefix) -cne '%PDF-') {
                    throw "Invalid generated PDF: $name"
                }
            }
            finally { $stream.Dispose() }
        }
        Write-Host "Installed CLI smoke test: PASSED ($Executable)"
    }
    finally { Pop-Location }
}

param([switch]$Test, [switch]$Release)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot -StackName HHKBBuild
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (!(Test-Path -LiteralPath $compiler)) {
        $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    }
    if (!(Test-Path -LiteralPath $compiler)) { throw 'The .NET Framework C# compiler was not found.' }
    # Keep release builds separate from the running app and its local settings.
    $output = if ($Release) { 'obj\release' } else { 'bin\1.3' }
    $null = New-Item -ItemType Directory -Path $output, obj -Force
    $app = Join-Path $output 'HHKBLayers.exe'
    $common = @('/nologo', '/codepage:65001', '/platform:anycpu', '/optimize+', '/warnaserror+', '/win32manifest:app.manifest')
    $wpf = Join-Path (Split-Path -Parent $compiler) 'WPF'
    $common += @("/r:$wpf\UIAutomationClient.dll", "/r:$wpf\UIAutomationTypes.dll", "/r:$wpf\WindowsBase.dll")
    & $compiler @common /t:exe /out:obj\Checks.exe /main:HHKB.Checks src\*.cs tests\Checks.cs
    if ($LASTEXITCODE) { throw 'Check build failed.' }
    & .\obj\Checks.exe --icon
    if ($LASTEXITCODE) { throw 'Icon generation failed.' }
    & $compiler @common /t:winexe "/out:$app" /win32icon:obj\App.ico src\*.cs
    if ($LASTEXITCODE) { throw 'App build failed.' }
    if ($Test -or $Release) {
        & .\obj\Checks.exe
        if ($LASTEXITCODE) { throw 'Checks failed.' }
    }
    Write-Output "Built $app"
    if ($Release) {
        Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
        $null = New-Item -ItemType Directory -Path dist -Force
        $zipName = 'HHKB-Layers-Windows.zip'
        $zipPath = Join-Path $PSScriptRoot "dist\$zipName"
        $files = [ordered]@{
            'HHKBLayers.exe' = $app
            'layers.xml' = 'obj\Workflowy.xml'
            'README.md' = 'README.md'
        }
        Get-ChildItem -File -LiteralPath docs -Filter '*.png' | ForEach-Object {
            $files["docs/$($_.Name)"] = $_.FullName
        }
        # Absolute paths avoid the different working directories of .NET and PowerShell.
        $stream = [System.IO.File]::Create($zipPath)
        try {
            $zip = [System.IO.Compression.ZipArchive]::new($stream, [System.IO.Compression.ZipArchiveMode]::Create)
            try {
                foreach ($entry in $files.GetEnumerator()) {
                    $path = (Resolve-Path -LiteralPath $entry.Value).Path
                    $null = [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $path, $entry.Key)
                }
            } finally { $zip.Dispose() }
        } finally { $stream.Dispose() }

        $archive = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
        try {
            if ($archive.Entries.Count -ne $files.Count) { throw 'Unexpected ZIP contents.' }
            foreach ($entry in $files.GetEnumerator()) {
                $content = $archive.GetEntry($entry.Key).Open()
                try {
                    if ((Get-FileHash -InputStream $content).Hash -ne (Get-FileHash -LiteralPath $entry.Value).Hash) {
                        throw "ZIP verification failed for $($entry.Key)."
                    }
                } finally { $content.Dispose() }
            }
        } finally { $archive.Dispose() }
        $digest = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
        [System.IO.File]::WriteAllText("$zipPath.sha256", "$digest  $zipName`n", [System.Text.Encoding]::ASCII)
        Write-Output "Verified $zipPath (SHA256 $digest)"
    }
}
finally { Pop-Location -StackName HHKBBuild }

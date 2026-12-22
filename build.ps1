param([string]$Destination = (Join-Path $PSScriptRoot 'dist'))

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$project = $PSScriptRoot
$source = Join-Path $project 'src'
$build = Join-Path $project 'build'
$upstream = Join-Path $build 'upstream'
$output = Join-Path $Destination 'TrayVitals'
$notice = Join-Path $output 'Licenses'
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    throw 'The Windows x64 .NET Framework compiler is required.'
}

New-Item -ItemType Directory -Force $build,$upstream,$output,$notice | Out-Null
$release = 'v0.9.6'
$archive = Join-Path $upstream 'LibreHardwareMonitor.zip'
if (!(Test-Path -LiteralPath $archive)) {
    $download = "$archive.download"
    Invoke-WebRequest "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/$release/LibreHardwareMonitor.zip" -UseBasicParsing -OutFile $download
    Move-Item -LiteralPath $download -Destination $archive
}
$expected = '086d9f1b5a99e643edc2cfaaac16051685b551e4c5ac0b32a57c58c0e529c001'
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) {
    throw 'LibreHardwareMonitor archive hash mismatch.'
}
Expand-Archive -LiteralPath $archive -DestinationPath $upstream -Force

$libraries = @(
    'LibreHardwareMonitorLib', 'BlackSharp.Core', 'DiskInfoToolkit', 'HidSharp',
    'RAMSPDToolkit-NDD', 'System.Buffers', 'System.Memory', 'System.Numerics.Vectors',
    'System.Runtime.CompilerServices.Unsafe'
)
foreach ($library in $libraries) {
    Copy-Item -LiteralPath (Join-Path $upstream "$library.dll") -Destination $output
}

$licenseCache = Join-Path $upstream 'Licenses'
New-Item -ItemType Directory -Force $licenseCache | Out-Null
foreach ($name in @('LICENSE', 'THIRD-PARTY-NOTICES.txt')) {
    $cached = Join-Path $licenseCache $name
    if (!(Test-Path -LiteralPath $cached)) {
        Invoke-WebRequest "https://raw.githubusercontent.com/LibreHardwareMonitor/LibreHardwareMonitor/$release/$name" -UseBasicParsing -OutFile $cached
    }
    Copy-Item -LiteralPath $cached -Destination $notice
}
Get-ChildItem -LiteralPath (Join-Path $project 'licenses') -File | Copy-Item -Destination $notice

# Store the tray mark as a PNG-backed ICO at common Windows icon sizes.
Add-Type -AssemblyName System.Drawing
$images = @()
foreach ($size in @(16, 32, 48)) {
    $bitmap = New-Object Drawing.Bitmap($size, $size)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.ScaleTransform($size / 32.0, $size / 32.0)
    $fill = New-Object Drawing.SolidBrush([Drawing.Color]::FromArgb(24, 37, 45))
    $graphics.FillEllipse($fill, 0, 0, 32, 32)
    $ink = New-Object Drawing.Pen([Drawing.Color]::FromArgb(119, 231, 195), 2.4)
    $ink.StartCap = $ink.EndCap = [Drawing.Drawing2D.LineCap]::Round
    $ink.LineJoin = [Drawing.Drawing2D.LineJoin]::Round
    $points = [Drawing.PointF[]]@(
        [Drawing.PointF]::new(5, 17), [Drawing.PointF]::new(10, 17),
        [Drawing.PointF]::new(14, 9), [Drawing.PointF]::new(18, 23),
        [Drawing.PointF]::new(22, 15), [Drawing.PointF]::new(27, 15)
    )
    $graphics.DrawLines($ink, $points)
    $stream = New-Object IO.MemoryStream
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    $images += @{ Size = $size; Bytes = $stream.ToArray() }
    $stream.Dispose()
    $ink.Dispose()
    $fill.Dispose()
    $graphics.Dispose()
    $bitmap.Dispose()
}
$icon = Join-Path $build 'Pulse.ico'
$writer = [IO.BinaryWriter]::new([IO.File]::Create($icon))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($entry in $images) {
        $writer.Write([byte]$entry.Size)
        $writer.Write([byte]$entry.Size)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$entry.Bytes.Length)
        $writer.Write([uint32]$offset)
        $offset += $entry.Bytes.Length
    }
    foreach ($entry in $images) { $writer.Write([byte[]]$entry.Bytes) }
}
finally { $writer.Dispose() }

$app = Join-Path $output 'TrayVitals.exe'
$manifest = Join-Path $source 'app.manifest'
$sensorAssembly = Join-Path $output 'LibreHardwareMonitorLib.dll'
$references = @('WindowsBase', 'PresentationCore', 'PresentationFramework', 'System.Xaml') | ForEach-Object {
    if ($_ -eq 'System.Xaml') { "/reference:$framework\$_.dll" }
    else { "/reference:$framework\WPF\$_.dll" }
}
$inputs = Get-ChildItem -LiteralPath $source -Filter '*.cs' | Select-Object -ExpandProperty FullName
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$app" "/win32icon:$icon" `
    "/win32manifest:$manifest" "/reference:$sensorAssembly" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
    @references @inputs
if ($LASTEXITCODE -ne 0) { throw "TrayVitals build failed with exit code $LASTEXITCODE." }

Copy-Item -LiteralPath (Join-Path $source 'TrayVitals.exe.config') -Destination $output
Copy-Item -LiteralPath (Join-Path $project 'README.md') -Destination $output
$screenshots = Join-Path $output 'docs'
New-Item -ItemType Directory -Force $screenshots | Out-Null
Get-ChildItem -LiteralPath (Join-Path $project 'docs') -Filter '*.png' -File | Copy-Item -Destination $screenshots
$package = Join-Path $Destination 'TrayVitals-win-x64.zip'
Compress-Archive -LiteralPath $output -DestinationPath $package -Force
Write-Output $app
Write-Output $package

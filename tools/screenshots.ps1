# English 1920x1080 screenshots on invented hardware -> docs\screenshots (README and the website).
# Usage:  .\build.ps1 -Out dist -Test ; .\tools\screenshots.ps1
param([string]$Out = 'docs\screenshots')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root 'obj\FoxideDisk.test.exe'
$dir = if ([IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path $root $Out }
New-Item -ItemType Directory -Force $dir | Out-Null
$env:FH_DATA_DIR = Join-Path $root 'obj\shots-data'          # never the settings of the installed program
$env:FH_HOME_SENSORS = 'gpu|gpu0.temp;;gpu|gpu0.power;;gpu|gpu0.clock;;ram|ram.used'
New-Item -ItemType Directory -Force $env:FH_DATA_DIR | Out-Null
# name, section, tab, disk, wait ms, scroll
$shots = @(
    @('01-home',        'home',    -1, -1, 5500, 0),
    @('02-disk-health', 'disk',     1,  0,  900, 0),
    @('03-disk-speed',  'disk',     2,  0,  900, 0),
    @('04-disk-wipe',   'disk',     3,  3,  900, 0),
    @('05-cpu-stress',  'cpu',     -1, -1, 1500, 0),
    @('06-gpu-stress',  'gpu',     -1, -1, 2500, 290),
    @('07-fan-curves',  'cooling', -1, -1, 4500, 334),
    @('08-lighting',    'light',   -1, -1, 1500, 0)
)
foreach ($s in $shots) {                                     # one at a time: parallel runs may come out blank
    $png = Join-Path $dir ($s[0] + '.png')
    $a = '--shot', "`"$png`"", $s[1], $s[2], 2, $s[3], 720, $s[4], '--demo', '--w=1280', '--h=720', '--scale=1.5', '--lang=en'
    if ($s[5]) { $a += "--scroll=$($s[5])" }
    $p = Start-Process $exe $a -PassThru -Wait
    if ($p.ExitCode) { throw "$($s[0]): exit code $($p.ExitCode)" }
}
Add-Type -AssemblyName System.Drawing
Get-ChildItem $dir -Filter *.png | ForEach-Object { $i = [Drawing.Image]::FromFile($_.FullName); '{0}  {1}x{2}  {3} KB' -f $_.Name, $i.Width, $i.Height, [math]::Round($_.Length / 1KB); $i.Dispose() }

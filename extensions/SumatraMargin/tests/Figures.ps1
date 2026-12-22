# Renders synthetic local links without opening a reader window. The expected
# boxes are in PDF points, including the visible axes and panel labels.
$ErrorActionPreference='Stop'
$root=Split-Path -LiteralPath $PSScriptRoot
$tool=Join-Path $env:ProgramFiles 'SumatraPDF\sumatrapdf-tool.exe'
$scriptFile=Join-Path $root 'ui\figure-preview.js'
$sample=Join-Path $root 'examples\Figure-hover.pdf'
$layouts=Join-Path $PSScriptRoot 'Figure-layouts.pdf'
Add-Type -AssemblyName System.Drawing

function Read-FigureResult([string]$Pdf,[int]$X,[int]$Y,[string]$Mode='label'){
    $si=[Diagnostics.ProcessStartInfo]::new($tool,('run "'+$scriptFile+'" "'+$Pdf+'" 1 '+$X+' '+$Y+' 700 560 '+$Mode))
    $si.UseShellExecute=$false
    $si.CreateNoWindow=$true
    $si.RedirectStandardError=$true
    $si.RedirectStandardOutput=$true
    $process=[Diagnostics.Process]::Start($si)
    $buffer=[IO.MemoryStream]::new()
    try {
        $err=$process.StandardError.ReadToEndAsync()
        $read=$process.StandardOutput.BaseStream.CopyToAsync($buffer)
        if(!$process.WaitForExit(8500)){throw "Render timeout at $X,$Y"}
        $read.GetAwaiter().GetResult() | Out-Null
        if($process.ExitCode -ne 0){throw $err.Result}
        $bytes=$buffer.ToArray()
        $n=[Array]::IndexOf($bytes,[byte]137)
        if($n -lt 0 -and [Text.Encoding]::UTF8.GetString($bytes).Trim() -eq 'null'){return $null}
        if($n -le 0 -or $n -gt 1024){throw "Missing PNG at $X,$Y"}
        $png=[IO.MemoryStream]::new($bytes,$n,$bytes.Length-$n,$false)
        $bitmap=[Drawing.Image]::FromStream($png)
        try{
            if($bitmap.Width -lt 60 -or $bitmap.Height -lt 30 -or $bitmap.Width -gt 701 -or $bitmap.Height -gt 561){
                throw "Unexpected PNG size for $X,$Y"
            }
        }finally{$bitmap.Dispose();$png.Dispose()}
        return [Text.Encoding]::UTF8.GetString($bytes,0,$n) | ConvertFrom-Json
    }finally{
        if(!$process.HasExited){$process.Kill()}
        $process.Dispose()
        $buffer.Dispose()
    }
}
function Assert-FigureRegion($Result,[string]$Figure,[int]$Page,[double[]]$Box,[double]$Tolerance=8){
    if(!$Result -or $Result.number -cne $Figure -or $Result.to -ne $Page -or $Result.crop.Count -ne 4){
        throw "Missing or wrong target for Figure $Figure"
    }
    for($k=0;$k -lt 4;$k++){
        if([math]::Abs($Result.crop[$k]-$Box[$k]) -gt $Tolerance){
            throw "Bad Figure $Figure crop [$($Result.crop -join ', ')]"
        }
    }
}
$style=[IO.File]::ReadAllText((Join-Path $root 'ui\figures.json'))|ConvertFrom-Json
if($style.display -notin @('image','label','caption')){throw 'Invalid display preference'}
Assert-FigureRegion (Read-FigureResult $sample 113 225) '1.3' 2 @(44,143,476,296)
Assert-FigureRegion (Read-FigureResult $sample 113 361 'image') '1.4' 2 @(44,367,476,520)
Assert-FigureRegion (Read-FigureResult $sample 113 225 'caption') '1.3' 2 @(44,143,476,324)
if(Read-FigureResult $sample 110 455){throw 'Unexpected preview on ordinary text'}
# Each callout on page one advances by 31 points. A null item marks an
# equation, a bibliography reference or an unmatched figure number.
$checks=@(
    @('1.3',2,42,161,558,307),
    @('1.4',2,42,425,558,578),
    @('2',3,40,174,277,346),
    @('3',3,316,174,558,346),
    @('4',4,46,116,552,289),
    @('S5',4,42,411,280,554),
    @('6',5,52,191,273,351),
    @('7',5,299,432,551,591),
    @('8',6,42,200,556,364),
    @('9',6,115,470,485,633),
    @('10',7,42,223,558,501),
    $null,$null,$null,
    @('11',8,40,116,272,345),
    @('12',8,321,116,551,254),
    @('13',9,45,112,553,469),
    @('14',10,45,122,551,264),
    @('15',10,42,421,551,565),
    @('16',11,316,218,552,399)
)
for($i=0;$i -lt $checks.Count;$i++){
    $result=Read-FigureResult $layouts 153 (115+31*$i)
    $expected=$checks[$i]
    if(!$expected){
        if($result){throw "False positive for callout $i"}
    }else{
        Assert-FigureRegion $result $expected[0] $expected[1] $expected[2..5]
    }
}
'PASS linked figures, caption modes, columns, raster, vector, multi-panel, and negative controls'

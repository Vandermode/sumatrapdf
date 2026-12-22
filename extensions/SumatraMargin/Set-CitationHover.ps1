# Enable SumatraPDF's native reference popup without installing the companion.
[CmdletBinding(SupportsShouldProcess=$true)]
param(
    [ValidateRange(-1,60000)][int]$Delay=300,
    [switch]$IfDisabled
)
$ErrorActionPreference='Stop'
$path=Join-Path $env:LOCALAPPDATA 'SumatraPDF\SumatraPDF-settings.txt'
if(!(Test-Path -LiteralPath $path -PathType Leaf)){throw 'Open the installed SumatraPDF reader once before changing its preferences.'}
if((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected settings link.'}
$previous=[IO.File]::ReadAllBytes($path)
$encoding=New-Object Text.UTF8Encoding($false,$true)
# Preserve the original BOM and all line endings, even in a mixed file.
$body=$encoding.GetString($previous)
$matchesFound=[regex]::Matches($body,'(?m)^(?:\uFEFF)?CitationHoverDelay[ \t]*=[ \t]*(?<value>-?\d+)[ \t]*(?=\r?$)')
if($matchesFound.Count -ne 1){throw 'Expected one CitationHoverDelay setting. Check the SumatraPDF version and profile.'}
$number=$matchesFound[0].Groups['value']
$old=[int]$number.Value
if($Delay -ge 0 -and $body -match '(?m)^DisableLinks[ \t]*=[ \t]*true[ \t]*\r?$'){
    Write-Warning 'Document links are disabled. The link preference has been left unchanged.'
}
if($old -eq $Delay -or ($IfDisabled -and $old -ge 0)){
    Write-Output "CitationHoverDelay = $old (unchanged)"
    return
}
if(!$PSCmdlet.ShouldProcess($path,"Set CitationHoverDelay from $old to $Delay")){return}
$updated=$body.Remove($number.Index,$number.Length).Insert($number.Index,[string]$Delay)
$next=$encoding.GetBytes($updated)
$backupDir=Join-Path $env:LOCALAPPDATA 'SumatraPDF-Backups'
if(!(Test-Path -LiteralPath $backupDir -PathType Container)){New-Item -ItemType Directory -Path $backupDir |Out-Null}
if((Get-Item -LiteralPath $backupDir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected backup link.'}
$stamp=[DateTime]::Now.ToString('yyyyMMdd-HHmmss-fff')
$backup=Join-Path $backupDir ("before-citation-hover-$stamp.txt")
$tmp=Join-Path (Split-Path -LiteralPath $path) ([IO.Path]::GetRandomFileName())
$tempFile=[IO.File]::Open($tmp,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
try {
    try {$tempFile.Write($next,0,$next.Length)} finally {$tempFile.Dispose()}
    if(![Linq.Enumerable]::SequenceEqual([byte[]]$previous,[IO.File]::ReadAllBytes($path))){throw 'Settings changed during the update. Retry when the reader is idle.'}
    [IO.File]::Replace($tmp,$path,$backup)
    if(![Linq.Enumerable]::SequenceEqual([byte[]]$previous,[IO.File]::ReadAllBytes($backup))){throw "Settings changed during the update. Check $backup"}
    if(![Linq.Enumerable]::SequenceEqual([byte[]]$next,[IO.File]::ReadAllBytes($path))){throw "Reader updated settings again. Verify the delay. Backup is at $backup"}
} finally {
    if([IO.File]::Exists($tmp)){[IO.File]::Delete($tmp)}
}
Write-Output "CitationHoverDelay = $Delay (was $old)"
Write-Output "Verified original settings in $backup"

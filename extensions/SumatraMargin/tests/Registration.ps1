$ErrorActionPreference='Stop'
$priorProfile=$env:LOCALAPPDATA
$root=Split-Path -LiteralPath $PSScriptRoot
if(!(Test-Path -LiteralPath (Join-Path $root 'Margin.exe'))){throw 'Run build.ps1 before testing.'}
try {
$env:LOCALAPPDATA=Join-Path (Join-Path $root 'out') ('t-'+[IO.Path]::GetRandomFileName())
$p=Join-Path $env:LOCALAPPDATA 'SumatraPDF'
New-Item -ItemType Directory -Path $p -Force |Out-Null
$t=Join-Path $p 'SumatraPDF-settings.txt'
$scriptFile=Join-Path $root 'Integrate.ps1'
$hover=Join-Path $root 'Set-CitationHover.ps1'
$nl=[Environment]::NewLine
$sample=@'
UiLanguage = cn
CitationHoverDelay = -1
DisableLinks = false
ShowMenubarWithTabs = true
ToolbarSize = 18
TabWidth = 300
TabsEqualWidth = true
Scrollbars = windows
Theme = Light
LastLightTheme = Light
SelectionHandlers [
	[
		Name = Existing Selection
		Key = Alt + C
		Exe = c:\abc.exe
	]
]
ExternalViewers [
	[
		Name = Existing Viewer
		CommandLine = c:\read.exe
	]
]
Shortcuts [
	[
		Cmd = CmdToggleSidebar
		Name = sidebar
		Key = Alt + 9
	]
]
Themes [
	[
		Name = Existing Reader
		ColorizeControls = false
	]
]
FixedPageUI [
	Grayscale = false
	TextColor = #000000
	BackgroundColor = #ffffff
	SelectionColor = #f5fc0c
	WindowMargin = 2 4 2 4
	PageSpacing = 4 4
	PageGrid [
		Width = 72
		Height = 72
	]
]
Other = 42
'@
foreach($bom in @($true,$false)){
    $sample=[regex]::Replace($sample,'\r?\n',$nl)
    if(!$bom){$sample=$sample.Replace($nl,[string][char]10)}
    [IO.File]::WriteAllText($t,$sample,[Text.UTF8Encoding]::new($bom))
    $origin=(Get-FileHash $t).Hash
    & $hover -IfDisabled |Out-Null
    $preview=[IO.File]::ReadAllText($t)
    if($preview -cne $sample.Replace('CitationHoverDelay = -1','CitationHoverDelay = 300')){throw 'Unexpected hover setting change'}
    & $hover -Delay 525 |Out-Null
    & $hover -IfDisabled |Out-Null
    if([IO.File]::ReadAllText($t) -cne $sample.Replace('CitationHoverDelay = -1','CitationHoverDelay = 525')){throw 'Custom delay was lost'}
    & $hover -Delay -1 |Out-Null
    if((Get-FileHash $t).Hash -ne $origin){throw 'Hover setting was not restored byte for byte'}
    Write-Output "PASS citation hover, custom delay and restore, BOM=$bom"
    & $scriptFile -Mode Enable |Out-Null
    $modern=(Get-FileHash $t).Hash
    $applied=[IO.File]::ReadAllText($t)
    if(!$applied.Contains('UiLanguage = en') -or !$applied.Contains('Key = Ctrl + J') -or !$applied.Contains('Name = Add to chat') -or !$applied.Contains('ToolbarText = Pages')){throw 'Missing registration'}
    if($modern -eq $origin){throw 'No changes'}
    & $scriptFile -Mode Enable |Out-Null
    if($modern -ne (Get-FileHash $t).Hash){throw 'Not idempotent'}
    & $scriptFile -Mode ApplyStyle -Palette Dark |Out-Null
    if([IO.File]::ReadAllText($t) -notmatch '(?m)^Theme = Margin Dark\r?$'){throw 'Dark not active'}
    & $scriptFile -Mode RestoreStyle |Out-Null
    $clean=[IO.File]::ReadAllText($t)
    if($clean.Contains('Margin Dark') -or !$clean.Contains('Margin.exe') -or !$clean.Contains('Existing Reader')){throw 'Independent theme removal failed'}
    & $scriptFile -Mode ApplyStyle |Out-Null
    if($modern -ne (Get-FileHash $t).Hash){throw 'Apply theme again failed'}
    & $scriptFile -Mode DisableAI |Out-Null
    $noai=[IO.File]::ReadAllText($t)
    if(!$noai.Contains('Margin Dark') -or $noai.Contains('--open') -or $noai.Contains('--quote') -or !$noai.Contains('--pages')){throw 'Independent AI removal failed'}
    & $scriptFile -Mode Disable |Out-Null
    if($origin -ne (Get-FileHash $t).Hash){throw 'Restore not byte-exact'}
    "PASS independent reader theme + AI, matching hash, BOM=$bom"
}
} finally {
    $env:LOCALAPPDATA=$priorProfile
}

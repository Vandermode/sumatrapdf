param(
    [ValidateSet('Enable','Disable','Sample','ApplyStyle','RestoreStyle','EnableAI','DisableAI')][string]$Mode='Enable',
    [string]$SampleExe,[string]$SamplePath,
    [ValidateSet('Default','Light','Dark')][string]$Palette='Default',
    [switch]$Plain,[switch]$Check
)
$ErrorActionPreference='Stop'
$reader=Join-Path $env:LOCALAPPDATA 'SumatraPDF\SumatraPDF-settings.txt'
$exe=Join-Path $PSScriptRoot 'Margin.exe'
$nl=[Environment]::NewLine
$encoding=New-Object Text.UTF8Encoding($false,$true)
if ($Mode -eq 'Sample') {
    $exe=$SampleExe
    $text="UiLanguage = cn$nl"+"UseTabs = false$nl"+"ShowCaption = true$nl"+"ShowMenubar = true$nl"+"SelectionToolbar = true$nl"+"RestoreSession = false$nl"+"CheckForUpdates = false$nl"+"RememberOpenedFiles = false$nl"+"AIChatSidebarDx = 432$nl"+"ExternalViewers [$nl]$nl"+"SelectionHandlers [$nl]$nl"
    $text+="Shortcuts [$nl]$nl"+"Themes [$nl]$nl"+"FixedPageUI [$nl]$nl"
} else {
    if(-not (Test-Path -LiteralPath $reader -PathType Leaf)){throw 'Cannot locate SumatraPDF-settings.txt.'}
    $src=Get-Item -LiteralPath $reader -Force
    if($src.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected settings link.'}
    $old=[IO.File]::ReadAllBytes($reader)
    $hasBom=$old.Length -gt 3 -and $old[0] -eq 239 -and $old[1] -eq 187 -and $old[2] -eq 191
    $encoding=New-Object Text.UTF8Encoding($hasBom,$true)
    $text=[IO.File]::ReadAllText($reader,$encoding)
    if(-not $text.Contains($nl)){$nl=[string][char]10}
}
if($Mode -in @('Enable','EnableAI','Sample') -and -not (Test-Path -LiteralPath $exe -PathType Leaf)){throw "Missing file $exe"}
$before=$text
$quoteLabel='Add to chat'
$panelLabel='Ask Codex'
$paths='(?:'+[regex]::Escape($exe)+'|'+[regex]::Escape((Join-Path $env:LOCALAPPDATA 'Programs\SumatraMargin\Margin.exe'))+')'
$rules=[ordered]@{
  'SelectionHandlers'=@(
    ('Name = '+$quoteLabel),
    'Key = Alt + Q',
    ('Exe = "'+$exe+'" --quote "$'+'{selectionfile}" "%1" %p'),
    ('SelectToolbarNameOrSvg = '+$quoteLabel)
  )
  'ExternalViewers'=@(
    ('CommandLine = "'+$exe+'" --open "%1" %p'),
    ('Name = '+$panelLabel),
    'Filter = *.pdf',
    'Key = Ctrl + J',
    ('ToolbarText = '+$panelLabel)
  )
}
foreach ($name in $rules.Keys){
    if($Mode -in @('ApplyStyle','RestoreStyle')){break}
    $pattern='(?ms)^'+$name+'[ \t]*\[[ \t]*\r?\n(?<entries>.*?)^\][ \t]*(?=\r?$)'
    $blocks=[regex]::Matches($text,$pattern)
    if ($blocks.Count -ne 1){throw "Unexpected section: $name"}
    $group=$blocks[0].Groups['entries']
    $entries=$group.Value
    $ours='(?ms)^[ \t]+\[[ \t]*\r?\n(?:(?!^[ \t]+\]).)*?^[ \t]+(?:Exe|CommandLine) = "'+$paths+'" --(?:quote|open|pages) [^\r\n]*\r?\n(?:(?!^[ \t]+\]).)*?^[ \t]+\][ \t]*\r?\n'
    if($Mode -eq 'DisableAI'){$ours=$ours.Replace('quote|open|pages','quote|open')}
    $clean=[regex]::Replace($entries,$ours,'')
    if ($Mode -notin @('Disable','DisableAI')){
        $keys=($rules[$name]|Where-Object {$_ -like 'Key = *'}) -replace '\s+',''
        if(($clean -replace '\s+','') -match [regex]::Escape($keys)){throw 'Shortcut already in use.'}
        $lines=@("	[") + @($rules[$name] | ForEach-Object {"		"+$_}) + @("	]")
        $clean=$clean+($lines -join $nl)+$nl
        if($name -eq 'ExternalViewers'){
            $pages=@("	[",('		CommandLine = "'+$exe+'" --pages "%1" %p'),'		Name = Toggle page previews','		Filter = *.pdf','		ToolbarText = Pages',"	]")
            $clean+=($pages -join $nl)+$nl
        }
    }
    $text=$text.Remove($group.Index,$group.Length).Insert($group.Index,$clean)
}
if(!$Plain -and $Mode -notin @('EnableAI','DisableAI')){
    . (Join-Path $PSScriptRoot 'ReaderStyle.ps1')
    $state=Join-Path $env:LOCALAPPDATA 'SumatraMargin\appearance-before.json'
    $text=Update-MarginReaderStyle $text $nl $state ($Mode -in @('RestoreStyle','Disable')) ($Mode -eq 'Sample') $Palette ([bool]$Check)
}
if($Check){Write-Output ("Validated setting changes. Character delta = "+($text.Length-$before.Length));return}
if($Mode -eq 'Sample'){[IO.File]::WriteAllText($SamplePath,$text,$encoding);return}
if($text -ceq $before){Write-Output 'Settings already match.';return}
$dest=Join-Path $env:LOCALAPPDATA 'SumatraPDF-Backups'
if(-not (Test-Path -LiteralPath $dest)){New-Item -ItemType Directory -Path $dest | Out-Null}
$stamp=[DateTime]::Now.ToString('yyyyMMdd-HHmmss-fff')
$backup=Join-Path $dest ('before-margin-'+$Mode+'-'+$stamp+'.txt')
$pending=Join-Path (Split-Path -LiteralPath $reader) ([IO.Path]::GetRandomFileName())
$tempFile=[IO.File]::Open($pending,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
try {
    try {
        $prefix=$encoding.GetPreamble()
        $bytes=$encoding.GetBytes($text)
        $tempFile.Write($prefix,0,$prefix.Length)
        $tempFile.Write($bytes,0,$bytes.Length)
    } finally {$tempFile.Dispose()}
    if(-not [Linq.Enumerable]::SequenceEqual([byte[]]$old,[byte[]][IO.File]::ReadAllBytes($reader))){throw 'Settings changed while preparing the update. Retry.'}
    [IO.File]::Replace($pending,$reader,$backup)
} finally {if([IO.File]::Exists($pending)){[IO.File]::Delete($pending)}}
if([IO.File]::ReadAllText($reader,$encoding) -cne $text){throw 'Cannot confirm settings.'}
if(-not [Linq.Enumerable]::SequenceEqual([byte[]]$old,[byte[]][IO.File]::ReadAllBytes($backup))){throw 'Cannot confirm backup.'}
Write-Output "Settings updated: $Mode"
Write-Output "Verified backup: $backup"

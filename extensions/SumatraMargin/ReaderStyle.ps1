# Only change native appearance options. The restore record never includes document history.
function Get-MarginSection {
    param([string]$Body,[string]$Section)
    $pattern='(?ms)^'+[regex]::Escape($Section)+'[ \t]*\[[ \t]*\r?\n(?<items>.*?)^\][ \t]*(?=\r?$)'
    $found=[regex]::Matches($Body,$pattern)
    if($found.Count -ne 1){throw "Expected a single section: $Section"}
    return $found[0].Groups['items']
}
function New-MarginPreferenceBlock {
    param($Values,[string]$LineBreak)
    $lines=@("	[")
    foreach($field in $Values.PSObject.Properties){
        $k=$field.Name
        $v=[string]$field.Value
        if($k -notmatch '^[A-Za-z]+$' -or $v -match '[\r\n\[\]]'){throw "Invalid control field $k"}
        if($k -eq 'Cmd' -and $v -cne 'CmdToggleLightDarkTheme'){throw 'The theme button must be a theme toggle.'}
        if($k -like '*Color' -and $v -notmatch '^#[a-f0-9]{6}$'){throw "Invalid theme color $k"}
        $lines+=("		"+$k+' = '+$v)
    }
    $lines+="	]"
    return ($lines -join $LineBreak)+$LineBreak
}
function Update-MarginReaderStyle {
    param([string]$Body,[string]$LineBreak,[string]$StatePath,[bool]$Restore,[bool]$Sample,[string]$Palette,[bool]$CheckOnly=$false)
    $style=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'reader.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if($style.Themes.Count -ne 2 -or $style.Themes[0].Name -cne 'Margin Light' -or $style.Themes[1].Name -cne 'Margin Dark'){throw 'Unexpected theme names.'}
    if($Palette -eq 'Light' -or $Palette -eq 'Dark'){$style.Appearance.Theme="Margin $Palette"}
    $hasState=(!$Sample -and (Test-Path -LiteralPath $StatePath -PathType Leaf))
    $original=[ordered]@{}
    if($hasState){
        $record=Get-Content -LiteralPath $StatePath -Raw -Encoding UTF8 | ConvertFrom-Json
        foreach($item in $record.PSObject.Properties){$original[$item.Name]=$item.Value}
    }
    if($Restore -and !$hasState){return $Body}
    foreach($section in 'Themes','Shortcuts'){
        $group=Get-MarginSection $Body $section
        $entries=$group.Value
        $id=if($section -eq 'Themes'){'Margin (?:Light|Dark)'}else{'(?:'+[regex]::Escape($style.ThemeSwitch.Name)+'|'+(-join [char[]](0x5207,0x6362,0x6df1,0x6d45,0x4e3b,0x9898))+')'}
        $pattern='(?ms)^[ \t]+\[[ \t]*\r?\n(?:(?!^[ \t]+\]).)*?^[ \t]+Name[ \t]*=[ \t]*'+$id+'[ \t]*\r?\n(?:(?!^[ \t]+\]).)*?^[ \t]+\][ \t]*\r?\n'
        if(!$hasState -and [regex]::IsMatch($entries,$pattern)){throw "A preexisting $section item has the same name."}
        $clean=[regex]::Replace($entries,$pattern,'')
        if(!$Restore){
            if($section -eq 'Themes'){
                foreach($theme in $style.Themes){$clean+=New-MarginPreferenceBlock $theme $LineBreak}
            }else{
                $clean+=New-MarginPreferenceBlock $style.ThemeSwitch $LineBreak
            }
        }
        $Body=$Body.Remove($group.Index,$group.Length).Insert($group.Index,$clean)
    }
    foreach($area in 'Appearance','FixedPageUI'){
        $fixed=$area -eq 'FixedPageUI'
        if($fixed){$group=Get-MarginSection $Body 'FixedPageUI';$block=$group.Value;$indent="	"}
        else{$block=$Body;$indent=''}
        foreach($field in $style.$area.PSObject.Properties){
            $key=$field.Name
            if($key -notin @('UiLanguage','Theme','LastLightTheme','LastDarkTheme','ShowMenubarWithTabs','ToolbarSize','ToolbarCustomLayout','SelectionToolbarLayout','TabWidth','TabsEqualWidth','Scrollbars','WindowMargin','PageSpacing','SelectionColor')){throw "Unknown appearance option $key"}
            $val=[string]$field.Value
            if([string]::IsNullOrWhiteSpace($val) -or $val -match '[\r\n\[\]]'){throw "Invalid value for $key"}
            $prefix=if($fixed){'[ \t]+'}else{''}
            $match=[regex]::Matches($block,'(?m)^'+$prefix+$key+'[ \t]*=[^\r\n]*(?:\r?\n|\z)')
            if($match.Count -gt 1){throw "More than one value for $key"}
            $old=if($match.Count){$match[0].Value.TrimEnd([char[]]@(13,10))}else{$null}
            if(!$original.Contains($key)){$original[$key]=$old}
            $new=$indent+$key+' = '+$val
            if($Restore){
                if($old -ne $new -and !($key -like '*Theme' -and $old -match '= Margin (Light|Dark)$')){continue}
                $new=$original[$key]
                if($null -ne $new -and ($new -match '[\r\n\[\]]' -or $new -notmatch ('^\s*'+$key+'\s*='))){throw 'Invalid style backup.'}
            }
            if($match.Count){
                $m=$match[0]
                $block=$block.Remove($m.Index,$m.Length)
                if($null -ne $new){$block=$block.Insert($m.Index,$new+$LineBreak)}
            }elseif($null -ne $new){
                if($fixed){$block=$new+$LineBreak+$block}
                else{
                    $anchor=[regex]::Match($block,'(?m)^Themes[ \t]*\[')
                    $block=$block.Insert($anchor.Index,$new+$LineBreak)
                }
            }
        }
        if($fixed){$Body=$Body.Remove($group.Index,$group.Length).Insert($group.Index,$block)}
        else{$Body=$block}
    }
    if(!$Sample -and !$CheckOnly -and !$Restore -and (!$hasState -or !$record.PSObject.Properties["UiLanguage"])){
        $dir=Split-Path -LiteralPath $StatePath
        if(!(Test-Path -LiteralPath $dir)){New-Item -ItemType Directory -Path $dir | Out-Null}
        $json=$original | ConvertTo-Json -Depth 3
        [IO.File]::WriteAllText($StatePath,$json,(New-Object Text.UTF8Encoding($false)))
    }
    return $Body
}

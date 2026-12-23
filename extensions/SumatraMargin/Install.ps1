param([switch]$FilesOnly,[switch]$KeepHoverSetting)
$ErrorActionPreference='Stop'
$target=Join-Path $env:LOCALAPPDATA 'Programs\SumatraMargin\Current'
$reader=Join-Path $env:ProgramFiles 'SumatraPDF\SumatraPDF.exe'
if(!(Test-Path -LiteralPath $reader -PathType Leaf)){throw 'SumatraPDF is not installed in Program Files.'}
if([Diagnostics.FileVersionInfo]::GetVersionInfo($reader).FileVersion -ne '3.7.0.26039'){throw 'This package was tested with SumatraPDF 3.7.0.26039. Check the native command IDs for this build.'}
$required=@('Margin.exe','ReaderStyle.ps1','Integrate.ps1','reader.json','ui\margin.css','ui\margin.js','ui\index.html','ui\rail.json','src\PageRail.cs','Restore-Dependencies.ps1','Set-CitationHover.ps1','ui\vendor\katex.min.js','ui\vendor\markdown-it.min.js')
$required+=@('src\FigureHover.cs','src\FigureRender.cs','src\Paper.cs','src\PageIdentity.cs','ui\paper-identity.js','src\CodexHistory.cs','src\ThreadPanel.cs','src\PassagePins.cs','ui\figures.json','ui\figure-preview.js')
foreach($rel in $required){if(!(Test-Path -LiteralPath (Join-Path $PSScriptRoot $rel) -PathType Leaf)){throw "Missing: $rel"}}
foreach($rel in 'Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll'){
    $sig=Get-AuthenticodeSignature -LiteralPath (Join-Path $PSScriptRoot $rel)
    if($sig.Status -ne 'Valid' -or $sig.SignerCertificate.GetNameInfo('SimpleName',$false) -ne 'Microsoft Corporation'){throw "Microsoft signature check failed: $rel"}
}
if($PSScriptRoot -ne $target){
    if(Test-Path -LiteralPath $target){throw 'The install folder already exists. Run Integrate.ps1 from the installed folder to re-enable without replacing any customizations.'}
    $parent=Split-Path -LiteralPath $target
    if(!(Test-Path -LiteralPath $parent -PathType Container)){New-Item -ItemType Directory -Path $parent|Out-Null}
    if((Get-Item -LiteralPath $parent).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Cannot use a redirected installation folder.'}
    $sourceFiles=Get-ChildItem -LiteralPath $PSScriptRoot -File -Recurse
    if(Get-ChildItem -LiteralPath $PSScriptRoot -Recurse -Force | Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}){throw 'Unrecognized link in package.'}
    & (Join-Path $PSScriptRoot 'Integrate.ps1') -Check
    New-Item -ItemType Directory -Path $target |Out-Null
    foreach($entry in @('src','ui','licenses','reader.json','build.ps1','Restore-Dependencies.ps1','Set-CitationHover.ps1','ReaderStyle.ps1','Install.ps1','Integrate.ps1','README.md','Margin.exe','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll')){
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $entry) -Destination $target -Recurse
    }
    $count=0
    foreach($f in $sourceFiles){
        $copy=Join-Path $target $f.FullName.Substring($PSScriptRoot.Length+1)
        if((Test-Path -LiteralPath $copy -PathType Leaf)){
            if((Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $f.FullName).Hash){throw 'File copy differs from package.'}
            $count++
        }
    }
    Write-Output "Verified installed files: $count"
}
if(!$FilesOnly){
    & (Join-Path $target 'Integrate.ps1') -Mode Enable
    if(!$KeepHoverSetting){& (Join-Path $target 'Set-CitationHover.ps1') -IfDisabled}
}

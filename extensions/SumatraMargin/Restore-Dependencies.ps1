# The Windows SDK for WebView2, plus the offline Markdown and math renderer.
# Verify entire archives before selecting runtime files.
[CmdletBinding()]
param([string]$CacheDir=(Join-Path $PSScriptRoot 'out\packages'), [switch]$Offline)
$ErrorActionPreference='Stop'
$tar=(Get-Command tar.exe -CommandType Application -ErrorAction Stop).Source

function Get-MarginArchive([string]$Name,[string]$Url,[string]$SHA256) {
    $path=Join-Path $CacheDir $Name
    if(!(Test-Path -LiteralPath $path -PathType Leaf)){
        if($Offline){throw "Missing archive $Name in $CacheDir."}
        $partial=$path+'.'+[Guid]::NewGuid().ToString('N')+'.tmp'
        try {
            Write-Host "Downloading $Name"
            $ProgressPreference='SilentlyContinue'
            Invoke-WebRequest -Uri $Url -UseBasicParsing -OutFile $partial
            if((Get-FileHash -LiteralPath $partial -Algorithm SHA256).Hash -ne $SHA256){throw "Unexpected SHA256 for $Name"}
            [IO.File]::Move($partial,$path)
        } finally {
            if([IO.File]::Exists($partial)){[IO.File]::Delete($partial)}
        }
    }
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $SHA256){throw "Invalid cached archive $path"}
    return $path
}

function Expand-MarginFiles([string]$Archive,[string]$Target,[string[]]$Entries) {
    New-Item -Path $Target -ItemType Directory -Force |Out-Null
    & $tar -xf $Archive -C $Target @Entries
    if($LASTEXITCODE -ne 0){throw "Failed to extract $Archive"}
}

if(!(Test-Path -LiteralPath $CacheDir)){New-Item -Path $CacheDir -ItemType Directory |Out-Null}
$CacheDir=(Resolve-Path -LiteralPath $CacheDir).Path
$view=Get-MarginArchive 'webview.zip' 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4402.50/microsoft.web.webview2.1.0.4402.50.nupkg' 'CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B'
$markdown=Get-MarginArchive 'markdown-it-14.1.1.tgz' 'https://registry.npmjs.org/markdown-it/-/markdown-it-14.1.1.tgz' '26AE94D662CC6CCFDE9A36660E281FED0E363470FF7E532127A313D7A4437F15'
$math=Get-MarginArchive 'katex-0.16.22.tgz' 'https://registry.npmjs.org/katex/-/katex-0.16.22.tgz' 'E9E0D167DB3175481CBADAFF38E8D90B130F6A3DDB451A47E43C577FD511F365'

$unpack=Join-Path $PSScriptRoot 'out\unpacked'
$vendor=Join-Path $PSScriptRoot 'ui\vendor'
$licenses=Join-Path $PSScriptRoot 'licenses'
$fonts=Join-Path $vendor 'fonts'
foreach($dir in $licenses,$fonts) { New-Item -Path $dir -ItemType Directory -Force |Out-Null }
$files=@('lib/net462/Microsoft.Web.WebView2.Core.dll','lib/net462/Microsoft.Web.WebView2.WinForms.dll','build/native/x64/WebView2Loader.dll')
Expand-MarginFiles $view "$unpack\view" ($files+@('LICENSE.txt','NOTICE.txt'))
Expand-MarginFiles $markdown "$unpack\markdown" @('package/LICENSE','package/dist/markdown-it.min.js')
Expand-MarginFiles $math "$unpack\math" @('package/LICENSE','package/dist/katex.min.css','package/dist/katex.min.js','package/dist/fonts')
foreach($file in $files){ Copy-Item -LiteralPath (Join-Path "$unpack\view" $file) -Destination $PSScriptRoot -Force }
Copy-Item -LiteralPath "$unpack\view\LICENSE.txt" -Destination "$licenses\WebView2-LICENSE.txt" -Force
Copy-Item -LiteralPath "$unpack\view\NOTICE.txt" -Destination "$licenses\WebView2-NOTICE.txt" -Force
Copy-Item -LiteralPath "$unpack\math\package\LICENSE" -Destination "$licenses\katex-LICENSE.txt" -Force
Copy-Item -LiteralPath "$unpack\markdown\package\LICENSE" -Destination "$licenses\markdown-it-LICENSE.txt" -Force
Copy-Item -LiteralPath "$unpack\markdown\package\dist\markdown-it.min.js","$unpack\math\package\dist\katex.min.css","$unpack\math\package\dist\katex.min.js" -Destination $vendor -Force
$fontFiles=Get-ChildItem -LiteralPath "$unpack\math\package\dist\fonts" -File -Filter 'KaTeX_*.woff2'
if($fontFiles.Count -ne 20){throw 'Unexpected font set.'}
$fontFiles | Copy-Item -Destination $fonts -Force
Write-Host 'Verified dependency archives and restored WebView2, markdown-it and KaTeX.'

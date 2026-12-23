$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $deps=@('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll',
        'ui\vendor\katex.min.css','ui\vendor\katex.min.js','ui\vendor\markdown-it.min.js','ui\vendor\fonts\KaTeX_Main-Regular.woff2')
    if($deps | Where-Object {!(Test-Path -LiteralPath $_ -PathType Leaf)}){& .\Restore-Dependencies.ps1}
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $flags=@('/nologo','/optimize+','/target:winexe','/platform:x64','/utf8output','/codepage:65001','/out:Margin.exe',
      '/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:Microsoft.Web.WebView2.Core.dll','/r:Microsoft.Web.WebView2.WinForms.dll')
    $wpf=Join-Path (Split-Path -LiteralPath $compiler) 'WPF'
    foreach($lib in 'UIAutomationClient.dll','UIAutomationTypes.dll','WindowsBase.dll'){$flags+='/r:'+(Join-Path $wpf $lib)}
    $files=@('src\Reader.cs','src\ReaderLink.cs','src\PageRail.cs','src\Panel.cs','src\Live.cs','src\Agent.cs',
        'src\FigureRender.cs','src\FigureHover.cs','src\Paper.cs','src\PageIdentity.cs','src\CodexHistory.cs','src\ThreadPanel.cs','src\PassagePins.cs')
    if (Test-Path 'ui\margin.ico') {$flags+='/win32icon:ui\margin.ico'}
    & $compiler @flags @files
    if ($LASTEXITCODE -ne 0){throw 'Build failed'}
    Get-Item -LiteralPath Margin.exe | Format-Table Name,Length
} finally {Pop-Location}

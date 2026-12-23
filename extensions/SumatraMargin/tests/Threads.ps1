$ErrorActionPreference='Stop'
$root=Split-Path -LiteralPath $PSScriptRoot
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$cc=Join-Path $fx 'csc.exe'
$ref=@('/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
foreach($lib in 'UIAutomationClient.dll','UIAutomationTypes.dll','WindowsBase.dll'){
    $ref+='/r:'+(Join-Path $fx "WPF\$lib")
}
$dir=Join-Path ([IO.Path]::GetTempPath()) ('private-'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($dir) | Out-Null
try {
    foreach($lib in 'Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll'){
        Copy-Item -LiteralPath (Join-Path $root $lib) -Destination $dir
        $ref+='/r:'+(Join-Path $dir $lib)
    }
    $sources=@((Join-Path $PSScriptRoot 'Threads.cs'))
    $sources+=@(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File | ForEach-Object {$_.FullName})
    $exe=Join-Path $dir 'Threads.exe'
    & $cc /nologo /target:exe /platform:x64 /codepage:65001 /main:MarginReader.ThreadTests "/out:$exe" @ref @sources
    if($LASTEXITCODE -ne 0){throw 'Thread tests did not compile.'}
    $tool=Join-Path $env:ProgramFiles 'SumatraPDF\sumatrapdf-tool.exe'
    if(Test-Path -LiteralPath $tool -PathType Leaf){
        Copy-Item -LiteralPath (Join-Path $root 'examples\Figure-hover.pdf') -Destination (Join-Path $dir 'original.pdf')
        & $tool run (Join-Path $PSScriptRoot 'AnnotationSaves.js') (Join-Path $dir 'original.pdf') $dir
        if($LASTEXITCODE -ne 0){throw 'Failed to build local annotation fixtures.'}
    }else{Write-Warning 'SumatraPDF tool unavailable. Skipping annotation round trips.'}
    & $exe $dir $root
    if($LASTEXITCODE -ne 0){throw 'Thread tests failed.'}
} finally {
    $target=[IO.Path]::GetFullPath($dir)
    if([IO.Path]::GetDirectoryName($target) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and
        [IO.Path]::GetFileName($target) -match '^private-[0-9a-f]{32}$'){
        Remove-Item -LiteralPath $target -Recurse -Force
    }
}

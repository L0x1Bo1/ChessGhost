[CmdletBinding()]
param([string]$StockfishDir, [string]$InnoCompiler)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw "Missing .NET Framework compiler: $compiler" }
New-Item -ItemType Directory -Force -Path 'build' | Out-Null
& $compiler /nologo /target:winexe /optimize+ /platform:x64 /codepage:65001 /out:build\ChessGhost.exe /win32icon:ChessGhost.ico /resource:ChessGhost.ico,ChessGhost.ico /resource:neo.bin,neo.bin /resource:lichess.bin,lichess.bin /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.IO.Compression.dll *.cs
if ($LASTEXITCODE -ne 0) { throw "C# compilation failed ($LASTEXITCODE)" }
Copy-Item -LiteralPath ChessGhost.ico -Destination build -Force
if ($StockfishDir) {
    $stock = (Resolve-Path -LiteralPath $StockfishDir).Path
    foreach ($item in 'stockfish-windows-x86-64-universal.exe','Copying.txt','AUTHORS','src\Makefile') {
        if (!(Test-Path -LiteralPath (Join-Path $stock $item))) { throw "Missing Stockfish file: $item" }
    }
    $target = Join-Path $PSScriptRoot 'build\stockfish'
    if (Test-Path -LiteralPath $target) { throw "Use a clean build directory to avoid mixing Stockfish releases." }
    Copy-Item -LiteralPath $stock -Destination $target -Recurse
}
if ($InnoCompiler) {
    if (!$StockfishDir) { throw 'Specify -StockfishDir when packaging.' }
    & $InnoCompiler /Qp ChessGhost.iss
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed ($LASTEXITCODE)" }
}

# ChessGhost

Analyze a chess position on Windows without moving pieces to a second board. ChessGhost reads the board area you select, runs Stockfish 19 locally, and draws a suggested move over the board. The interface supports English and Russian.

**[Download ChessGhost for Windows x64](https://github.com/BRUTALNIYARBUZIK/ChessGhost/releases/latest/download/ChessGhost-Setup.exe)** · [All releases](https://github.com/BRUTALNIYARBUZIK/ChessGhost/releases)

## Quick start

1. Run `ChessGhost-Setup.exe`. The installer includes Stockfish 19.
2. Open an analysis board on [Chess.com](https://www.chess.com/analysis) or [Lichess](https://lichess.org/analysis).
3. Click **Select board** and drag around all 64 squares. Leave out clocks and margins.
4. Check whose turn it is. Enable **Auto** to follow changes, or paste a FEN string to analyze a specific position.

If you use a new piece theme, start with the initial position. Select the board again after moving the window or changing the zoom level. A screenshot alone cannot reliably establish castling or en passant rights. Use FEN when those details matter.

Use ChessGhost for practice and analysis. Do not use engine assistance in games where it is prohibited.

## Build from source

You need Windows 10 or 11 (x64), .NET Framework 4.8 with the C# compiler, and PowerShell. Run the commands from the repository root.

Download [Stockfish 19 for Windows x64 Universal](https://github.com/official-stockfish/Stockfish/releases/tag/sf_19). Extract the archive and locate the directory containing `stockfish-windows-x86-64-universal.exe`, `src`, `AUTHORS`, and `Copying.txt`.

```powershell
.\build.ps1 -StockfishDir 'C:\Tools\stockfish'
```

Launch `build\ChessGhost.exe`. To build the installer instead, start from a clean checkout and provide the path to the Inno Setup compiler with Russian language support.

```powershell
.\build.ps1 -StockfishDir 'C:\Tools\stockfish' -InnoCompiler 'C:\Tools\Inno Setup 6\ISCC.exe'
```

The installer is written to `..\release`. The build script copies the entire engine directory, so keep only the Stockfish distribution in that directory.

## Components

[Stockfish](https://github.com/official-stockfish/Stockfish) runs as a separate process. The installer includes its source code, author list, and GNU GPL v3 license in the `stockfish` folder. ChessGhost embeds the board recognition templates `neo.bin` and `lichess.bin`.

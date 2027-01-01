#define Product "ChessGhost"
#define Source "build"
[Setup]
AppId={{BA1A87B0-47B9-4D0D-A6A4-6CA6A401DB95}
AppName={#Product}
AppVersion=1.4.0
AppVerName={#Product} 1.4.0
VersionInfoVersion=1.4.0.0
VersionInfoDescription=ChessGhost Setup
DefaultDirName={localappdata}\Programs\{#Product}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.14393
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=no
DisableWelcomePage=yes
WizardStyle=modern
SetupIconFile={#Source}\ChessGhost.ico
UninstallDisplayIcon={app}\ChessGhost.exe
UninstallDisplayName={#Product}
OutputDir=..\release
OutputBaseFilename=ChessGhost-Setup
Compression=lzma2/fast
SolidCompression=yes
LZMANumBlockThreads=2
CloseApplications=no
RestartApplications=no
ChangesAssociations=no
AllowCancelDuringInstall=yes
[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"
[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"
[Files]
Source: "{#Source}\ChessGhost.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Source}\ChessGhost.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Source}\stockfish\*"; DestDir: "{app}\stockfish"; Flags: ignoreversion recursesubdirs
[Icons]
Name: "{userprograms}\ChessGhost"; Filename: "{app}\ChessGhost.exe"; WorkingDir: "{app}"; IconFilename: "{app}\ChessGhost.ico"
Name: "{userdesktop}\ChessGhost"; Filename: "{app}\ChessGhost.exe"; WorkingDir: "{app}"; IconFilename: "{app}\ChessGhost.ico"; Tasks: desktopicon
[Run]
Filename: "{app}\ChessGhost.exe"; Description: "{cm:LaunchProgram,ChessGhost}"; Flags: nowait postinstall skipifsilent

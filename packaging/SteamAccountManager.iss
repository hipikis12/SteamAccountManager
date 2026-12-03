; Optional Inno Setup 6 recipe. Build with Publish-Windows.ps1 -SelfContained first.
[Setup]
AppId=SteamAccountManager.LocalDesktop
AppName=SteamAccountManager
AppVersion=0.6.0
DefaultDirName={localappdata}\Programs\SteamAccountManager
DefaultGroupName=SteamAccountManager
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts\installer
OutputBaseFilename=SteamAccountManager-0.6.0-Setup
Compression=lzma2
SolidCompression=yes

[Files]
Source: "..\artifacts\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\SteamAccountManager"; Filename: "{app}\SteamAccountManager.exe"

[Run]
Filename: "{app}\SteamAccountManager.exe"; Description: "Abrir SteamAccountManager"; Flags: nowait postinstall skipifsilent

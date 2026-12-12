#define AppMutexName "Local\DisPreset"

[Setup]
AppId={{03630ADB-A74F-49BD-8591-E6FC3DAB138F}
AppName=DisPreset
AppVersion={#Version}
VersionInfoVersion={#Version}
DefaultDirName={localappdata}\Programs\DisPreset
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
WizardStyle=modern
SetupIconFile=..\app\DisPreset.ico
UninstallDisplayIcon={app}\DisPreset.exe
AppMutex={#AppMutexName}
SetupMutex=Local\DisPreset.Setup
CloseApplications=no
OutputBaseFilename=DisPreset-Setup-x64

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Files]
Source: "{#PayloadDir}\DisPreset.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDir}\DisPreset.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDir}\README.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\DisPreset"; Filename: "{app}\DisPreset.exe"

[Run]
Filename: "{app}\DisPreset.exe"; Description: "{cm:LaunchProgram,DisPreset}"; Flags: nowait postinstall skipifsilent; Check: not IsUpdate
Filename: "{app}\DisPreset.exe"; Flags: nowait runasoriginaluser; Check: IsUpdate

[Code]
const
  SignInRunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  SignInRunValue = 'DisPreset';

function IsUpdate: Boolean;
var
  Index: Integer;
begin
  Result := False;
  for Index := 1 to ParamCount do
    if CompareText(ParamStr(Index), '/UPDATE') = 0 then
    begin
      Result := True;
      Exit;
    end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep <> usPostUninstall then
    Exit;

  if not RegQueryStringValue(HKCU, SignInRunKey, SignInRunValue, Command) then
  begin
    Log('No DisPreset sign-in startup entry found.');
    Exit;
  end;
  if CompareText(Command, '"' + ExpandConstant('{app}\DisPreset.exe') + '" --tray') <> 0 then
  begin
    Log('Kept the DisPreset sign-in startup entry for a different command.');
    Exit;
  end;
  if RegDeleteValue(HKCU, SignInRunKey, SignInRunValue) then
    Log('Removed the DisPreset sign-in startup entry.')
  else
    Log('Could not remove the DisPreset sign-in startup entry.');
end;

function InitializeSetup: Boolean;
var
  Attempt: Integer;
begin
  Result := True;
  if IsUpdate and CheckForMutexes('{#AppMutexName}') then
  begin
    Log('Waiting for DisPreset to exit.');
    for Attempt := 1 to 50 do
    begin
      Sleep(100);
      if not CheckForMutexes('{#AppMutexName}') then
        Exit;
    end;
    Log('DisPreset is still running.');
    Result := False;
  end;
end;

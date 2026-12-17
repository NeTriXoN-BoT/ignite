; Ignite setup (Inno Setup 6.7 or newer). Built by build.ps1, which passes /DAppVersion=x.y.z.
; Installs for the current user only (no admin rights), into the same folder the old script installer used,
; so it also upgrades those installs. The wizard images come from tools/make_installer_art.py.

#ifndef AppVersion
  #error Build with build.ps1, which passes /DAppVersion
#endif
#if VER < EncodeVer(6, 7, 0)
  #error Inno Setup 6.7 or newer is needed for the dark wizard style
#endif

#define AppExe "Ignite.exe"
#define AppUrl "https://github.com/NeTriXoN-BoT/ignite"

[Setup]
AppId={{65E315D9-AE32-4CAE-9661-A01401CC3BE3}
AppName=Ignite
AppVersion={#AppVersion}
AppVerName=Ignite {#AppVersion}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}
AppUpdatesURL={#AppUrl}/releases/latest
VersionInfoVersion={#AppVersion}
VersionInfoDescription=Ignite Setup
VersionInfoProductName=Ignite
DefaultDirName={localappdata}\Programs\Ignite Boot Notifier
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=no
DisableReadyPage=yes
PrivilegesRequired=lowest
; Windows 10 1803 is the first version that ships .NET Framework 4.7.2, which Ignite runs on.
MinVersion=10.0.17134
OutputDir=..\dist
OutputBaseFilename=Ignite-Setup
SetupIconFile=..\assets\ignite.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName=Ignite Boot Notifier
Compression=lzma2/max
SolidCompression=yes
ShowLanguageDialog=auto
; A running Ignite (a card on screen, or the sign-in instance still timing the boot) is ended by the code below.
CloseApplications=no
; The look of the Ignite card and banner: dark wizard, dark title bar, the card's navy.
WizardStyle=modern dark includetitlebar hidebevels
WizardBackColor=#0a1020
WizardImageFile=wizard-large-*.png
WizardSmallImageFile=wizard-small-*.png

[Languages]
; Picked from the Windows display language; the language list only shows for other languages.
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[Messages]
en.WelcomeLabel2=This installs [name/ver] for your Windows account. No administrator rights are needed.%n%nOnce Windows is ready after a restart, Ignite shows how long the boot took, where the time went and how it compares with your recent boots.
de.WelcomeLabel2=Hiermit wird [name/ver] für Ihr Windows-Konto installiert. Administratorrechte sind nicht nötig.%n%nSobald Windows nach einem Neustart bereit ist, zeigt Ignite, wie lange der Start gedauert hat, wohin die Zeit ging und wie er im Vergleich zu den letzten Starts abschneidet.
en.FinishedLabel=Ignite is installed.%n%nRestart your PC and sign in: once Windows is ready, a card in the corner shows how long the boot took. Open Ignite from Start to see your last boot again.
de.FinishedLabel=Ignite ist installiert.%n%nStarten Sie den PC neu und melden Sie sich an: Sobald Windows bereit ist, zeigt eine Karte in der Ecke, wie lange der Start gedauert hat. Über Start > Ignite sehen Sie den letzten Start jederzeit wieder.

[CustomMessages]
en.MeasureTask=Measure every boot (Ignite runs when I sign in to Windows)
de.MeasureTask=Jeden Start messen (Ignite läuft bei der Anmeldung an Windows)
en.OpenIgnite=Open Ignite now
de.OpenIgnite=Ignite jetzt öffnen
en.ShortcutComment=Show the last boot time
de.ShortcutComment=Die letzte Startzeit anzeigen
en.RegisterFailed=Ignite could not create its sign-in task, so it will not measure boots yet. Run the setup again to retry.
de.RegisterFailed=Ignite konnte seine Anmeldeaufgabe nicht anlegen und misst deshalb noch keine Starts. Führen Sie das Setup erneut aus, um es noch einmal zu versuchen.
en.RemoveData=Also delete your boot history and Ignite settings?%n%nChoose No to keep them for a later installation.
de.RemoveData=Auch den Verlauf Ihrer Starts und die Ignite-Einstellungen löschen?%n%nWählen Sie Nein, um sie für eine spätere Installation zu behalten.

[Tasks]
Name: "measure"; Description: "{cm:MeasureTask}"

[InstallDelete]
; Left over from the old script installer (1.1.0 and earlier).
Type: files; Name: "{app}\uninstall.ps1"
Type: files; Name: "{app}\README.txt"

[Files]
Source: "..\bin\Release\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\Release\{#AppExe}.config"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
; Same place as the old installer's shortcut, so an upgrade replaces it.
Name: "{autoprograms}\Ignite"; Filename: "{app}\{#AppExe}"; Parameters: "--last"; Comment: "{cm:ShortcutComment}"

[Registry]
; The old script installer's entry in Settings > Apps; this setup brings its own.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\IgniteBootNotifier"; ValueType: none; Flags: deletekey

[Run]
Filename: "{app}\{#AppExe}"; Parameters: "--last"; Description: "{cm:OpenIgnite}"; Flags: nowait postinstall skipifsilent

[Code]
var
  RemoveData: Boolean;

{ Ends every Ignite.exe started from the install folder: a card on screen, or the sign-in instance that is still
  timing the boot. Ignite keeps no files open between its writes, so nothing is lost. Copies elsewhere (a build
  folder) are left alone. }
procedure StopIgnite;
var
  Locator, Wmi, Procs, Proc: Variant;
  Exe: String;
  I: Integer;
begin
  Exe := ExpandConstant('{app}\{#AppExe}');
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Wmi := Locator.ConnectServer('.', 'root\CIMV2');
    Procs := Wmi.ExecQuery('SELECT * FROM Win32_Process WHERE Name = ''{#AppExe}''');
    for I := 0 to Procs.Count - 1 do
    begin
      Proc := Procs.ItemIndex(I);
      if not VarIsNull(Proc.ExecutablePath) then
        if SameText(Proc.ExecutablePath, Exe) then
        begin
          Log('Ending Ignite (process ' + IntToStr(Proc.ProcessId) + ')');
          Proc.Terminate(0);
        end;
    end;
  except
    Log('Could not look for a running Ignite: ' + GetExceptionMessage);
  end;
  Sleep(300);
end;

function RunIgnite(const Params: String): Boolean;
var
  Code: Integer;
begin
  Result := Exec(ExpandConstant('{app}\{#AppExe}'), Params, ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Code)
    and (Code = 0);
  Log('Ignite.exe ' + Params + ': ' + IntToStr(Code));
end;

{ The Ready page is skipped, so the tasks page starts the installation: say so on its button. }
procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectTasks then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopIgnite;
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    { The sign-in task "Ignite Boot Notifier (<your SID>)" runs "Ignite.exe --boot" when you sign in. }
    if WizardIsTaskSelected('measure') then
    begin
      if not RunIgnite('--register') then
        SuppressibleMsgBox(CustomMessage('RegisterFailed'), mbError, MB_OK, IDOK);
    end
    else
      RunIgnite('--unregister');
  end;
end;

function HasParam(const Name: String): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), Name) = 0 then
      Result := True;
end;

{ A virus scanner or the search indexer may hold a file for a moment: try again a few times. }
procedure DeleteOwnFile(const Path: String);
var
  Attempt: Integer;
begin
  for Attempt := 1 to 10 do
  begin
    if not FileExists(Path) then
      Exit;
    if DeleteFile(Path) then
    begin
      Log('Deleted ' + Path);
      Exit;
    end;
    Sleep(200);
  end;
  Log('Could not delete ' + Path);
end;

{ Only the files Ignite writes; the folder goes only when nothing else is left in it. }
procedure DeleteData;
var
  Dir: String;
begin
  Dir := ExpandConstant('{localappdata}\Ignite Boot Notifier');
  DeleteOwnFile(Dir + '\history.csv');
  DeleteOwnFile(Dir + '\history.csv.tmp');
  DeleteOwnFile(Dir + '\settings.ini');
  DeleteOwnFile(Dir + '\settings.ini.tmp');
  DeleteOwnFile(Dir + '\crash.txt');
  if RemoveDir(Dir) then
    Log('Removed ' + Dir);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    { Asked here, after "remove Ignite?" was confirmed. A silent uninstall keeps the data unless /REMOVEDATA is given. }
    if HasParam('/REMOVEDATA') then
      RemoveData := True
    else if UninstallSilent then
      RemoveData := False
    else
      RemoveData := MsgBox(CustomMessage('RemoveData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
    StopIgnite;
    RunIgnite('--unregister');
  end
  else if (CurUninstallStep = usPostUninstall) and RemoveData then
    DeleteData;
end;

#define MyAppName "ClassroomAgent"
#define MyAppVersion "1.0.9.1"
#define MyAppPublisher "Classroom Control"

[Setup]
AppId={{8E1C0C62-5F51-4B9D-9F4A-2EACF2D9B6A1}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\ClassroomAgent
DefaultGroupName=ClassroomAgent
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
OutputDir=Output
OutputBaseFilename=ClassroomAgent-Setup-1.0.9.1
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName=ClassroomAgent
UninstallDisplayIcon={app}\ClassroomAgent.exe
CloseApplications=yes
RestartIfNeededByRun=no

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "InstallService.cmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "UninstallService.cmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "TrayPublish\ClassroomAgentTray.exe"; DestDir: "{app}\Tray"; Flags: ignoreversion
Source: "StopService.cmd"; Flags: dontcopy

[Registry]
; Значок запускается автоматически при входе любого пользователя.
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "ClassroomAgentTray"; ValueData: """{app}\Tray\ClassroomAgentTray.exe"""; Flags: uninsdeletevalue

[Code]
function RunBatch(const BatchName: string): Boolean;
var
  ResultCode: Integer;
  BatchPath: string;
  Params: string;
begin
  BatchPath := ExpandConstant('{app}\' + BatchName);
  Params := '/c ""' + BatchPath + '""';
  Result := Exec(ExpandConstant('{sys}\cmd.exe'), Params,
    ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode);

  if not Result then
    RaiseException('Не удалось запустить ' + BatchName + '.');

  if ResultCode <> 0 then
    RaiseException(BatchName + ' завершился с кодом ' + IntToStr(ResultCode) +
      '. Установка не завершена. Проверьте права администратора и журнал Windows.');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
  Params: string;
begin
  Result := '';
  ExtractTemporaryFile('StopService.cmd');
  Params := '/c ""' + ExpandConstant('{tmp}\StopService.cmd') + '""';

  if not Exec(ExpandConstant('{sys}\cmd.exe'), Params,
    ExpandConstant('{tmp}'), SW_HIDE, ewWaitUntilTerminated, ResultCode) then
  begin
    Result := 'Не удалось запустить процедуру остановки ClassroomAgent.';
    exit;
  end;

  if ResultCode <> 0 then
    Result := 'Не удалось остановить службу ClassroomAgent. ' +
      'Закройте приложения, использующие агент, и повторите установку.';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
  TrayPath: string;
begin
  if CurStep = ssPostInstall then
  begin
    RunBatch('InstallService.cmd');
    TrayPath := ExpandConstant('{app}\Tray\ClassroomAgentTray.exe');
    if not Exec(TrayPath, '', ExpandConstant('{app}\Tray'), SW_SHOWNORMAL,
      ewNoWait, ResultCode) then
      MsgBox('Служба ClassroomAgent установлена, но значок в трее не удалось запустить. ' +
        'Он автоматически запустится при следующем входе пользователя.', mbInformation, MB_OK);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ResultCode: Integer;
  BatchPath: string;
  Params: string;
begin
  if CurUninstallStep = usUninstall then
  begin
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ClassroomAgentTray.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    BatchPath := ExpandConstant('{app}\UninstallService.cmd');
    Params := '/c ""' + BatchPath + '""';
    if Exec(ExpandConstant('{sys}\cmd.exe'), Params,
      ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    begin
      if ResultCode <> 0 then
        MsgBox('Не удалось полностью удалить службу ClassroomAgent. ' +
          'Проверьте службу и правило брандмауэра вручную.', mbError, MB_OK);
    end
    else
      MsgBox('Не удалось запустить удаление службы ClassroomAgent. ' +
        'Проверьте службу и правило брандмауэра вручную.', mbError, MB_OK);
  end;
end;

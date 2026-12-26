; Legion Go Control Center setup. Compile only after the application build/tests.
#ifndef AppVersion
  #define AppVersion "1.0.11"
#endif
#define AppName "Legion Go Control Center"
#define AppExe "LegionGo2-Installer.exe"
#define RepoUrl "https://github.com/omarrana/Legion-go-Amd-Drivers-installer"

[Setup]
AppId={{01E8D2CD-84F0-4861-BA08-BE9C45CC81C9}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Omar Rana
AppPublisherURL={#RepoUrl}
AppSupportURL={#RepoUrl}/issues
AppUpdatesURL={#RepoUrl}/releases/latest
DefaultDirName={autopf}\{#AppName}
DisableDirPage=yes
UsePreviousAppDir=no
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
WizardStyle=modern
SetupIconFile=app.ico
UninstallDisplayIcon={app}\{#AppExe}
OutputDir=dist
OutputBaseFilename=LegionGo-Control-Center-Setup
Compression=lzma2
SolidCompression=yes
AppMutex=LegionGo2DriverInstaller.GUI
CloseApplications=no
RestartApplications=no
LicenseFile=LICENSE
VersionInfoVersion={#AppVersion}
VersionInfoDescription={#AppName} Setup

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"

[Files]
Source: "{#AppExe}"; DestDir: "{app}"; Flags: replacesameversion
Source: "LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "Launch {#AppName}"; Flags: shellexec nowait postinstall skipifsilent runasoriginaluser

[Code]
const
  PowerTaskPrefix = 'LegionGoControlCenter-PowerMode-';
  PowerTaskDescription = 'Legion Go Control Center: user-enabled Automatic Power Mode at sign-in';
  PowerTaskArgument = '--power-monitor';
  TaskActionExec = 0;
  TaskStateRunning = 4;
  TaskStateQueued = 2;

function FixedInstallDir: String;
begin
  Result := ExpandConstant('{autopf}\{#AppName}');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if CompareText(ExpandConstant('{app}'), FixedInstallDir) <> 0 then
    Result := 'Install into the standard protected Program Files directory: ' + FixedInstallDir;
end;

{ Remove only genuine, matching power startup tasks. Never stop a running game
  monitor, remove a portable copy's task, or change any driver/registry fix. }
procedure RemoveInstalledPowerTasks;
var
  Service, Folder, Tasks, Task, Def, Actions, Action, Trigger: Variant;
  Names: TArrayOfString;
  InstalledExe, TaskName, ActionPath: String;
  I, J, Count, State: Integer;
  Matches: Boolean;
begin
  InstalledExe := ExpandConstant('{app}\{#AppExe}');
  Service := CreateOleObject('Schedule.Service');
  Service.Connect();
  Folder := Service.GetFolder('\');
  Tasks := Folder.GetTasks(1);
  Count := 0;
  for I := 1 to Tasks.Count do
  begin
    Task := Tasks.Item(I);
    TaskName := Task.Name;
    if Pos(PowerTaskPrefix, TaskName) = 1 then
    begin
      Def := Task.Definition;
      Actions := Def.Actions;
      Matches := False;
      for J := 1 to Actions.Count do
      begin
        Action := Actions.Item(J);
        if IDispatchInvoke(Action, False, 'Type', []) = TaskActionExec then
        begin
          ActionPath := Action.Path;
          if CompareText(ActionPath, InstalledExe) = 0 then
            Matches := True;
        end;
      end;
      if Matches then
      begin
        { Reject changed/multi-action tasks rather than guessing ownership. }
        if Actions.Count <> 1 then
          RaiseException('Unexpected startup task: ' + TaskName);
        Action := Actions.Item(1);
        if (Def.RegistrationInfo.Description <> PowerTaskDescription) or
           (Action.Arguments <> PowerTaskArgument) or
           (CompareText(Action.WorkingDirectory, ExpandConstant('{app}')) <> 0) or
           (Def.Triggers.Count <> 1) or (Def.Principal.LogonType <> 3) or
           (Def.Principal.RunLevel <> 1) then
          RaiseException('Unexpected startup task: ' + TaskName);
        Trigger := Def.Triggers.Item(1);
        { TASK_TRIGGER_LOGON = 9 }
        if IDispatchInvoke(Trigger, False, 'Type', []) <> 9 then
          RaiseException('Unexpected startup trigger: ' + TaskName);
        State := Task.State;
        if (State = TaskStateRunning) or (State = TaskStateQueued) then
          RaiseException('Control Center is running. Use Exit & restore in the tray before uninstalling.');
        SetArrayLength(Names, Count + 1);
        Names[Count] := TaskName;
        Count := Count + 1;
      end;
    end;
  end;
  { Validation above precedes all changes. The scheduler removes only named tasks. }
  for I := 0 to Count - 1 do
  begin
    Task := Folder.GetTask(Names[I]);
    State := Task.State;
    if (State = TaskStateRunning) or (State = TaskStateQueued) then
      RaiseException('Control Center started. Exit & restore, then retry uninstall.');
    Folder.DeleteTask(Names[I], 0);
    Log('Removed installed power-monitor startup task: ' + Names[I]);
  end;
end;

function InitializeUninstall: Boolean;
begin
  Result := False;
  if not UninstallSilent then
    if MsgBox('Before uninstalling, use Exit & restore if Automatic Power Mode is active. ' +
      'If you enabled the separate AMD eGPU display helper and no longer want it, disable and restore it in Control Center first.' + #13#10 + #13#10 +
      'Uninstall removes the application, shortcuts and its matching power-monitor startup tasks. ' +
      'Driver, USB4 boot, NVIDIA and display registry changes and recovery data are left intact.' + #13#10 + #13#10 +
      'Continue uninstalling?', mbConfirmation, MB_YESNO) <> IDYES then
      Exit;
  try
    RemoveInstalledPowerTasks;
    Result := True;
  except
    Log('Startup task cleanup failed: ' + GetExceptionMessage);
    if not UninstallSilent then
      MsgBox('Uninstall was stopped before deleting the application. Review the startup tasks in Windows Task Scheduler, close Control Center, and retry.' +
        Chr(13) + Chr(10) + Chr(13) + Chr(10) + GetExceptionMessage, mbError, MB_OK);
  end;
end;

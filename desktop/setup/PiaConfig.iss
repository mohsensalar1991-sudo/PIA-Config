; PiaConfig Setup (Inno Setup 6). Built by desktop/setup/build-setup.ps1.
#ifndef AppVersion
  #define AppVersion "0.7.0"
#endif
#ifndef PublishDir
  #define PublishDir "publish"
#endif
#ifndef OutputDir
  #define OutputDir "output"
#endif
#define AppName "PiaConfig"
#define AppExeName "PiaConfig.exe"
#define AppVer4 AppVersion + ".0"

[Setup]
AppId={{B7C2E5A4-3D91-4F62-9A0C-5E8D1B6F7A23}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=PiaConfig
DefaultDirName={autopf}\PiaConfig
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
AllowNoIcons=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir={#OutputDir}
OutputBaseFilename=Setup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern dark includetitlebar
WizardImageFile=setup-banner.png
WizardImageStretch=yes
WizardSmallImageFile=setup-small.png
SetupIconFile=app.ico
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#AppExeName}
VersionInfoCompany=PiaConfig
VersionInfoDescription=PiaConfig Setup
VersionInfoProductName=PiaConfig
VersionInfoProductVersion={#AppVer4}
VersionInfoVersion={#AppVer4}
VersionInfoCopyright=PiaConfig
RestartApplications=no

[Languages]
Name: "farsi"; MessagesFile: "Farsi.isl"

; Larger, readable Persian fonts for every installer page (overrides the language file defaults).
[LangOptions]
RightToLeft=yes
DialogFontName=Segoe UI
DialogFontSize=11
DialogFontBaseScaleWidth=8
DialogFontBaseScaleHeight=18
WelcomeFontName=Segoe UI
WelcomeFontSize=17

[Messages]
SetupWindowTitle=نصب PiaConfig
UninstallAppFullTitle=حذف PiaConfig
WelcomeLabel1=به نصب کننده [name] خوش آمدید
WelcomeLabel2=این برنامه [name/ver] را روی رایانه شما نصب می کند. PiaConfig یک ابزار غیررسمی برای اتصال به سرورهای AmneziaWG است و وابسته به Private Internet Access یا تاییدشده توسط آن نیست. برای استفاده به نام کاربری و رمز حساب PIA خودتان نیاز دارید.%n%nپیشنهاد می شود پیش از ادامه برنامه های دیگر را ببندید.
FinishedLabel=نصب [name] کامل شد. PiaConfig یک ابزار غیررسمی است و وابسته به Private Internet Access نیست.
FinishedLabelNoIcons=نصب [name] کامل شد. PiaConfig یک ابزار غیررسمی است و وابسته به Private Internet Access نیست.
ConfirmUninstall=آیا می خواهید %1 را به طور کامل حذف کنید؟ در ادامه درباره نگه داشتن یا حذف داده ها پرسیده می شود.

[CustomMessages]
PiaAdditionalIcons=آیکون های اضافی:
PiaDesktopIcon=ایجاد آیکون روی دسکتاپ
PiaLaunchApp=اجرای PiaConfig

[Tasks]
Name: "desktopicon"; Description: "{cm:PiaDesktopIcon}"; GroupDescription: "{cm:PiaAdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\PiaConfig"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\PiaConfig"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Description: "{cm:PiaLaunchApp}"; Flags: nowait postinstall skipifsilent shellexec

[Code]
var
  DeleteUserData: Boolean;

// Keep the wizard navigation buttons on the right side in Persian RTL layout:
// Next is rightmost (primary), Back sits to its left, Cancel left of Back.
procedure LayoutWizardButtons();
var
  Margin, Gap, RightEdge, NextWidth, BackWidth, CancelWidth: Integer;
begin
  if WizardForm = nil then Exit;
  Margin := ScaleX(12);
  Gap := ScaleX(8);
  RightEdge := WizardForm.ClientWidth - Margin;
  NextWidth := WizardForm.NextButton.Width;
  BackWidth := WizardForm.BackButton.Width;
  CancelWidth := WizardForm.CancelButton.Width;
  WizardForm.NextButton.Left := RightEdge - NextWidth;
  WizardForm.BackButton.Left := RightEdge - NextWidth - Gap - BackWidth;
  WizardForm.CancelButton.Left := RightEdge - NextWidth - Gap - BackWidth - Gap - CancelWidth;
end;

procedure WizardFormResize(Sender: TObject);
begin
  LayoutWizardButtons();
end;

procedure InitializeWizard();
begin
  WizardForm.OnResize := @WizardFormResize;
  LayoutWizardButtons();
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  LayoutWizardButtons();
end;

function ExecHiddenAndWait(const FileName, Params: String): Integer;
var
  ResultCode: Integer;
begin
  Result := -1;
  if not Exec(FileName, Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
  begin
    Log('Exec failed: ' + FileName);
    Exit;
  end;
  Result := ResultCode;
end;

procedure RunHiddenAndWait(const FileName, Params: String);
begin
  ExecHiddenAndWait(FileName, Params);
end;

function WatchdogTaskExists(): Boolean;
begin
  Result := ExecHiddenAndWait(ExpandConstant('{sys}\schtasks.exe'), '/query /tn PIAConfigTunnelWatchdog') = 0;
end;

function RemoveWatchdogTask(): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 0 to 1 do
  begin
    RunHiddenAndWait(ExpandConstant('{sys}\schtasks.exe'), '/delete /tn PIAConfigTunnelWatchdog /f');
    if not WatchdogTaskExists() then
    begin
      Result := True;
      Break;
    end;
    Sleep(500);
  end;
  if not Result then
    Log('could not remove PIAConfigTunnelWatchdog scheduled task');
end;

function TunnelAdapterExists(): Boolean;
var
  Code: Integer;
begin
  Code := ExecHiddenAndWait(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -ExecutionPolicy Bypass -Command "if (Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq ''PIAConfigTunnel'' }) { exit 0 } else { exit 1 }"');
  Result := (Code = 0);
end;

procedure NotifyCleanupWarning(const Message: String);
begin
  if (not WizardSilent()) and (not UninstallSilent()) then
    MsgBox(Message, mbError, MB_OK);
end;

procedure StopTunnelAndApp();
var
  AppDir, DataDir, Exe: String;
  I, DisconnectCode: Integer;
  TaskRemoved, TunnelIncomplete: Boolean;
begin
  AppDir := ExpandConstant('{app}');
  DataDir := ExpandConstant('{commonappdata}\PiaConfig');
  Exe := AppDir + '\{#AppExeName}';
  // Close the tray app (and any tunnel service process) before replacing or removing files.
  RunHiddenAndWait(ExpandConstant('{sys}\taskkill.exe'), '/IM PiaConfig.exe /F /T');
  Sleep(800);
  DisconnectCode := 0;
  // Use the app's own tested disconnect to remove the tunnel service, adapter, routes and DNS.
  if FileExists(Exe) and (FileExists(DataDir + '\state.json') or FileExists(DataDir + '\tunnel-lease.json') or
      FileExists(DataDir + '\session.conf') or
      RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\PIAConfigTunnel')) then
    DisconnectCode := ExecHiddenAndWait(Exe, 'disconnect');
  if FileExists(DataDir + '\session.conf') then
    if not DeleteFile(DataDir + '\session.conf') then
      Log('could not delete session.conf');
  // Health-test temporary configs also contain generated private keys.
  if DirExists(DataDir + '\health') then
    if not DelTree(DataDir + '\health', True, True, True) then
      Log('could not delete health temp dir');
  // Fallback: remove only our own PIAConfigTunnel service if anything remains.
  for I := 0 to 1 do
  begin
    RunHiddenAndWait(ExpandConstant('{sys}\sc.exe'), 'stop PIAConfigTunnel');
    RunHiddenAndWait(ExpandConstant('{sys}\sc.exe'), 'delete PIAConfigTunnel');
    Sleep(1000);
    if not RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\PIAConfigTunnel') then
      Break;
  end;
  // Fallback: remove only our own PIAConfigTunnel adapter if anything remains.
  RunHiddenAndWait(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -ExecutionPolicy Bypass -Command "Get-NetAdapter -IncludeHidden -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq ''PIAConfigTunnel'' } | ForEach-Object { Disable-NetAdapter -Name $_.Name -Confirm:$false -ErrorAction SilentlyContinue; Remove-NetAdapter -Name $_.Name -Confirm:$false -ErrorAction SilentlyContinue }"');
  TunnelIncomplete := (DisconnectCode <> 0) or
    RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\PIAConfigTunnel') or
    TunnelAdapterExists();
  if TunnelIncomplete then
  begin
    Log('tunnel cleanup incomplete: disconnect exit=' + IntToStr(DisconnectCode));
    NotifyCleanupWarning('پاکسازی کامل تونل انجام نشد؛ بخشی از منابع PIAConfigTunnel ممکن است باقی مانده باشد. جزییات در لاگ نصب ثبت شد.');
  end;
  // Remove the watchdog scheduled task only after the tunnel cleanup attempt, then verify removal.
  TaskRemoved := RemoveWatchdogTask();
  if not TaskRemoved then
  begin
    Log('watchdog task removal incomplete');
    NotifyCleanupWarning('حذف تسک watchdog انجام نشد؛ ممکن است بعد از حذف برنامه نیز باقی بماند.');
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  NeedsRestart := False;
  if FileExists(ExpandConstant('{app}\{#AppExeName}')) or
     RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\PIAConfigTunnel') then
    StopTunnelAndApp();
end;

function InitializeUninstall(): Boolean;
var
  Answer: Integer;
begin
  Result := True;
  DeleteUserData := False;
  if ExpandConstant('{param:DELETEDATA|0}') = '1' then
  begin
    DeleteUserData := True;
    Exit;
  end;
  if UninstallSilent() then
    Exit;
  Answer := MsgBox('آیا داده های PiaConfig (نام کاربری، رمز رمزنگاری شده، فهرست سرورها، تنظیمات و لاگ ها) هم حذف شوند؟' + #13#10 + #13#10 +
    'بله: حذف داده ها' + #13#10 + 'خیر: نگه داشتن داده ها' + #13#10 + 'انصراف: لغو حذف برنامه',
    mbConfirmation, MB_YESNOCANCEL);
  if Answer = IDCANCEL then
  begin
    Result := False;
    Exit;
  end;
  DeleteUserData := (Answer = IDYES);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    StopTunnelAndApp();
    if DeleteUserData then
    begin
      DataDir := ExpandConstant('{commonappdata}\PiaConfig');
      if DirExists(DataDir) then
        if not DelTree(DataDir, True, True, True) then
          Log('could not delete data dir: ' + DataDir);
    end;
  end;
end;

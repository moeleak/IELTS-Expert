; Builds the installer of both editions. Pass /DAppVersion, /DX64 and /DARM64 with the folders of the published app, and /O with the output folder.
;
; The offline edition is this same installer with the parts of a question pack next to it: <name>.ieltspack.001, .002 and so on.
; GitHub accepts files below 2 GiB, so the pack has to be split. Setup joins the parts without needing room for a second copy.

#define AppName "IELTS Expert"
#define AppExe "IELTSExpert.exe"

[Setup]
AppId={{6E0C5C0B-1A0E-4C53-9C1D-9B2B4C6F2E57}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppName}
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible or arm64
ArchitecturesInstallIn64BitMode=x64compatible or arm64
MinVersion=10.0.19041
ArchiveExtraction=full
ChangesAssociations=yes
CloseApplications=yes
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern dynamic
SetupIconFile=..\App\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#AppExe}
OutputBaseFilename=IELTS-Expert-{#AppVersion}-Setup

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "zh"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[CustomMessages]
en.PackType=IELTS Expert question pack
zh.PackType=IELTS Expert 题库
en.OpenApp=Open IELTS Expert
zh.OpenApp=打开 IELTS Expert
en.RemovePack=Remove the built-in question pack and use the online one (your records are kept)
zh.RemovePack=删除内置题库，改用在线题库（做题记录会保留）
en.PartsMissing=The question pack is incomplete. Put all files that belong to it into the same folder as Setup: %1.001, %1.002 and so on. Then start Setup again.
zh.PartsMissing=题库文件不完整。请把它的所有文件和安装程序放在同一个文件夹里：%1.001、%1.002 等，然后重新运行安装程序。
en.NoSpace=There is not enough free space for the question pack. It needs %1 GB on the drive of the chosen folder.
zh.NoSpace=磁盘空间不足。题库需要所选文件夹所在的磁盘有 %1 GB 可用空间。

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked
Name: "removepack"; Description: "{cm:RemovePack}"; Flags: unchecked; Check: HasOnlyInstalledPack

[Files]
Source: "{#ARM64}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: PreferArm64Files
Source: "{#X64}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs solidbreak; Check: not PreferArm64Files
Source: "{src}\{code:PackName}.001"; DestDir: "{app}"; Flags: external extractarchive ignoreversion; Check: HasPackParts

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Classes\.ieltspack\OpenWithProgids"; ValueType: string; ValueName: "IELTSExpert.Pack"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\.ieltspack"; ValueType: string; ValueName: ""; ValueData: "IELTSExpert.Pack"; Flags: uninsdeletevalue uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\IELTSExpert.Pack"; ValueType: string; ValueName: ""; ValueData: "{cm:PackType}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\IELTSExpert.Pack\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExe},0"
Root: HKA; Subkey: "Software\Classes\IELTSExpert.Pack\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:OpenApp}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: RestartAfterUpdate

[UninstallDelete]
; The online pack can be downloaded again. Records and settings stay.
Type: files; Name: "{app}\*.ieltspack"
Type: filesandordirs; Name: "{localappdata}\IELTSExpert\Packs"
Type: filesandordirs; Name: "{localappdata}\IELTSExpert\Updates"

[Code]
var
  FoundPack: String;
  PackSize: Int64;
  Updating: Boolean;

function OpenProcess(Access: LongWord; InheritHandle: Boolean; ProcessId: LongWord): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function WaitForSingleObject(Handle: THandle; Timeout: LongWord): LongWord;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';

{ Only the explicit Restart to Update action should open the app again. }
function RestartAfterUpdate: Boolean;
begin
  Result := Updating and (ExpandConstant('{param:IELTSRESTART|0}') = '1');
end;

{ Give the old app time to save and release its files. Never terminate it on timeout. }
function WaitForApp(ProcessId: Integer): Boolean;
var
  ProcessHandle: THandle;
begin
  ProcessHandle := OpenProcess($00100000, False, ProcessId);
  if ProcessHandle = 0 then
  begin
    { ERROR_INVALID_PARAMETER: this process has already exited. }
    Result := DLLGetLastError = 87;
    exit;
  end;
  try
    Result := WaitForSingleObject(ProcessHandle, 60000) = 0;
  finally
    CloseHandle(ProcessHandle);
  end;
end;

function PreferArm64Files: Boolean;
begin
  Result := IsArm64;
end;

{ The name of the pack next to Setup, without the number of its part. }
function PackName(Param: String): String;
begin
  Result := FoundPack;
end;

function HasPackParts: Boolean;
begin
  Result := FoundPack <> '';
end;

function HasOnlyInstalledPack: Boolean;
var
  Found: TFindRec;
begin
  Result := not Updating and not HasPackParts and FindFirst(AddBackslash(WizardDirValue) + '*.ieltspack', Found);
  if Result then FindClose(Found);
end;

{ The header of a pack contains its size: eight bytes at position 32, the lowest byte first. }
function SizeInHeader(const Name: String): Int64;
var
  Stream: TFileStream;
  Header: AnsiString;
  Index: Integer;
begin
  Result := -1;
  Stream := TFileStream.Create(Name, fmOpenRead or fmShareDenyNone);
  try
    if Stream.Size < 64 then exit;
    SetLength(Header, 64);
    Stream.ReadBuffer(Header, 64);
  finally
    Stream.Free;
  end;
  Result := 0;
  for Index := 40 downto 33 do Result := Result * 256 + Ord(Header[Index]);
end;

{ Without this check Setup would install an incomplete pack when a part is missing. }
function ArePartsComplete: Boolean;
var
  Base: String;
  Number: Integer;
  Size, Total: Int64;
begin
  Base := ExpandConstant('{src}\') + FoundPack;
  Total := 0;
  Number := 1;
  while FileSize64(Base + Format('.%.3d', [Number]), Size) do
  begin
    Total := Total + Size;
    Number := Number + 1;
  end;
  PackSize := SizeInHeader(Base + '.001');
  Log(Format('The parts of %s have %d bytes; the header says %d', [FoundPack, Total, PackSize]));
  Result := Total = PackSize;
end;

function InitializeSetup: Boolean;
var
  Found: TFindRec;
  ProcessId: Integer;
begin
  ProcessId := StrToIntDef(ExpandConstant('{param:IELTSUPDATE|0}'), 0);
  Updating := ProcessId > 0;
  if Updating then
  begin
    { An app update never takes a pack from the download folder. }
    Result := WaitForApp(ProcessId);
    exit;
  end;
  Result := True;
  if not FindFirst(ExpandConstant('{src}\*.ieltspack.0*'), Found) then exit;
  FoundPack := Copy(Found.Name, 1, Length(Found.Name) - 4);
  FindClose(Found);
  Result := FileExists(ExpandConstant('{src}\') + FoundPack + '.001');
  if Result then Result := ArePartsComplete;
  if not Result then SuppressibleMsgBox(FmtMessage(CustomMessage('PartsMissing'), [FoundPack]), mbCriticalError, MB_OK, IDOK);
end;

{ Setup doesn't know the size of the pack, so it can't check the free space for it. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Free, Total: Int64;
begin
  Result := '';
  if HasPackParts and GetSpaceOnDisk64(ExtractFileDrive(WizardDirValue) + '\', Free, Total) and (Free < PackSize + 1000000000) then
    Result := FmtMessage(CustomMessage('NoSpace'), [IntToStr((PackSize + 1000000000) div 1000000000 + 1)]);
end;

procedure DeleteOtherPacks(const Keep: String);
var
  Found: TFindRec;
  Folder: String;
begin
  Folder := ExpandConstant('{app}\');
  if not FindFirst(Folder + '*.ieltspack', Found) then exit;
  try
    repeat
      if CompareText(Found.Name, Keep) <> 0 then DeleteFile(Folder + Found.Name);
    until not FindNext(Found);
  finally
    FindClose(Found);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if Updating or (CurStep <> ssPostInstall) then exit;
  if HasPackParts then DeleteOtherPacks(FoundPack)
  else if WizardIsTaskSelected('removepack') then DeleteOtherPacks('');
end;

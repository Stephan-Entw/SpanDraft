#ifndef AppVersion
  #error AppVersion must be supplied by package-windows.ps1.
#endif
#ifndef PublishDir
  #error PublishDir must be supplied by package-windows.ps1.
#endif
#ifndef RepoRoot
  #error RepoRoot must be supplied by package-windows.ps1.
#endif

[Setup]
AppId=SpanDraft
AppName=SpanDraft
AppVersion={#AppVersion}
AppPublisher=Stephan Antipin
DefaultDirName={localappdata}\Programs\SpanDraft
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\SpanDraft.Desktop.exe
Compression=lzma2
SolidCompression=yes
ChangesAssociations=yes

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#RepoRoot}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#RepoRoot}\src\SpanDraft.Desktop\Assets\ProjectFileIcon\spandraft-project.ico"; DestDir: "{app}"; Flags: ignoreversion

[Registry]
Root: HKCU; Subkey: "Software\Classes\.spandraft"; ValueType: string; ValueData: "SpanDraft.Project"; Flags: uninsdeletevalue uninsdeletekeyifempty
Root: HKCU; Subkey: "Software\Classes\SpanDraft.Project"; ValueType: string; ValueData: "SpanDraft Project"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SpanDraft.Project\DefaultIcon"; ValueType: string; ValueData: """{app}\spandraft-project.ico"",0"
Root: HKCU; Subkey: "Software\Classes\SpanDraft.Project\shell\open\command"; ValueType: string; ValueData: """{app}\SpanDraft.Desktop.exe"" ""%1"""
; spandraft:// per user. Whether these entries are written is decided once in [Code] (ownership contract, docs/RELEASING.md);
; they carry no uninstall flags because the uninstaller removes only a registration that is still exactly its own.
Root: HKCU; Subkey: "Software\Classes\spandraft"; ValueType: string; ValueData: "URL:SpanDraft Protocol"; Check: ProtocolRegistrationAllowed
Root: HKCU; Subkey: "Software\Classes\spandraft"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""; Check: ProtocolRegistrationAllowed
Root: HKCU; Subkey: "Software\Classes\spandraft\DefaultIcon"; ValueType: string; ValueData: """{app}\SpanDraft.Desktop.exe"",0"; Check: ProtocolRegistrationAllowed
Root: HKCU; Subkey: "Software\Classes\spandraft\shell\open\command"; ValueType: string; ValueData: """{app}\SpanDraft.Desktop.exe"" ""%1"""; Check: ProtocolRegistrationAllowed

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Icons]
Name: "{autoprograms}\SpanDraft"; Filename: "{app}\SpanDraft.Desktop.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\SpanDraft"; Filename: "{app}\SpanDraft.Desktop.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\SpanDraft.Desktop.exe"; Description: "{cm:LaunchProgram,SpanDraft}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[Code]
const
  ProtocolKey = 'Software\Classes\spandraft';
  ProtocolDescription = 'URL:SpanDraft Protocol';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\SpanDraft_is1';
  CurrentUserHandle = $80000001;
  RegistryString = 1;
  AnyType = $0000FFFF;
  NoExpand = $10000000;
  View64 = $00010000;
  View32 = $00020000;
  MaximumValueChars = 4096;

var
  ProtocolDecided: Boolean;
  ProtocolAllowed: Boolean;

function RegGetValue(Key: DWORD; SubKey, ValueName: String; Flags: DWORD; var ValueType: DWORD; Data: String; var DataSize: DWORD): Longint;
  external 'RegGetValueW@advapi32.dll stdcall';

function ProtocolExecutable(const Directory: String): String;
begin
  Result := AddBackslash(Directory) + 'SpanDraft.Desktop.exe';
end;

function ProtocolIcon(const Directory: String): String;
begin
  Result := '"' + ProtocolExecutable(Directory) + '",0';
end;

function ProtocolCommand(const Directory: String): String;
begin
  Result := '"' + ProtocolExecutable(Directory) + '" "%1"';
end;

{ The raw data of a REG_SZ value in one view. Other types, missing values and values longer than any of ours yield False. }
function ReadRegistryString(View: DWORD; const SubKey, ValueName: String; var Data: String): Boolean;
var
  ValueType, Size: DWORD;
  Buffer: String;
begin
  Result := False;
  ValueType := 0;
  Buffer := StringOfChar(' ', MaximumValueChars);
  Size := MaximumValueChars * 2;
  if RegGetValue(CurrentUserHandle, SubKey, ValueName, AnyType or NoExpand or View, ValueType, Buffer, Size) <> 0 then Exit;
  if (ValueType <> RegistryString) or (Size < 2) then Exit;
  Data := Copy(Buffer, 1, Size div 2 - 1);
  Result := True;
end;

function ValueIs(View: DWORD; const SubKey, ValueName, Expected: String): Boolean;
var
  Data: String;
begin
  Result := ReadRegistryString(View, SubKey, ValueName, Data) and (Data = Expected);
end;

{ True when Names holds exactly Count of the given names ('' is the default value). }
function NamesAre(const Names: TArrayOfString; Count: Integer; const First, Second: String): Boolean;
var
  I: Integer;
begin
  Result := GetArrayLength(Names) = Count;
  for I := 0 to GetArrayLength(Names) - 1 do
    if not (((Count >= 1) and (Names[I] = First)) or ((Count >= 2) and (Names[I] = Second))) then
      Result := False;
end;

function KeyHas(Root: Integer; const SubKey: String; ValueCount: Integer; const Value1, Value2: String;
  SubkeyCount: Integer; const Subkey1, Subkey2: String): Boolean;
var
  Names: TArrayOfString;
begin
  Result := RegGetValueNames(Root, SubKey, Names) and NamesAre(Names, ValueCount, Value1, Value2);
  if Result then
    Result := RegGetSubkeyNames(Root, SubKey, Names) and NamesAre(Names, SubkeyCount, Subkey1, Subkey2);
end;

{ The complete subtree in one view is exactly the registration this installer writes for Directory. }
function OwnedInView(Root: Integer; View: DWORD; const Directory: String): Boolean;
begin
  Result := KeyHas(Root, ProtocolKey, 2, '', 'URL Protocol', 2, 'DefaultIcon', 'shell')
    and ValueIs(View, ProtocolKey, '', ProtocolDescription)
    and ValueIs(View, ProtocolKey, 'URL Protocol', '')
    and KeyHas(Root, ProtocolKey + '\DefaultIcon', 1, '', '', 0, '', '')
    and ValueIs(View, ProtocolKey + '\DefaultIcon', '', ProtocolIcon(Directory))
    and KeyHas(Root, ProtocolKey + '\shell', 0, '', '', 1, 'open', '')
    and KeyHas(Root, ProtocolKey + '\shell\open', 0, '', '', 1, 'command', '')
    and KeyHas(Root, ProtocolKey + '\shell\open\command', 1, '', '', 0, '', '')
    and ValueIs(View, ProtocolKey + '\shell\open\command', '', ProtocolCommand(Directory));
end;

{ What Windows leaves after removing a package that declared spandraft://: only an empty "URL Protocol" value and no handler. }
function PackageResidueInView(Root: Integer; View: DWORD): Boolean;
begin
  Result := KeyHas(Root, ProtocolKey, 1, 'URL Protocol', '', 0, '', '')
    and ValueIs(View, ProtocolKey, 'URL Protocol', '');
end;

function OwnedBy(const Directory: String): Boolean;
begin
  Result := (Directory <> '') and OwnedInView(HKCU32, View32, Directory) and OwnedInView(HKCU64, View64, Directory);
end;

{ Decided once before any entry is written; Setup may call check functions several times. }
procedure DecideProtocolRegistration;
var
  AppDirectory, PreviousDirectory: String;
begin
  AppDirectory := ExpandConstant('{app}');
  if not RegQueryStringValue(HKCU, UninstallKey, 'Inno Setup: App Path', PreviousDirectory) then
    PreviousDirectory := '';
  if RegKeyExists(HKLM32, ProtocolKey) or RegKeyExists(HKLM64, ProtocolKey) then
  begin
    ProtocolAllowed := False;
    Log('spandraft:// is registered for the machine; the per-user registration is left unchanged.');
  end
  else if not (RegKeyExists(HKCU32, ProtocolKey) or RegKeyExists(HKCU64, ProtocolKey)) then
    ProtocolAllowed := True
  else if PackageResidueInView(HKCU32, View32) and PackageResidueInView(HKCU64, View64) then
  begin
    ProtocolAllowed := True;
    Log('spandraft:// holds only the residue of a removed package; it is registered for this installation.');
  end
  else if OwnedBy(AppDirectory) or OwnedBy(PreviousDirectory) then
    ProtocolAllowed := True
  else
  begin
    ProtocolAllowed := False;
    Log('spandraft:// is registered differently for this user; the registration is left unchanged.');
  end;
  ProtocolDecided := True;
end;

function ProtocolRegistrationAllowed: Boolean;
begin
  if not ProtocolDecided then
    Log('The spandraft:// registration was checked before it was decided; it is not written.');
  Result := ProtocolDecided and ProtocolAllowed;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    DecideProtocolRegistration;
end;

procedure DeleteOwnedValue(const SubKey, ValueName, Expected: String);
begin
  if ValueIs(View64, SubKey, ValueName, Expected) then
    RegDeleteValue(HKCU64, SubKey, ValueName);
end;

{ Removes only a registration that is still exactly this installation's: its four values, then the keys left empty. }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  AppDirectory: String;
begin
  if CurUninstallStep <> usPostUninstall then
    Exit;
  AppDirectory := ExpandConstant('{app}');
  if not OwnedBy(AppDirectory) then
  begin
    Log('spandraft:// is not registered exactly by this installation; the registration is left unchanged.');
    Exit;
  end;
  DeleteOwnedValue(ProtocolKey + '\shell\open\command', '', ProtocolCommand(AppDirectory));
  RegDeleteKeyIfEmpty(HKCU64, ProtocolKey + '\shell\open\command');
  RegDeleteKeyIfEmpty(HKCU64, ProtocolKey + '\shell\open');
  RegDeleteKeyIfEmpty(HKCU64, ProtocolKey + '\shell');
  DeleteOwnedValue(ProtocolKey + '\DefaultIcon', '', ProtocolIcon(AppDirectory));
  RegDeleteKeyIfEmpty(HKCU64, ProtocolKey + '\DefaultIcon');
  DeleteOwnedValue(ProtocolKey, 'URL Protocol', '');
  DeleteOwnedValue(ProtocolKey, '', ProtocolDescription);
  RegDeleteKeyIfEmpty(HKCU64, ProtocolKey);
end;

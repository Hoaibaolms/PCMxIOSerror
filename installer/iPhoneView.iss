#define ViewerSourceDir AddBackslash(SourcePath) + "..\outputs\iPhoneMirror-main"
#define ViewerVersion GetFileVersion(ViewerSourceDir + "\iPhoneView.exe")
#if ViewerVersion == ""
  #error iPhoneView.exe is missing from outputs\iPhoneMirror-main or has no file version.
#endif
#define ViewerName "PCM x IOS (iPhoneView)"

[Setup]
AppId={{83FB15D4-BC7D-4A9C-9BF4-E3F2C6091EE1}
AppName={#ViewerName}
AppVersion={#ViewerVersion}
AppPublisher=PCMxIOS
VersionInfoVersion={#ViewerVersion}
DefaultDirName={autopf}\iPhoneView
DisableWelcomePage=yes
DisableDirPage=no
DisableProgramGroupPage=yes
DisableReadyPage=yes
OutputDir=..\outputs
OutputBaseFilename=iPhoneView-Setup-x64
SetupIconFile=..\src\UsbViewer\Assets\iPhoneView.ico
UninstallDisplayIcon={app}\iPhoneView.exe
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.19041
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplicationsFilter=iPhoneView.exe
RestartApplications=no

[Files]
Source: "{#ViewerSourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autodesktop}\iPhoneView"; Filename: "{app}\iPhoneView.exe"; WorkingDir: "{app}"; AfterInstall: EnableAdminShortcut('{autodesktop}\iPhoneView.lnk')

[Code]
const
  ShellLinkHeaderSize = $4C;
  RunAsUserByteOffset = $15;
  RunAsUserBit = $20;

function ReadShortcutByte(Handle: THandle; var Buffer: Byte; Count: Cardinal;
  var BytesRead: Cardinal; Overlapped: THandle): Integer;
  external 'ReadFile@kernel32.dll stdcall';
function WriteShortcutByte(Handle: THandle; var Buffer: Byte; Count: Cardinal;
  var BytesWritten: Cardinal; Overlapped: THandle): Integer;
  external 'WriteFile@kernel32.dll stdcall';

procedure EnableAdminShortcut(ShortcutPath: String);
var
  Shortcut: TFileStream;
  HeaderSize: AnsiString;
  Flags: Byte;
  BytesTransferred: Cardinal;
begin
  Shortcut := TFileStream.Create(ExpandConstant(ShortcutPath), fmOpenReadWrite or fmShareExclusive);
  try
    SetLength(HeaderSize, 4);
    Shortcut.ReadBuffer(HeaderSize, 4);
    if (Shortcut.Size < ShellLinkHeaderSize) or (HeaderSize <> #76#0#0#0) then
      RaiseException('Invalid iPhoneView desktop shortcut.');

    { SLDF_RUNAS_USER ($2000) is in the second byte of LinkFlags. }
    Shortcut.Position := RunAsUserByteOffset;
    if (ReadShortcutByte(Shortcut.Handle, Flags, 1, BytesTransferred, 0) = 0) or
       (BytesTransferred <> 1) then
      RaiseException('Could not read iPhoneView desktop shortcut flags.');
    Flags := Byte(Cardinal(Flags) or Cardinal(RunAsUserBit));
    Shortcut.Position := RunAsUserByteOffset;
    if (WriteShortcutByte(Shortcut.Handle, Flags, 1, BytesTransferred, 0) = 0) or
       (BytesTransferred <> 1) then
      RaiseException('Could not enable administrator mode for the iPhoneView desktop shortcut.');
  finally
    Shortcut.Free;
  end;
end;

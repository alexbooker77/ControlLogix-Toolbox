#ifndef SourceDir
  #error "Pass /DSourceDir=<absolute path to dist> to ISCC."
#endif

#ifndef AppVersion
  #define AppVersion "0.6.0"
#endif
#define ChannelAppId "{{A2D4D98C-9E09-493A-81FB-6E11FBB51F52}"
#define ChannelAppName "ControlLogix Toolbox"
#define ChannelFolder "ControlLogix Toolbox"
#define ChannelWorkerFolder "LogixToolbox"
#define ChannelInstaller "ControlLogixToolbox-Setup-win-x64"

[Setup]
AppId={#ChannelAppId}
AppName={#ChannelAppName}
AppVersion={#AppVersion}
AppPublisher=ControlLogix Toolbox contributors
DefaultDirName={localappdata}\Programs\{#ChannelFolder}
DefaultGroupName={#ChannelAppName}
UninstallDisplayIcon={app}\ControlLogixToolbox.exe
OutputDir={#SourceDir}\installer
OutputBaseFilename={#ChannelInstaller}
Compression=lzma2
SolidCompression=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
WizardStyle=modern
DisableProgramGroupPage=yes
SetupLogging=yes
CloseApplications=yes
RestartApplications=yes

[Files]
Source: "{#SourceDir}\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#ChannelAppName}"; Filename: "{app}\ControlLogixToolbox.exe"
Name: "{autodesktop}\{#ChannelAppName}"; Filename: "{app}\ControlLogixToolbox.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"

[Run]
Filename: "{app}\ControlLogixToolbox.exe"; Description: "Launch ControlLogix Toolbox"; Flags: nowait postinstall skipifsilent

[Code]
// Optional SDK prerequisites are shown, but are NOT install blockers:
// basic L5X functions are self-contained and the .NET runtime is bundled.
var
  PrereqPage: TWizardPage;
  PrereqLabel: TNewStaticText;

function HasDotNet10Sdk: Boolean;
var
  FindRec: TFindRec;
begin
  Result := FindFirst(ExpandConstant('{commonpf64}\dotnet\sdk\10.*'), FindRec);
  if Result then
    FindClose(FindRec);
end;

function OptionalStatus(IsPresent: Boolean): String;
begin
  if IsPresent then
    Result := 'Detected'
  else
    Result := 'Not detected (optional; needed for ACD conversion setup)';
end;

procedure InitializeWizard;
var
  PackagesFound: Boolean;
  SdkFound: Boolean;
  WorkerFound: Boolean;
  Text: String;
  RockwellFind: TFindRec;
begin
  SdkFound := HasDotNet10Sdk();
  PackagesFound := FindFirst('C:\Users\Public\Documents\Studio 5000\Logix Designer SDK\dotnet\RockwellAutomation.LogixDesigner.CSClient.*.nupkg', RockwellFind);
  if PackagesFound then
    FindClose(RockwellFind);
  WorkerFound := FileExists(ExpandConstant('{localappdata}\{#ChannelWorkerFolder}\SdkWorker\LogixToolbox.SdkWorker.exe'));

  PrereqPage := CreateCustomPage(wpWelcome, 'Prerequisite checks',
    'We checked the optional Rockwell SDK components on this PC.');
  PrereqLabel := TNewStaticText.Create(PrereqPage);
  PrereqLabel.Parent := PrereqPage.Surface;
  PrereqLabel.Left := ScaleX(0);
  PrereqLabel.Top := ScaleY(8);
  PrereqLabel.Width := PrereqPage.SurfaceWidth;
  PrereqLabel.Height := ScaleY(260);
  PrereqLabel.AutoSize := False;
  PrereqLabel.WordWrap := True;
  Text := 'Windows x64: supported by this installer' + #13#10 +
          '.NET runtime: bundled inside ControlLogix Toolbox (no separate install)' + #13#10 + #13#10 +
          '.NET 10 SDK: ' + OptionalStatus(SdkFound) + #13#10 +
          'Rockwell Logix Designer SDK files: ' + OptionalStatus(PackagesFound) + #13#10 +
          'Local ACD conversion worker: ' + OptionalStatus(WorkerFound) + #13#10 + #13#10 +
          'You can continue without these optional items and use Extract/Build L5X.' + #13#10 +
          'For ACD conversion, install a compatible licensed Rockwell SDK and .NET 10 SDK, ' +
          'then open ControlLogix Toolbox > Convert ACD to L5X > Configure Rockwell SDK integration.' + #13#10 + #13#10 +
          'These checks look for installed files only; they do not verify SDK licensing ' +
          'or project/firmware compatibility.';
  PrereqLabel.Caption := Text;
end;

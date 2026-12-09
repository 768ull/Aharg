#define AppName "Algorithomus"
#define AppVersion GetEnv("APP_VERSION")
#define AppPublisher "Algorithomus"

#ifdef OfflineBuild
  #define SetupFileName "Algorithomus-Windows-Offline-Setup-{#AppVersion}"
  #define WebViewInstallerPath "payload\MicrosoftEdgeWebView2RuntimeInstallerX64.exe"
  #define WebViewInstallerName "MicrosoftEdgeWebView2RuntimeInstallerX64.exe"
  #define DotNetInstallerPath "payload\NDP48-x86-x64-AllOS-ENU.exe"
  #define DotNetInstallerName "NDP48-x86-x64-AllOS-ENU.exe"
#else
  #define SetupFileName "Algorithomus-Windows-Setup-{#AppVersion}"
  #define WebViewInstallerPath "payload\MicrosoftEdgeWebView2Setup.exe"
  #define WebViewInstallerName "MicrosoftEdgeWebView2Setup.exe"
  #define DotNetInstallerPath "payload\NDP48-Web.exe"
  #define DotNetInstallerName "NDP48-Web.exe"
#endif

[Setup]
AppId={{D2EA2297-522F-46B5-92F9-7F80B9D41B5A}}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\Algorithomus
DefaultGroupName=Algorithomus
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
MinVersion=10.0.17763
PrivilegesRequired=admin
OutputDir=..\..\dist
OutputBaseFilename={#SetupFileName}
SetupIconFile=..\app\Assets\Algorithomus.ico
UninstallDisplayIcon={app}\Algorithomus.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ChangesAssociations=no

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "Criar atalho na área de trabalho"; GroupDescription: "Atalhos adicionais:"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion
Source: "{#WebViewInstallerPath}"; DestDir: "{tmp}"; Flags: deleteafterinstall
Source: "{#DotNetInstallerPath}"; DestDir: "{tmp}"; Flags: deleteafterinstall

[Icons]
Name: "{autoprograms}\Algorithomus"; Filename: "{app}\Algorithomus.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Algorithomus"; Filename: "{app}\Algorithomus.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{tmp}\{#DotNetInstallerName}"; Parameters: "/q /norestart"; StatusMsg: "Instalando o Microsoft .NET Framework 4.8..."; Flags: runhidden waituntilterminated; Check: not IsNet48OrGreater
Filename: "{tmp}\{#WebViewInstallerName}"; Parameters: "/silent /install"; StatusMsg: "Instalando o Microsoft Edge WebView2 Runtime..."; Flags: runhidden waituntilterminated; Check: not IsWebView2RuntimeInstalled
Filename: "{app}\Algorithomus.exe"; Description: "Iniciar o Algorithomus"; Flags: nowait postinstall skipifsilent runascurrentuser

[Code]
function IsNet48OrGreater: Boolean;
var
  ReleaseNumber: Cardinal;
begin
  Result :=
    (RegQueryDWordValue(HKLM64, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', ReleaseNumber) and (ReleaseNumber >= 528040)) or
    (RegQueryDWordValue(HKLM32, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', ReleaseNumber) and (ReleaseNumber >= 528040));
end;

function IsWebView2RuntimeInstalled: Boolean;
var
  Version: string;
  Found: Boolean;
begin
  Version := '';
  Found :=
    RegQueryStringValue(HKLM64, 'SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version) or
    RegQueryStringValue(HKLM64, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version) or
    RegQueryStringValue(HKLM32, 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version) or
    RegQueryStringValue(HKCU, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version);
  Result := Found and (Version <> '') and (Version <> '0.0.0.0');
end;

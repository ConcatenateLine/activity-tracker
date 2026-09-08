; ActivityTracker Installer Script
; Requires Inno Setup 6+

[Setup]
AppName=Activity Tracker
AppVersion=1.0.0
DefaultDirName={localappdata}\ActivityTracker
DefaultGroupName=Activity Tracker
OutputBaseFilename=ActivityTrackerSetup
Compression=lzma
SolidCompression=yes
PrivilegesRequired=lowest
; Run as current user, no admin required
UninstallDisplayIcon={app}\ActivityTracker.exe

[Files]
; Main executable
Source: "..\src\ActivityTracker\bin\Release\net6.0-windows\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
; PowerShell module
Source: "..\src\ActivityTracker.psm1"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userstartup}\Activity Tracker"; Filename: "{app}\ActivityTracker.exe"; WorkingDir: "{app}"
Name: "{group}\Activity Tracker"; Filename: "{app}\ActivityTracker.exe"; WorkingDir: "{app}"
Name: "{group}\Uninstall Activity Tracker"; Filename: "{uninstallexe}"

[Run]
; Run the application after installation
Filename: "{app}\ActivityTracker.exe"; Description: "Launch Activity Tracker"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Delete database on uninstall (optional - comment out to keep data)
Type: filesandordirs; Name: "{app}\activity.db"

[Code]
procedure InitializeWizard;
begin
  // Set wizard images and style
  WizardForm.WizardSmallBitmapImage.Bitmap.LoadFromFile(ExpandConstant('{tmp}\small.bmp'));
  WizardForm.WizardBitmapImage.Bitmap.LoadFromFile(ExpandConstant('{tmp}\large.bmp'));
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  PowerShellProfile: String;
  ModuleLine: String;
  ProfileContent: String;
begin
  if CurStep = ssPostInstall then
  begin
    // Add PowerShell module to user's profile
    PowerShellProfile := ExpandConstant('{userprofile}\Documents\WindowsPowerShell\Microsoft.PowerShell_profile.ps1');
    
    if FileExists(PowerShellProfile) then
    begin
      ProfileContent := LoadStringFromFile(PowerShellProfile);
      
      // Check if module is already imported
      if Pos('ActivityTracker.psm1', ProfileContent) = 0 then
      begin
        ModuleLine := #13#10 + '. "' + ExpandConstant('{app}') + '\ActivityTracker.psm1"' + #13#10;
        SaveStringToFile(PowerShellProfile, ModuleLine, True);
      end;
    end
    else
    begin
      // Create profile directory if it doesn't exist
      ForceDirectories(ExtractFilePath(PowerShellProfile));
      
      // Create new profile with module import
      ModuleLine := '. "' + ExpandConstant('{app}') + '\ActivityTracker.psm1"' + #13#10;
      SaveStringToFile(PowerShellProfile, ModuleLine, False);
    end;
  end;
end;

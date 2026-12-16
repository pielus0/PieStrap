; PieStrap kurulum betiği (Inno Setup 6)
#define MyAppName "PieStrap"
; build.ps1 gerçek sürümü /DMyAppVersion=... ile verir (csproj <Version> değeri).
#ifndef MyAppVersion
  #define MyAppVersion "0.1.0"
#endif
#ifndef MyAppPublishDir
  #define MyAppPublishDir "..\publish"
#endif
#define MyAppExe "PieStrap.exe"

[Setup]
AppId={{B5C8F0A1-3D2E-4F7A-9C61-7E2A5D8B1F34}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppName}
DefaultDirName={localappdata}\Programs\{#MyAppName}
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=PieStrap-Setup
Compression=lzma2
SolidCompression=yes
; Windows temasına uyan modern sihirbaz, uygulamanın kendi simgesi ve biraz daha ferah sayfa ölçüsü.
WizardStyle=modern dark includetitlebar
WizardBackColor=#180B22
WizardBackColorDynamicDark=#180B22
WizardSizePercent=120,110
WizardSmallImageFile=..\assets\installer-small.bmp
WizardSmallImageBackColor=#180B22
SetupIconFile=..\src\PieStrap\Assets\PieStrap.ico
UninstallDisplayIcon={app}\{#MyAppExe}
CloseApplications=yes

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopShortcut}"; Flags: unchecked
Name: "startmenuicon"; Description: "{cm:StartMenuShortcut}"; Flags: unchecked

[Files]
Source: "{#MyAppPublishDir}\{#MyAppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: startmenuicon
Name: "{autoprograms}\{#MyAppName}\PieStrap'i Kaldır"; Filename: "{uninstallexe}"; Tasks: startmenuicon
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[CustomMessages]
english.InstallHeading=Choose where to install to
english.InstallDescription=PieStrap will be installed to this folder. You can change the location or keep the recommended default.
english.Browse=Browse
english.Reset=Reset
english.Shortcuts=Shortcuts
english.ShortcutsDescription=Choose which shortcuts to create.
english.DesktopShortcut=Desktop icon
english.StartMenuShortcut=Start Menu icon
english.WelcomeStep=Welcome
english.InstallStep=Install
english.CompletionStep=Completion
english.WelcomeHeading=Welcome
english.WelcomeDescription=Thank you for choosing PieStrap. This quick setup will install the launcher and prepare Roblox links to open through PieStrap.
english.FolderPrompt=Choose the installation folder
turkish.InstallHeading=Kurulum konumunu seç
turkish.InstallDescription=PieStrap bu klasöre kurulacak. Konumu değiştirebilir veya önerilen klasörü kullanabilirsin.
turkish.Browse=Göz at
turkish.Reset=Varsayılan
turkish.Shortcuts=Kısayollar
turkish.ShortcutsDescription=Oluşturulacak kısayolları seç.
turkish.DesktopShortcut=Masaüstü simgesi
turkish.StartMenuShortcut=Başlat menüsü simgesi
turkish.WelcomeStep=Karşılama
turkish.InstallStep=Kurulum
turkish.CompletionStep=Tamamlandı
turkish.WelcomeHeading=Hoş geldin
turkish.WelcomeDescription=PieStrap'i seçtiğin için teşekkürler. Bu kısa kurulum başlatıcıyı yükler ve Roblox bağlantılarını PieStrap üzerinden açılacak şekilde hazırlar.
turkish.FolderPrompt=Kurulum klasörünü seç
english.FinishedHeading=PieStrap is ready!
english.FinishedDescription=Roblox will be installed the first time you start it through PieStrap. Choose what you would like to do next.
english.ConfigurePieStrap=Open PieStrap settings
english.InstallAndLaunchRoblox=Install and launch Roblox
turkish.FinishedHeading=PieStrap hazır!
turkish.FinishedDescription=Roblox, PieStrap üzerinden ilk kez başlatıldığında kurulacak. Şimdi ne yapmak istediğini seç.
turkish.ConfigurePieStrap=PieStrap ayarlarını aç
turkish.InstallAndLaunchRoblox=Roblox'u kur ve başlat

[Run]
; Roblox bağlantılarını PieStrap'e yönlendir (önceki işleyici yedeklenir).
Filename: "{app}\{#MyAppExe}"; Parameters: "--register"; Flags: runhidden
Filename: "{app}\{#MyAppExe}"; Description: "{cm:ConfigurePieStrap}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\{#MyAppExe}"; Parameters: "roblox-player:1+launchmode:app"; Description: "{cm:InstallAndLaunchRoblox}"; Flags: nowait postinstall skipifsilent unchecked

[UninstallRun]
; Kaldırırken önceki işleyiciyi geri yükle.
Filename: "{app}\{#MyAppExe}"; Parameters: "--unregister"; Flags: runhidden; RunOnceId: "PieStrapUnregister"

[Code]
var
  InstallOptionsPage: TWizardPage;
  InstallPathEdit: TNewEdit;
  DesktopShortcutCheck: TNewCheckBox;
  StartMenuShortcutCheck: TNewCheckBox;
  SidebarPanel: TPanel;
  SelectedStepBar: TPanel;
  WelcomeStepText, InstallStepText, CompletionStepText: TNewStaticText;
  ConfigureActionButton, InstallRobloxActionButton: TNewButton;

function SendMessage(hWnd: HWND; Msg: UINT; wParam: Longint; lParam: Longint): Longint;
  external 'SendMessageW@user32.dll stdcall';

procedure ConfigureActionClick(Sender: TObject);
begin
  if WizardForm.RunList.Items.Count > 0 then begin
    WizardForm.RunList.Checked[0] := True;
    if WizardForm.RunList.Items.Count > 1 then
      WizardForm.RunList.Checked[1] := False;
  end;
  SendMessage(WizardForm.NextButton.Handle, $00F5, 0, 0);
end;

procedure InstallRobloxActionClick(Sender: TObject);
begin
  if WizardForm.RunList.Items.Count > 1 then begin
    WizardForm.RunList.Checked[0] := False;
    WizardForm.RunList.Checked[1] := True;
  end;
  SendMessage(WizardForm.NextButton.Handle, $00F5, 0, 0);
end;

procedure BrowseInstallPathClick(Sender: TObject);
var
  Directory: String;
begin
  Directory := InstallPathEdit.Text;
  if BrowseForFolder(ExpandConstant('{cm:FolderPrompt}'), Directory, False) then
    InstallPathEdit.Text := Directory;
end;

procedure ResetInstallPathClick(Sender: TObject);
begin
  InstallPathEdit.Text := ExpandConstant('{localappdata}\Programs\{#MyAppName}');
end;

procedure AddStepLabel(var LabelControl: TNewStaticText; const CaptionText: String; const TopPosition: Integer);
begin
  LabelControl := TNewStaticText.Create(WizardForm);
  LabelControl.Parent := SidebarPanel;
  LabelControl.Left := ScaleX(22);
  LabelControl.Top := ScaleY(TopPosition);
  LabelControl.Width := ScaleX(128);
  LabelControl.Height := ScaleY(34);
  LabelControl.Caption := CaptionText;
  LabelControl.Font.Name := 'Segoe UI';
  LabelControl.Font.Size := 10;
  LabelControl.Font.Color := $00F5F3F7;
end;

procedure UpdateSidebar(const PageID: Integer);
begin
  if (PageID = wpWelcome) then begin
    SelectedStepBar.Top := ScaleY(24);
    WelcomeStepText.Font.Color := $00FFFFFF;
    InstallStepText.Font.Color := $00AFA8B5;
    CompletionStepText.Font.Color := $00AFA8B5;
  end else if (PageID = wpFinished) then begin
    SelectedStepBar.Top := ScaleY(108);
    WelcomeStepText.Font.Color := $00AFA8B5;
    InstallStepText.Font.Color := $00AFA8B5;
    CompletionStepText.Font.Color := $00FFFFFF;
  end else begin
    SelectedStepBar.Top := ScaleY(66);
    WelcomeStepText.Font.Color := $00AFA8B5;
    InstallStepText.Font.Color := $00FFFFFF;
    CompletionStepText.Font.Color := $00AFA8B5;
  end;
end;

procedure InitializeWizard;
var
  HeaderText, DescriptionText: TNewStaticText;
  PathPanel, ShortcutsPanel, DesktopPanel, StartMenuPanel: TPanel;
  BrowseButton, ResetButton: TNewButton;
begin
  WizardForm.ClientWidth := ScaleX(820);
  WizardForm.ClientHeight := ScaleY(550);
  WizardForm.MainPanel.Visible := False;
  WizardForm.WelcomeLabel1.Caption := ExpandConstant('{cm:WelcomeHeading}');
  WizardForm.WelcomeLabel1.Font.Name := 'Segoe UI';
  WizardForm.WelcomeLabel1.Font.Size := 20;
  WizardForm.WelcomeLabel1.Font.Style := [fsBold];
  WizardForm.WelcomeLabel1.Font.Color := $00FFFFFF;
  WizardForm.WelcomeLabel2.Caption := ExpandConstant('{cm:WelcomeDescription}');
  WizardForm.WelcomeLabel2.Font.Name := 'Segoe UI';
  WizardForm.WelcomeLabel2.Font.Size := 10;
  WizardForm.WelcomeLabel2.Font.Color := $00E3DDE8;
  WizardForm.WelcomeLabel2.WordWrap := True;

  SidebarPanel := TPanel.Create(WizardForm);
  SidebarPanel.Parent := WizardForm;
  SidebarPanel.Left := 0;
  SidebarPanel.Top := 0;
  SidebarPanel.Width := ScaleX(160);
  SidebarPanel.Height := WizardForm.ClientHeight - ScaleY(52);
  SidebarPanel.BevelOuter := bvNone;
  SidebarPanel.Color := $0020112A;

  WizardForm.InnerNotebook.Left := SidebarPanel.Width;
  WizardForm.InnerNotebook.Width := WizardForm.ClientWidth - SidebarPanel.Width;
  WizardForm.InnerNotebook.Top := 0;
  WizardForm.InnerNotebook.Height := SidebarPanel.Height;
  WizardForm.InnerNotebook.BringToFront;

  AddStepLabel(WelcomeStepText, '①  ' + ExpandConstant('{cm:WelcomeStep}'), 24);
  AddStepLabel(InstallStepText, '②  ' + ExpandConstant('{cm:InstallStep}'), 66);
  AddStepLabel(CompletionStepText, '③  ' + ExpandConstant('{cm:CompletionStep}'), 108);
  SelectedStepBar := TPanel.Create(WizardForm);
  SelectedStepBar.Parent := SidebarPanel;
  SelectedStepBar.Left := 0;
  SelectedStepBar.Top := ScaleY(24);
  SelectedStepBar.Width := ScaleX(3);
  SelectedStepBar.Height := ScaleY(30);
  SelectedStepBar.BevelOuter := bvNone;
  SelectedStepBar.Color := $00FF9B55;

  InstallOptionsPage := CreateCustomPage(wpWelcome, ExpandConstant('{cm:InstallStep}'), '');

  HeaderText := TNewStaticText.Create(WizardForm);
  HeaderText.Parent := InstallOptionsPage.Surface;
  HeaderText.Left := ScaleX(10);
  HeaderText.Top := ScaleY(12);
  HeaderText.Width := ScaleX(610);
  HeaderText.Height := ScaleY(32);
  HeaderText.Caption := ExpandConstant('{cm:InstallHeading}');
  HeaderText.Font.Name := 'Segoe UI';
  HeaderText.Font.Size := 18;
  HeaderText.Font.Style := [fsBold];
  HeaderText.Font.Color := $00FFFFFF;

  DescriptionText := TNewStaticText.Create(WizardForm);
  DescriptionText.Parent := InstallOptionsPage.Surface;
  DescriptionText.Left := ScaleX(10);
  DescriptionText.Top := ScaleY(50);
  DescriptionText.Width := ScaleX(610);
  DescriptionText.Height := ScaleY(42);
  DescriptionText.Caption := ExpandConstant('{cm:InstallDescription}');
  DescriptionText.Font.Name := 'Segoe UI';
  DescriptionText.Font.Size := 9;
  DescriptionText.Font.Color := $00D4CFD8;
  DescriptionText.WordWrap := True;

  PathPanel := TPanel.Create(WizardForm);
  PathPanel.Parent := InstallOptionsPage.Surface;
  PathPanel.Left := ScaleX(10);
  PathPanel.Top := ScaleY(103);
  PathPanel.Width := ScaleX(610);
  PathPanel.Height := ScaleY(62);
  PathPanel.BevelOuter := bvNone;
  PathPanel.Color := $00271B31;

  InstallPathEdit := TNewEdit.Create(WizardForm);
  InstallPathEdit.Parent := PathPanel;
  InstallPathEdit.Left := ScaleX(10);
  InstallPathEdit.Top := ScaleY(14);
  InstallPathEdit.Width := ScaleX(380);
  InstallPathEdit.Height := ScaleY(30);
  InstallPathEdit.Text := ExpandConstant('{localappdata}\Programs\{#MyAppName}');
  InstallPathEdit.Color := $0031263A;
  InstallPathEdit.Font.Color := $00F5F3F7;

  BrowseButton := TNewButton.Create(WizardForm);
  BrowseButton.Parent := PathPanel;
  BrowseButton.Left := ScaleX(400);
  BrowseButton.Top := ScaleY(13);
  BrowseButton.Width := ScaleX(95);
  BrowseButton.Height := ScaleY(31);
  BrowseButton.Caption := ExpandConstant('{cm:Browse}');
  BrowseButton.OnClick := @BrowseInstallPathClick;

  ResetButton := TNewButton.Create(WizardForm);
  ResetButton.Parent := PathPanel;
  ResetButton.Left := ScaleX(505);
  ResetButton.Top := ScaleY(13);
  ResetButton.Width := ScaleX(92);
  ResetButton.Height := ScaleY(31);
  ResetButton.Caption := ExpandConstant('{cm:Reset}');
  ResetButton.OnClick := @ResetInstallPathClick;

  ShortcutsPanel := TPanel.Create(WizardForm);
  ShortcutsPanel.Parent := InstallOptionsPage.Surface;
  ShortcutsPanel.Left := ScaleX(10);
  ShortcutsPanel.Top := ScaleY(194);
  ShortcutsPanel.Width := ScaleX(610);
  ShortcutsPanel.Height := ScaleY(92);
  ShortcutsPanel.BevelOuter := bvNone;
  ShortcutsPanel.Color := $00180B22;

  HeaderText := TNewStaticText.Create(WizardForm);
  HeaderText.Parent := ShortcutsPanel;
  HeaderText.Left := ScaleX(12);
  HeaderText.Top := ScaleY(8);
  HeaderText.Width := ScaleX(540);
  HeaderText.Height := ScaleY(23);
  HeaderText.Caption := ExpandConstant('{cm:Shortcuts}');
  HeaderText.Font.Name := 'Segoe UI';
  HeaderText.Font.Size := 12;
  HeaderText.Font.Style := [fsBold];
  HeaderText.Font.Color := $00FFFFFF;

  DescriptionText := TNewStaticText.Create(WizardForm);
  DescriptionText.Parent := ShortcutsPanel;
  DescriptionText.Left := ScaleX(12);
  DescriptionText.Top := ScaleY(33);
  DescriptionText.Width := ScaleX(550);
  DescriptionText.Height := ScaleY(20);
  DescriptionText.Caption := ExpandConstant('{cm:ShortcutsDescription}');
  DescriptionText.Font.Name := 'Segoe UI';
  DescriptionText.Font.Size := 9;
  DescriptionText.Font.Color := $00C9C2CF;

  DesktopPanel := TPanel.Create(WizardForm);
  DesktopPanel.Parent := ShortcutsPanel;
  DesktopPanel.Left := ScaleX(12);
  DesktopPanel.Top := ScaleY(57);
  DesktopPanel.Width := ScaleX(276);
  DesktopPanel.Height := ScaleY(28);
  DesktopPanel.BevelOuter := bvNone;
  DesktopPanel.Color := $00271B31;

  DesktopShortcutCheck := TNewCheckBox.Create(WizardForm);
  DesktopShortcutCheck.Parent := DesktopPanel;
  DesktopShortcutCheck.Left := ScaleX(8);
  DesktopShortcutCheck.Top := ScaleY(4);
  DesktopShortcutCheck.Width := ScaleX(260);
  DesktopShortcutCheck.Height := ScaleY(22);
  DesktopShortcutCheck.Caption := ExpandConstant('{cm:DesktopShortcut}');
  DesktopShortcutCheck.Checked := True;
  DesktopShortcutCheck.Font.Color := $00F5F3F7;

  StartMenuPanel := TPanel.Create(WizardForm);
  StartMenuPanel.Parent := ShortcutsPanel;
  StartMenuPanel.Left := ScaleX(300);
  StartMenuPanel.Top := ScaleY(57);
  StartMenuPanel.Width := ScaleX(298);
  StartMenuPanel.Height := ScaleY(28);
  StartMenuPanel.BevelOuter := bvNone;
  StartMenuPanel.Color := $00271B31;

  StartMenuShortcutCheck := TNewCheckBox.Create(WizardForm);
  StartMenuShortcutCheck.Parent := StartMenuPanel;
  StartMenuShortcutCheck.Left := ScaleX(8);
  StartMenuShortcutCheck.Top := ScaleY(4);
  StartMenuShortcutCheck.Width := ScaleX(280);
  StartMenuShortcutCheck.Height := ScaleY(22);
  StartMenuShortcutCheck.Caption := ExpandConstant('{cm:StartMenuShortcut}');
  StartMenuShortcutCheck.Checked := True;
  StartMenuShortcutCheck.Font.Color := $00F5F3F7;

  ConfigureActionButton := TNewButton.Create(WizardForm);
  ConfigureActionButton.Parent := WizardForm.FinishedPage;
  ConfigureActionButton.Left := ScaleX(10);
  ConfigureActionButton.Top := ScaleY(205);
  ConfigureActionButton.Width := ScaleX(610);
  ConfigureActionButton.Height := ScaleY(56);
  ConfigureActionButton.Caption := ExpandConstant('{cm:ConfigurePieStrap}');
  ConfigureActionButton.Font.Name := 'Segoe UI';
  ConfigureActionButton.Font.Size := 11;
  ConfigureActionButton.OnClick := @ConfigureActionClick;

  InstallRobloxActionButton := TNewButton.Create(WizardForm);
  InstallRobloxActionButton.Parent := WizardForm.FinishedPage;
  InstallRobloxActionButton.Left := ScaleX(10);
  InstallRobloxActionButton.Top := ScaleY(273);
  InstallRobloxActionButton.Width := ScaleX(610);
  InstallRobloxActionButton.Height := ScaleY(56);
  InstallRobloxActionButton.Caption := ExpandConstant('{cm:InstallAndLaunchRoblox}');
  InstallRobloxActionButton.Font.Name := 'Segoe UI';
  InstallRobloxActionButton.Font.Size := 11;
  InstallRobloxActionButton.OnClick := @InstallRobloxActionClick;
  UpdateSidebar(wpWelcome);
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = wpSelectDir) or (PageID = wpSelectTasks);
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  UpdateSidebar(CurPageID);
  if CurPageID = wpFinished then begin
    WizardForm.FinishedHeadingLabel.Caption := ExpandConstant('{cm:FinishedHeading}');
    WizardForm.FinishedLabel.Caption := ExpandConstant('{cm:FinishedDescription}');
    WizardForm.RunList.Visible := False;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  SelectedTasks: String;
begin
  Result := True;
  if CurPageID = InstallOptionsPage.ID then begin
    if Trim(InstallPathEdit.Text) = '' then begin
      MsgBox(ExpandConstant('{cm:FolderPrompt}'), mbError, MB_OK);
      Result := False;
      Exit;
    end;
    WizardForm.DirEdit.Text := Trim(InstallPathEdit.Text);
    SelectedTasks := '';
    if DesktopShortcutCheck.Checked then
      SelectedTasks := 'desktopicon';
    if StartMenuShortcutCheck.Checked then begin
      if SelectedTasks <> '' then
        SelectedTasks := SelectedTasks + ',';
      SelectedTasks := SelectedTasks + 'startmenuicon';
    end;
    WizardSelectTasks(SelectedTasks);
  end;
end;

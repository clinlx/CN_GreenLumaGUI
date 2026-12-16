using CN_GreenLumaGUI.Messages;
using CN_GreenLumaGUI.Models;
using CN_GreenLumaGUI.Pages;
using CN_GreenLumaGUI.tools;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using CN_GreenLumaGUI.Windows;
using System.Windows;

namespace CN_GreenLumaGUI.ViewModels
{
    public class SettingsPageViewModel : ObservableObject
    {
        private readonly SettingsPage page;
		private readonly ObservableCollection<LanguageOption> languageOptions;
		private readonly ObservableCollection<BitModeOption> bitModeOptions;
		private LanguageOption? selectedLanguage;
		private BitModeOption? selectedBitMode;
		public SettingsPageViewModel(SettingsPage page)
		{
			this.page = page;
			ChoseSteamPathCmd = new RelayCommand(ChoseSteamPath);
			ExpandAllGameListCmd = new RelayCommand(ExpandAllGameList);
			CloseAllGameListCmd = new RelayCommand(CloseAllGameList);
			ClearGameListCmd = new RelayCommand(ClearGameList);
			OpenGithubCmd = new RelayCommand(OpenGithub);
			OpenLicenseWindowCmd = new RelayCommand(OpenLicenseWindow);
			// OpenStartupNoticeCmd = new RelayCommand(OpenStartupNotice);
			OpenUpdateAddressCmd = new RelayCommand(OpenUpdateAddress);
			RollbackSteamVersionCmd = new RelayCommand(RollbackSteamVersion);
			languageOptions = new ObservableCollection<LanguageOption>(LocalizationService.SupportedLanguages);
			bitModeOptions = new ObservableCollection<BitModeOption>
			{
				new BitModeOption(DataSystem.BitModeAuto, LocalizationService.GetString("Settings_BitModeAuto") ?? "自动"),
				new BitModeOption(DataSystem.BitMode64, "64"),
				new BitModeOption(DataSystem.BitMode32, "32"),
			};
			UpdateSelectedLanguage();
			UpdateSelectedBitMode();
            WeakReferenceMessenger.Default.Register<ConfigChangedMessage>(this, (r, m) =>
            {
                if (m.kind == nameof(DataSystem.LanguageCode))
                {
                    UpdateSelectedLanguage();
                }
                if (m.kind == nameof(DataSystem.Instance.SteamPath))
                {
                    OnPropertyChanged(nameof(SteamPathString));
                }
                if (m.kind == nameof(DataSystem.Instance.DarkMode))
                {
                    OnPropertyChanged(nameof(IsDarkTheme));
                }
                if (m.kind == nameof(DataSystem.Instance.StartWithBak))
                {
                    OnPropertyChanged(nameof(IsStartWithBak));
                }
                if (m.kind == nameof(DataSystem.Instance.ScrollBarEcho))
                {
                    OnPropertyChanged(nameof(IsEchoScrollBar));
                }
                if (m.kind == nameof(DataSystem.Instance.HidePromptText))
                {
                    OnPropertyChanged(nameof(IsHidePromptText));
                }
                if (m.kind == nameof(DataSystem.Instance.ShowManifestDownloadButton))
                {
                    OnPropertyChanged(nameof(IsShowManifestDownloadButton));
                }
                if (m.kind == nameof(DataSystem.Instance.ModifySteamDNS))
                {
                    OnPropertyChanged(nameof(IsModifySteamDNS));
                }
                if (m.kind == nameof(DataSystem.Instance.RunSteamWithAdmin))
                {
                    OnPropertyChanged(nameof(IsRunSteamWithAdmin));
                }
                if (m.kind == nameof(DataSystem.Instance.NewFamilyModel))
                {
                    OnPropertyChanged(nameof(IsNewFamilyModel));
                }
                if (m.kind == nameof(DataSystem.UseFamilyPatch))
                {
                    OnPropertyChanged(nameof(IsUseFamilyPatch));
                }
                if (m.kind == nameof(DataSystem.Instance.ClearSteamAppCache))
                {
                    OnPropertyChanged(nameof(IsClearSteamAppCache));
                }
                if (m.kind == nameof(DataSystem.Instance.SingleConfigFileMode))
                {
                    OnPropertyChanged(nameof(IsSingleConfigFileMode));
                }
                if (m.kind == nameof(DataSystem.GetManifestInfoFromApi))
                {
                    OnPropertyChanged(nameof(GetManifestInfoFromApi));
                }
                if (m.kind == nameof(DataSystem.EchoStartSteamNormalButton))
                {
                    OnPropertyChanged(nameof(EchoStartSteamNormalButton));
                }
                if (m.kind == nameof(DataSystem.SkipSteamUpdate))
                {
                    OnPropertyChanged(nameof(SkipSteamUpdate));
                }
                if (m.kind == nameof(DataSystem.BitMode))
                {
                    UpdateSelectedBitMode();
                }
            });
            WeakReferenceMessenger.Default.Register<PageChangedMessage>(this, (r, m) =>
            {
                OnPropertyChanged(nameof(OpenUpdateBtnVisibility));
            });
        }
        //Cmd
        public RelayCommand ChoseSteamPathCmd { get; set; }
        private void ChoseSteamPath()
        {
            SteamPathString = GLFileTools.GetSteamPath_UserChose();
        }
        public RelayCommand ExpandAllGameListCmd { get; set; }
        private void ExpandAllGameList()
        {
            WeakReferenceMessenger.Default.Send(new ExpandedStateChangedMessage(true));
        }
        public RelayCommand CloseAllGameListCmd { get; set; }
        private void CloseAllGameList()
        {
            WeakReferenceMessenger.Default.Send(new ExpandedStateChangedMessage(false));
        }
        public RelayCommand ClearGameListCmd { get; set; }
        private void ClearGameList()
        {
            var warning = string.Format(LocalizationService.GetString("Settings_ClearDataWarning"), OutAPI.TempDir);
            MessageBox.Show(warning,
                            LocalizationService.GetString("Common_Warning"),
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
            //点击确定打开目录
            if (MessageBox.Show(LocalizationService.GetString("Settings_OpenDataFolderPrompt"),
                                LocalizationService.GetString("Common_Information"),
                                MessageBoxButton.YesNo,
                                MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                Process.Start("explorer.exe", OutAPI.TempDir);
            }
        }
        public RelayCommand OpenGithubCmd { get; set; }
        private void OpenGithub()
        {
            OutAPI.OpenInBrowser("https://github.com/clinlx/CN_GreenLumaGUI");
        }
        public RelayCommand OpenLicenseWindowCmd { get; set; }
        /* 暂停启动警告的设置入口。
        public RelayCommand OpenStartupNoticeCmd { get; set; }
        private void OpenStartupNotice()
        {
            var window = new StartupNoticeWindow { Owner = Window.GetWindow(page) };
            window.ShowDialog();
        }
        */
        private void OpenLicenseWindow()
        {
            var win = new LicenseWindow();
            win.Owner = Window.GetWindow(page);
            win.ShowDialog();
        }
        public RelayCommand OpenUpdateAddressCmd { get; set; }
        volatile bool inGetAddr = false;
        private async void OpenUpdateAddress()
        {
            if (inGetAddr) return;
            inGetAddr = true;
            OnPropertyChanged(nameof(OpenUpdateBtnVisibility));
            string? url = null;
            if (DataSystem.Instance.LanguageCode == "zh-CN")
                url = (await SteamWebData.Instance.GetServerDownLoadObj())?.DownUrl ?? null;
            url ??= "https://github.com/clinlx/CN_GreenLumaGUI/releases";
            if (url != null && url != "None")
            {
                OutAPI.OpenInBrowser(url);
                ManagerViewModel.Inform(LocalizationService.GetString("Settings_UpdateOpeningBrowser"));
                await Task.Delay(5000);
            }
            else
            {
                ManagerViewModel.Inform(LocalizationService.GetString("Settings_UpdateFailed"));
            }
            inGetAddr = false;
            OnPropertyChanged(nameof(OpenUpdateBtnVisibility));
        }
        public RelayCommand RollbackSteamVersionCmd { get; set; }
        private static bool isRollbackWindowOpen = false;
        private void RollbackSteamVersion()
        {
            if (isRollbackWindowOpen) return;
            isRollbackWindowOpen = true;
            try
            {
                var win = new DateSelectionWindow();
                var owner = Window.GetWindow(page);
                if (owner != null)
                {
                    win.Owner = owner;
                }
                else
                {
                    win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                }

                win.ShowDialog();

                if (win.DataContext is DateSelectionViewModel vm && vm.IsConfirmed && vm.SelectedDate.HasValue)
                {
                    ManagerViewModel.Inform($"Try Rollback to {vm.SelectedDate.Value:yyyy-MM-dd}");
                    var res = OutAPI.RollbackSteamVersion(vm.SelectedDate.Value, out var time);
                    if (res)
                        ManagerViewModel.Inform($"Rollback Succeeded (SteamVersion: {time:yyyy-MM-dd})");
                    else
                        ManagerViewModel.Inform($"Rollback Failed (SteamVersion: {time:yyyy-MM-dd})");
                }
            }
            finally
            {
                isRollbackWindowOpen = false;
            }
        }
        //Bindings
        public Visibility OpenUpdateBtnVisibility
        {
            get
            {
                if (inGetAddr)
                    return Visibility.Hidden;
                if (!Program.NeedUpdate)
                    return Visibility.Hidden;
                return Visibility.Visible;
            }
        }
        public bool IsDarkTheme
        {
            get { return DataSystem.Instance.DarkMode; }
            set { DataSystem.Instance.DarkMode = value; }
        }
        public bool IsHidePromptText
        {
            get { return DataSystem.Instance.HidePromptText; }
            set { DataSystem.Instance.HidePromptText = value; }
        }
        public bool IsStartWithBak
        {
            get { return DataSystem.Instance.StartWithBak; }
            set { DataSystem.Instance.StartWithBak = value; }
        }
        public bool IsEchoScrollBar
        {
            get { return DataSystem.Instance.ScrollBarEcho; }
            set { DataSystem.Instance.ScrollBarEcho = value; }
        }
        public bool IsModifySteamDNS
        {
            get { return DataSystem.Instance.ModifySteamDNS; }
            set { DataSystem.Instance.ModifySteamDNS = value; }
        }
        public bool IsRunSteamWithAdmin
        {
            get { return DataSystem.Instance.RunSteamWithAdmin; }
            set { DataSystem.Instance.RunSteamWithAdmin = value; }
        }
        public bool IsNewFamilyModel
        {
            get
            {
                return DataSystem.Instance.NewFamilyModel;
            }
            set
            {
                if (value)
                {
                    MessageBox.Show(LocalizationService.GetString("Settings_NewFamilyModeWarning"),
                                    LocalizationService.GetString("Common_Warning"),
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Warning);
                }
                DataSystem.Instance.NewFamilyModel = value;
            }
        }
        public bool IsClearSteamAppCache
        {
            get { return DataSystem.Instance.ClearSteamAppCache; }
            set { DataSystem.Instance.ClearSteamAppCache = value; }
        }
        public bool IsUseFamilyPatch
        {
            get => DataSystem.Instance.UseFamilyPatch;
            set => DataSystem.Instance.UseFamilyPatch = value;
        }
        public bool IsUseGreenLumaWithPatch
        {
            get => DataSystem.Instance.UseGreenLumaWithPatch;
            set => DataSystem.Instance.UseGreenLumaWithPatch = value;
        }
        public bool AutoCloseAfterSteamStart
        {
            get => DataSystem.Instance.AutoCloseAfterSteamStart;
            set => DataSystem.Instance.AutoCloseAfterSteamStart = value;
        }
        public bool AutoInjectAndStartSteam
        {
            get => DataSystem.Instance.AutoInjectAndStartSteam;
            set => DataSystem.Instance.AutoInjectAndStartSteam = value;
        }
        public string CustomSteamLaunchArguments
        {
            get => DataSystem.Instance.CustomSteamLaunchArguments;
            set => DataSystem.Instance.CustomSteamLaunchArguments = value;
        }
        public bool IsSingleConfigFileMode
        {
            get { return DataSystem.Instance.SingleConfigFileMode; }
            set { DataSystem.Instance.SingleConfigFileMode = value; }
        }
        public bool GetManifestInfoFromApi
        {
            get { return DataSystem.Instance.GetManifestInfoFromApi; }
            set { DataSystem.Instance.GetManifestInfoFromApi = value; }
        }
        public bool EchoStartSteamNormalButton
        {
            get { return DataSystem.Instance.EchoStartSteamNormalButton; }
            set { DataSystem.Instance.EchoStartSteamNormalButton = value; }
        }
        public bool SkipSteamUpdate
        {
            get { return DataSystem.Instance.SkipSteamUpdate; }
            set { DataSystem.Instance.SkipSteamUpdate = value; }
        }
        public bool Is32BitMode
        {
            get { return DataSystem.Instance.IsUse32Bit(); }
        }
        public ObservableCollection<BitModeOption> BitModeOptions => bitModeOptions;
        public BitModeOption? SelectedBitMode
        {
            get => selectedBitMode;
            set
            {
                if (value is null)
                    return;
                if (selectedBitMode?.Code == value.Code)
                    return;
                selectedBitMode = value;
                DataSystem.Instance.BitMode = value.Code;
                OnPropertyChanged();
            }
        }
        private void UpdateSelectedBitMode()
        {
            var target = bitModeOptions.FirstOrDefault(option => option.Code == DataSystem.Instance.BitMode)
                         ?? bitModeOptions.FirstOrDefault();
            if (target == null)
                return;
            if (selectedBitMode?.Code == target.Code)
                return;
            selectedBitMode = target;
            OnPropertyChanged(nameof(SelectedBitMode));
        }
        public bool IsShowManifestDownloadButton
        {
            get { return DataSystem.Instance.ShowManifestDownloadButton; }
            set { DataSystem.Instance.ShowManifestDownloadButton = value; }
        }

        public string SteamPathString
        {
            get { return DataSystem.Instance.SteamPath ?? ""; }
            set { DataSystem.Instance.SteamPath = value; }
        }
        public string ProgramVersion
        {
            get { return "v" + Program.Version; }
        }

        public ObservableCollection<LanguageOption> LanguageOptions => languageOptions;

        public LanguageOption? SelectedLanguage
        {
            get => selectedLanguage;
            set
            {
                if (value is null)
                    return;
                if (selectedLanguage?.Code == value.Code)
                    return;
                selectedLanguage = value;

                try
                {
                    // 保存語言設定
                    DataSystem.Instance.LanguageCode = value.Code;
                    DataSystem.Instance.SaveData();
                    // 即時提示語言已套用（不重啟）
                    ManagerViewModel.Inform(LocalizationService.GetString("Settings_LanguageApplied"));
                }
                catch (System.Exception ex)
                {
                    ManagerViewModel.Inform(
                        string.Format(
                            LocalizationService.GetString("Settings_LanguageSaveFailed"),
                            ex.Message));
                }

                OnPropertyChanged();
            }
        }

        private void UpdateSelectedLanguage()
        {
            var target = languageOptions.FirstOrDefault(option => option.Code.Equals(DataSystem.Instance.LanguageCode, System.StringComparison.OrdinalIgnoreCase))
                         ?? languageOptions.FirstOrDefault();
            if (target == null)
                return;
            selectedLanguage = target;
            OnPropertyChanged(nameof(SelectedLanguage));
        }

        // 已改為即時切換語言，不再需要強制重啟邏輯
    }
}

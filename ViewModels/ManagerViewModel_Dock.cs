using CN_GreenLumaGUI.Messages;
using CN_GreenLumaGUI.Models;
using CN_GreenLumaGUI.tools;
using CN_GreenLumaGUI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using System.Windows;
using System.Windows.Controls;
using System.Xml;

namespace CN_GreenLumaGUI.ViewModels
{
    public partial class ManagerViewModel : ObservableObject
    {
        const string defStartButtonColor = "#64bd4d";
        const string closeStartButtonColor = "#f44b56";//ffa754
        const string darkStartButtonColor = "#424242";
        string defStartButtonContent => LocalizationService.GetString("Bottom_Start");
        string closeStartButtonContent => LocalizationService.GetString("Bottom_Close");
        string darkStartButtonContent => LocalizationService.GetString("Bottom_Loading");

        private bool CancelWait { get; set; }

        void DockInit()
        {
            lock (this)
            {
                CancelWait = false;
            }
            UpdateDockWidth();
            StartButtonColor = darkStartButtonColor;
            StartButtonContent = darkStartButtonContent;
            LoadingBarEcho = Visibility.Hidden;
            NormalStartButtonVisibility = DataSystem.Instance.EchoStartSteamNormalButton ? Visibility.Visible : Visibility.Collapsed;
            FAQButtonEcho = DataSystem.Instance.HidePromptText ? Visibility.Collapsed : Visibility.Visible;
            FAQButtonCmd = new RelayCommand(FAQButton);
            StartButtonCmd = new RelayCommand(StartButton);
            NormalStartButtonCmd = new RelayCommand(NormalStartButton);
            NormalRestartButtonCmd = new RelayCommand(NormalRestartButton);
            InjectRestartButtonCmd = new RelayCommand(InjectRestartButton);
            checkedNum = DataSystem.Instance.CheckedNum;

            EchoButtonPromptTextDelay();

            WeakReferenceMessenger.Default.Register<LoadFinishedMessage>(this, (r, m) =>
            {
                StateToStartSteam();
                Thread updateThread = new(UpdateSteamState)
                {
                    IsBackground = true
                };
                updateThread.Start();
                if (DataSystem.Instance.AutoInjectAndStartSteam)
                {
                    Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (DataSystem.Instance.AutoInjectAndStartSteam &&
                            buttonState == "StartSteam" && !IsSteamProcessRunning())
                            StartWithInject();
                    }));
                }
            });
            WeakReferenceMessenger.Default.Register<CheckedNumChangedMessage>(this, (r, m) =>
            {
                CheckedNumNow = DataSystem.Instance.CheckedNum;
            });

            WeakReferenceMessenger.Default.Register<AppPoolChangedMessage>(this, (r, m) =>
            {
                //app池变化时，解锁上限实时更新
                Application.Current?.Dispatcher.Invoke(RefreshMaxUnlockNum);
            });

            WeakReferenceMessenger.Default.Register<DockInformMessage>(this, (r, m) =>
            {
                Application.Current.Dispatcher.Invoke((Action)delegate ()
                {
                    PrivateDockInform(m.messageText);
                });
            });

            WeakReferenceMessenger.Default.Register<ConfigChangedMessage>(this, (r, m) =>
            {
                if (m.kind == "ScrollBarEcho")
                {
                    Application.Current.Dispatcher.Invoke((Action)delegate ()
                    {
                        OnPropertyChanged(nameof(ScrollBarEchoState));
                    });
                }
                if (m.kind == "HidePromptText")
                {
                    ButtonPromptTextEcho = DataSystem.Instance.HidePromptText ? Visibility.Collapsed : Visibility.Visible;
                    FAQButtonEcho = DataSystem.Instance.HidePromptText ? Visibility.Collapsed : Visibility.Visible;
                }
                if (m.kind == "EchoStartSteamNormalButton")
                {
                    NormalStartButtonVisibility = DataSystem.Instance.EchoStartSteamNormalButton ? Visibility.Visible : Visibility.Collapsed;
                }
                if (m.kind == nameof(DataSystem.Instance.LanguageCode))
                {
                    // 當語言變更時，根據當前按鈕狀態更新按鈕文字
                    switch (buttonState)
                    {
                        case "Disable":
                            StartButtonContent = darkStartButtonContent;
                            break;
                        case "StartSteam":
                            StartButtonContent = defStartButtonContent;
                            break;
                        case "CloseSteam":
                            StartButtonContent = closeStartButtonContent;
                            break;
                    }
                    UpdateDockWidth();
                }
            });
        }
        private void UpdateDockWidth()
        {
            if (double.TryParse(LocalizationService.GetString("Window_DockWidth"), out double width))
            {
                DockWidth = width;
            }
            else
            {
                DockWidth = 120;
            }
        }
        public static void Inform(string str)
        {
            WeakReferenceMessenger.Default.Send(new DockInformMessage(str));
        }
        private void PrivateDockInform(string message)
        {
            if (windowFrom.SnackbarInform.MessageQueue is { } messageQueue)
            {
                _ = Task.Factory.StartNew(() =>
                {
                    messageQueue.Clear();
                    messageQueue.Enqueue(message);
                }
                );
            }
        }

        //Binding
        private double dockWidth;
        public double DockWidth
        {
            get { return dockWidth; }
            set
            {
                dockWidth = value;
                OnPropertyChanged();
            }
        }
        public long MaxUnlockNum => DllReader.TotalMaxUnlockNum;
        public void RefreshMaxUnlockNum()
        {
            OnPropertyChanged(nameof(MaxUnlockNum));
            OnPropertyChanged(nameof(CheckedNumColor));
        }

        private long checkedNum;
        public long CheckedNumNow
        {
            get { return checkedNum; }
            set
            {
                checkedNum = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CheckedNumColor));
            }
        }
        public string CheckedNumColor
        {
            get { return checkedNum > MaxUnlockNum ? "#f04a55" : "#4ec9ae"; }
        }
        private string? startButtonColor;
        public string? StartButtonColor
        {
            get { return startButtonColor; }
            set
            {
                startButtonColor = value;
                OnPropertyChanged();
            }
        }
        private string? startButtonContent;
        public string? StartButtonContent
        {
            get { return startButtonContent; }
            set
            {
                startButtonContent = value;
                OnPropertyChanged();
            }
        }

        private Visibility loadingBarEcho;
        public Visibility LoadingBarEcho
        {
            get { return loadingBarEcho; }
            set
            {
                loadingBarEcho = value;
                OnPropertyChanged();
            }
        }

        private Visibility normalStartButtonVisibility;
        public Visibility NormalStartButtonVisibility
        {
            get
            {
                if (buttonState != "StartSteam")
                    return Visibility.Collapsed;
                return normalStartButtonVisibility;
            }
            set
            {
                normalStartButtonVisibility = value;
                OnPropertyChanged();
            }
        }

        private bool isFirstRun = true;
        private Visibility buttonPromptTextEcho;
        public Visibility ButtonPromptTextEcho
        {
            get
            {
                if (buttonState != "StartSteam")
                    return Visibility.Collapsed;
                if (!isFirstRun)
                    return Visibility.Collapsed;
                return buttonPromptTextEcho;
            }
            set
            {
                buttonPromptTextEcho = value;
                OnPropertyChanged();
            }
        }
        private void EchoButtonPromptTextDelay()
        {
            Task.Run(async () =>
            {
                await Task.Delay(10000);
                if (isFirstRun && !DataSystem.Instance.HidePromptText)
                {
                    Application.Current.Dispatcher.Invoke((Action)delegate ()
                    {
                        if (isFirstRun && !DataSystem.Instance.HidePromptText)
                            ButtonPromptTextEcho = Visibility.Visible;
                    });
                }
            });
        }

        private Visibility fAQButtonEcho;
        public Visibility FAQButtonEcho
        {
            get { return fAQButtonEcho; }
            set
            {
                fAQButtonEcho = value;
                OnPropertyChanged();
            }
        }
        //Commands
        private InformWindow? faqWindow;
        public RelayCommand? FAQButtonCmd { get; set; }
        private void FAQButton()
        {
            try
            {
                if (faqWindow is null || faqWindow.IsClosed)
                {
                    string readmeFileName = DataSystem.Instance.LanguageCode switch
                    {
                        "zh-CN" => "README.md",
                        _ => $"README-{DataSystem.Instance.LanguageCode}.md"
                    };
                    string? readme = OutAPI.GetFromRes(readmeFileName) ?? OutAPI.GetFromRes("README-en-US.md");
                    if (readme is null) return;
                    faqWindow = new(LocalizationService.GetString("Window_Title_FAQ"), TextItemModel.CreateListFromMarkDown(readme));
                    // 设为主窗口的子窗口，主窗口关闭时它会一起关闭
                    faqWindow.Owner = windowFrom;
                }
                if (!faqWindow.IsVisible)
                {
                    faqWindow.Show();
                }
                else
                {
                    faqWindow.Close();
                }
            }
            catch { }
        }
        public RelayCommand? StartButtonCmd { get; set; }
        public RelayCommand? NormalStartButtonCmd { get; set; }
        public RelayCommand? NormalRestartButtonCmd { get; set; }
        public RelayCommand? InjectRestartButtonCmd { get; set; }

        private volatile string buttonState = "Disable";
        private int patchCleanupPending = 1;
        private volatile bool launchReadyForDetection;
        private DateTime lastPatchCleanupErrorLog = DateTime.MinValue;
        private readonly object patchPreparationLock = new();
        public static bool SteamRunning => ManagerWindow.ViewModel?.buttonState == "CloseSteam";
        private void StartWithInject()
        {
            //超出上限时提醒
            bool familyPatchMode = DataSystem.Instance.UseFamilyPatch;
            bool launchGreenLuma = !familyPatchMode || (DataSystem.Instance.UseGreenLumaWithPatch && CheckedNumNow > 0);
            if (launchGreenLuma && CheckedNumNow > MaxUnlockNum)
            {
                _ = OutAPI.MsgBox(LocalizationService.GetString("Dock_UnlockLimitExceeded"));
                return;
            }
            //点击开始按钮如果配置中没有路径就读取steam路径
            if (DataSystem.Instance.SteamPath is null or "")
            {
                DataSystem.Instance.SteamPath = GLFileTools.GetSteamPath_Auto();
                if (DataSystem.Instance.SteamPath == "")
                {
                    DataSystem.Instance.SteamPath = null;
                    return;
                }
            }
            lock (this)
            {
                CancelWait = false;
            }
            StateToDisable();
            if (familyPatchMode && !launchGreenLuma)
                Task.Run(() => StartSteamNormal(true));
            else
                Task.Run(() => StartSteamUnlock(familyPatchMode));
        }
        private void StartWithoutInject()
        {
            //点击开始按钮如果配置中没有路径就读取steam路径
            if (DataSystem.Instance.SteamPath is null or "")
            {
                DataSystem.Instance.SteamPath = GLFileTools.GetSteamPath_Auto();
                if (DataSystem.Instance.SteamPath == "")
                {
                    DataSystem.Instance.SteamPath = null;
                    return;
                }
            }
            lock (this)
            {
                CancelWait = false;
            }
            StateToDisable();
            Task.Run(() => StartSteamNormal(false));
        }

        // 启动/关闭 Steam 共用按钮
        private void StartButton()
        {
            if (isFirstRun)
            {
                isFirstRun = false;
                ButtonPromptTextEcho = Visibility.Collapsed;
            }
            switch (buttonState)
            {
                case "StartSteam":
                    StartWithInject();
                    break;
                case "CloseSteam":
                    KillSteam();
                    StateToStartSteam();
                    break;
                default:
                    return;
            }
        }
        // "N" 按钮
        private void NormalStartButton()
        {
            if (isFirstRun)
            {
                isFirstRun = false;
                ButtonPromptTextEcho = Visibility.Collapsed;
            }
            switch (buttonState)
            {
                case "StartSteam":
                    StartWithoutInject();
                    break;
                case "CloseSteam":
                    KillSteam();
                    StateToStartSteam();
                    break;
                default:
                    return;
            }
        }
        // 正常重启：关闭 Steam 并正常启动（不注入）
        private void NormalRestartButton()
        {
            if (buttonState != "CloseSteam") return;
            StartWithoutInject();
        }

        // 注入重启：关闭 Steam，执行注入后启动 Steam
        private void InjectRestartButton()
        {
            if (buttonState != "CloseSteam") return;
            StartWithInject();
        }
        private int lastStartType = 0;
        private int lastStartId = 0;
        private object lastStartLock = new();
        private async Task StartSteamNormal(bool familyPatchMode)
        {
            lastStartType = -1;
            int lastStartSteamTimes = startSteamTimesNormal;
            int nowStartId;
            lock (lastStartLock)
            {
                nowStartId = lastStartId;
                lastStartId++;
            }
            // Check Dirty and Save
            if (DataSystem.Instance.IsConfigDirty)
            {
                DataSystem.Instance.SaveData();
                DataSystem.Instance.IsConfigDirty = false;
            }

            if (!File.Exists(DataSystem.Instance.SteamPath))
            {
                StateToStartSteam();
                await Task.Delay(50);
                _ = OutAPI.MsgBox(LocalizationService.GetString("Dock_SteamPathError"));
                return;
            }

            try
            {
                KillSteam();
                WaitForSteamClientExit();
                ConfigurePatchForLaunch(DataSystem.Instance.SteamPath!, familyPatchMode);
                if (familyPatchMode && !VerifyFamilyPatchFiles(DataSystem.Instance.SteamPath!))
                {
                    StateToStartSteam();
                    return;
                }
            }
            catch (Exception ex)
            {
                StateToStartSteam();
                OutAPI.PrintLog($"Family patch preparation failed: {ex}");
                if (familyPatchMode && !VerifyFamilyPatchFiles(DataSystem.Instance.SteamPath!))
                    return;
                var message = ex is TimeoutException ? ex.Message
                    : string.Format(LocalizationService.GetString("FamilyPatch_ApplyFailed"), ex.Message);
                _ = OutAPI.MsgBox(message, LocalizationService.GetString("Common_Error"));
                return;
            }

            OutAPI.PrintLog(familyPatchMode ? "Start Steam with family patch : begin" : "Start Steam without inject : begin");

            // 正常启动 Steam（不注入）
            var steamProcess = new Process();
            steamProcess.StartInfo.FileName = DataSystem.Instance.SteamPath;
            steamProcess.StartInfo.Arguments = SteamLaunchArguments.Build(
                DataSystem.Instance.SkipSteamUpdate, DataSystem.Instance.CustomSteamLaunchArguments);
            steamProcess.StartInfo.UseShellExecute = false;
            try
            {
                launchReadyForDetection = true;
                steamProcess.Start();
            }
            catch (Exception ex)
            {
                StateToStartSteam();
                OutAPI.PrintLog($"Steam launch failed: {ex}");
                _ = OutAPI.MsgBox(ex.Message, LocalizationService.GetString("Common_Error"));
                return;
            }


            //等待启动，超过时间则认为未成功
            await Task.Delay(2000);
            long waitSeconds = 20;
            while (waitSeconds < 100)
            {
                await Task.Delay(100);
                waitSeconds++;
                if (startSteamTimesNormal != lastStartSteamTimes)
                    break;//启动已经成功则不再等待
            }
            await Task.Delay(1000);
            if (familyPatchMode)
                VerifyFamilyPatchFiles(DataSystem.Instance.SteamPath!);
            if (startSteamTimesNormal == lastStartSteamTimes)
            {
                await Task.Delay(50);
                lock (this)
                {
                    CancelWait = true;
                }
                OutAPI.PrintLog("Start Steam without inject : fail");
            }
            else
            {
                OutAPI.PrintLog("Start Steam without inject : success");
                CloseAfterSteamStartIfEnabled();
            }
            lastStartType = 0;
        }

        private static bool IsSteamProcessRunning()
        {
            var processes = Process.GetProcessesByName("steam");
            try { return processes.Length > 0; }
            finally
            {
                foreach (var process in processes)
                    process.Dispose();
            }
        }

        private void CloseAfterSteamStartIfEnabled()
        {
            if (!DataSystem.Instance.AutoCloseAfterSteamStart) return;
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (DataSystem.Instance.AutoCloseAfterSteamStart && windowFrom.IsVisible && IsSteamProcessRunning())
                    windowFrom.Close();
            }));
        }

        private static bool VerifyFamilyPatchFiles(string steamExePath)
        {
            var damagedFiles = FamilyPatchManager.FindMissingOrChangedFiles(steamExePath);
            if (damagedFiles.Length == 0) return true;
            var fileNames = string.Join(", ", damagedFiles);
            OutAPI.PrintLog($"Family patch files missing or changed: {fileNames}");
            _ = OutAPI.MsgBox(
                string.Format(LocalizationService.GetString("FamilyPatch_FilesMissing"), fileNames),
                LocalizationService.GetString("Common_Warning"));
            return false;
        }
        private void ConfigurePatchForLaunch(string steamExePath, bool familyPatchMode)
        {
            lock (patchPreparationLock)
            {
                FamilyPatchManager.Apply(steamExePath, familyPatchMode);
                var patchOptions = familyPatchMode
                    ? DataSystem.Instance.GetGameDatas()
                        .Where(game => game.UseSpacewar || game.UseFamilyPatchDlc)
                        .ToDictionary(game => game.GameId,
                            game => new PatchLaunchOptions(game.UseSpacewar, game.UseFamilyPatchDlc, game.UseRealAppId))
                    : new Dictionary<long, PatchLaunchOptions>();
                SpacewarLaunchOptions.Apply(steamExePath, patchOptions);
            }
        }
        private async Task StartSteamUnlock(bool familyPatchMode)
        {
            lastStartType = 1;
            bool isNoCheckedGame = false;
            int nowStartSteamTimes = startSteamTimes;
            int nowStartSteamTimesNormal = startSteamTimesNormal;
            int nowStartId;
            lock (lastStartLock)
            {
                nowStartId = lastStartId;
                lastStartId++;
            }
            try
            {
                // Check Dirty and Save
                if (DataSystem.Instance.IsConfigDirty)
                {
                    DataSystem.Instance.SaveData();
                    DataSystem.Instance.IsConfigDirty = false;
                }

                OutAPI.PrintLog(DataSystem.Instance.ToJSON());
                OutAPI.PrintLog($"isLoaded = {DataSystem.isLoaded};isLoadedEnd = {DataSystem.isLoadedEnd};isError = {DataSystem.isError}");
                OutAPI.PrintLog("Task start.");
                if (!File.Exists(DataSystem.Instance.SteamPath))
                {
                    StateToStartSteam();
                    await Task.Delay(50);
                    _ = OutAPI.MsgBox(LocalizationService.GetString("Dock_SteamPathError"));
                    return;
                }
                KillSteam();
                WaitForSteamClientExit();
                ConfigurePatchForLaunch(DataSystem.Instance.SteamPath!, familyPatchMode);
                if (familyPatchMode && !VerifyFamilyPatchFiles(DataSystem.Instance.SteamPath!))
                {
                    StateToStartSteam();
                    return;
                }
                DateTime beginTime = DateTime.Now;
                //解锁模式启动steam
                if (DataSystem.Instance.CheckedNum > 0)
                {
                    OutAPI.PrintLog($"CheckedNum = {DataSystem.Instance.CheckedNum}");
                    OutAPI.PrintLog("GreenLuma ready start.");
                    //清理GreenLuma配置文件
                    GLFileTools.DeleteGreenLumaConfig();
                    await Task.Delay(50);
                    //写入GreenLuma配置文件
                    if (!GLFileTools.WriteGreenLumaConfig(DataSystem.Instance.SteamPath, DataSystem.Instance.SkipSteamUpdate))
                    {
                        StateToStartSteam();
                        _ = OutAPI.MsgBox(LocalizationService.GetString("Dock_WriteFailed"));
                        return;
                    }
                    await Task.Delay(50);
                    //检测GreenLuma完整性
                    if (!GLFileTools.IsGreenLumaReady())
                    {
                        //GLFileTools.DeleteGreenLumaConfig();
                        StateToStartSteam();
                        await Task.Delay(50);
                        _ = OutAPI.MsgBox(LocalizationService.GetString("Dock_FileMissing"));
                        return;
                    }
                    //throw new Exception();//测试模拟异常
                    //启动GreenLuma
                    OutAPI.PrintLog("GreenLuma start.");
                    launchReadyForDetection = true;
                    int exitCode;
                    bool withBak = DataSystem.Instance.StartWithBak;
                    bool withAdmin = DataSystem.Instance.RunSteamWithAdmin;
                    if (withBak)
                    {
                        exitCode = GLFileTools.StartGreenLuma_Bak(withAdmin);
                    }
                    else
                    {
                        exitCode = GLFileTools.StartGreenLuma(withAdmin);
                    }
                    OutAPI.PrintLog("Exit " + exitCode);
                    if (nowStartId + 1 != lastStartId)
                    {
                        //只处理最新的启动的返回值分析
                        return;
                    }
                    await Task.Delay(5000);
                    if (familyPatchMode)
                        VerifyFamilyPatchFiles(DataSystem.Instance.SteamPath!);
                    //返回值分析
                    bool exitCodeIgnore = false;
                    string? errStr = "";
                    //_ = OutAPI.MsgBox(exitCode.ToString());
                    var notStart = startSteamTimes == nowStartSteamTimes && startSteamTimesNormal == nowStartSteamTimesNormal;
                    //对已知返回值分析
                    if (exitCode == -1073741510 || exitCode == -1)
                    {
                        //用户手动关闭 或者 kill
                        return;
                    }
                    if (notStart)
                    {
                        if (retValueNeedHandle.TryGetValue(exitCode, out var reason))
                        {
                            //对已知普通返回值分析
                            _ = OutAPI.MsgBox(reason);
                            exitCodeIgnore = true;
                        }
                        if (exitCode == -1073741515)
                        {
                            //对已知运行库缺失返回值分析
                            _ = OutAPI.MsgBox(LocalizationService.GetString("Dock_VCRedistMissing"));
                            _ = Task.Run(() =>
                            {
                                //点击确定打开
                                if (MessageBox.Show(LocalizationService.GetString("Dock_OpenVCRedistUrl"), LocalizationService.GetString("Dock_DownloadPrompt"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                                {
                                    OutAPI.OpenInBrowser("https://download.microsoft.com/download/9/3/F/93FCF1E7-E6A4-478B-96E7-D4B285925B00/vc_redist.x86.exe");
                                }
                            });
                            exitCodeIgnore = true;
                        }
                        //未知返回值，转而处理stderr通道的错误信息
                        if (exitCode != 0 && !exitCodeIgnore)
                        {
                            try
                            {
                                if (File.Exists(GLFileTools.DLLInjectorLogErrTxt))
                                    errStr = File.ReadAllText(GLFileTools.DLLInjectorLogErrTxt).Trim();
                            }
                            catch { }
                            if (!DataSystem.Instance.HaveTriedBak && withBak != true && errStr == "Access is denied.")
                            {
                                DataSystem.Instance.StartWithBak = true;
                                DataSystem.Instance.HaveTriedBak = true;
                                OutAPI.MsgBox(LocalizationService.GetString("Dock_TryCompatMode")).Wait();
                                //清理GreenLuma配置文件
                                GLFileTools.DeleteGreenLumaConfig();
                                //重新写入GreenLuma配置文件
                                if (!GLFileTools.WriteGreenLumaConfig(DataSystem.Instance.SteamPath, DataSystem.Instance.SkipSteamUpdate))
                                {
                                    StateToStartSteam();
                                    _ = OutAPI.MsgBox(LocalizationService.GetString("Dock_WriteFailed"));
                                    return;
                                }
                                ;
                                //备用方式启动
                                exitCode = GLFileTools.StartGreenLuma_Bak(withAdmin);
                                OutAPI.PrintLog("Bak First Exit " + exitCode);
                                errStr = null;
                            }
                        }
                    }
                    //等待启动，超过时间则认为未成功
                    long waitSeconds = 50;//前面等了5秒
                    while (waitSeconds < 200)
                    {
                        await Task.Delay(100);
                        waitSeconds++;
                        if (startSteamTimes != nowStartSteamTimes)
                            break;//启动已经成功则不再等待
                        if (waitSeconds >= 130 && exitCodeIgnore)
                            break;//已经识别出错误则不再等待
                    }
                    OutAPI.PrintLog($"Wait time finish. (After {waitSeconds / 10.0} seconds)");
                    bool fileLost = false;
                    if (!File.Exists(GLFileTools.DLLInjectorExePath))
                    {
                        OutAPI.PrintLog("DLLInjectorExe lost");
                        fileLost = true;
                    }
                    if (!File.Exists(GLFileTools.DLLInjectorExeBakPath))
                    {
                        OutAPI.PrintLog("DLLInjectorExe_Bak lost");
                        fileLost = true;
                    }
                    if (!File.Exists(GLFileTools.SpcrunExePath))
                    {
                        OutAPI.PrintLog("SpcrunExe lost");
                        fileLost = true;
                    }
                    if (!File.Exists(GLFileTools.GreenLumaDllPath))
                    {
                        OutAPI.PrintLog("dll lost");
                        fileLost = true;
                    }
                    if (fileLost)
                    {
                        _ = OutAPI.MsgBox(LocalizationService.GetString("Dock_TempFileLost"));

                        if (DataSystem.Instance.LanguageCode.StartsWith("zh-"))
                        {
                            _ = Task.Run(() =>
                            {
                                //点击确定打开
                                if (MessageBox.Show(LocalizationService.GetString("Dock_OpenHuorongUrl"), LocalizationService.GetString("Dock_DownloadPrompt"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                                {
                                    OutAPI.OpenInBrowser("https://www.huorong.cn/person5.html");
                                }
                            });
                        }
                        exitCodeIgnore = true;
                    }
                    //读取错误信息
                    try
                    {
                        if (string.IsNullOrEmpty(errStr) && File.Exists(GLFileTools.DLLInjectorLogErrTxt))
                            errStr = File.ReadAllText(GLFileTools.DLLInjectorLogErrTxt).Trim();
                    }
                    catch { }
                    OutAPI.PrintLog($"{{ exitCodeIgnore({exitCodeIgnore}) beforeTimes({nowStartSteamTimes}) nowTimes({startSteamTimes}) errStr({errStr ?? "null"}) }}");
                    //返回值异常 或是 到时间了还是没成功启动(有异常)
                    if (!exitCodeIgnore && (exitCode != 0 || (startSteamTimes == nowStartSteamTimes && errStr != null && errStr.Length > 0)))
                    {
                        string errmsg = LocalizationService.GetString("Dock_LaunchFailedBase");
                        if (!string.IsNullOrEmpty(errStr))
                            errmsg = string.Format(LocalizationService.GetString("Dock_LaunchFailedFormat"), errStr);
                        _ = Task.Run(async () =>
                        {
                            await OutAPI.MsgBox(errmsg);

                            if (errStr == "The system cannot execute the specified program.")
                            {
                                await OutAPI.MsgBox(LocalizationService.GetString("Dock_CheckFAQ"));
                            }
                        });
                    }
                    else
                    {
                        OutAPI.PrintLog($"Skip MsgBox");
                    }
                }
                else
                {
                    OutAPI.PrintLog("checkednum<=0");
                    _ = OutAPI.MsgBox(LocalizationService.GetString("Dock_NoGamesSelected"));
                    isNoCheckedGame = true;
                }

            }
            catch (TimeoutException e)
            {
                StateToStartSteam();
                OutAPI.PrintLog($"Steam restart preparation timed out: {e}");
                _ = OutAPI.MsgBox(e.Message, LocalizationService.GetString("Common_Error"));
                return;
            }
            catch (Exception e)
            {
                _ = Task.Run(async () =>
                {
                    await OutAPI.MsgBox(e.Message);
                    if (e.StackTrace is not null)
                        await OutAPI.MsgBox(e.StackTrace);
                });
            }
            await Task.Delay(5000);
            if (startSteamTimes == nowStartSteamTimes)//buttonState == "Disable"
            {
                if (isNoCheckedGame)
                {
                    ////普通模式启动steam
                    //var steamProcess = new Process();
                    //steamProcess.StartInfo.FileName = DataSystem.Instance.SteamPath;
                    ////steamProcess.StartInfo.Arguments = ;
                    //steamProcess.Start();
                }
                else
                {
                    //尝试发送日志
                    try
                    {
                        string data = $"[v{Program.Version}]\n";
                        if (File.Exists(OutAPI.LogFilePath))
                            data += "-----[log0.txt]-----\n" + File.ReadAllText(OutAPI.LogFilePath) + "\n";
                        if (File.Exists(GLFileTools.DLLInjectorLogTxt))
                        {
                            string logStr = File.ReadAllText(GLFileTools.DLLInjectorLogTxt);
                            data += "-----[log.txt]-----\n" + logStr + "\n";
                        }
                        if (File.Exists(GLFileTools.DLLInjectorLogErrTxt))
                        {
                            string logStr = File.ReadAllText(GLFileTools.DLLInjectorLogErrTxt);
                            data += "-----[logerr.txt]-----\n" + logStr + "\n";
                        }
                        if (File.Exists(GLFileTools.GreenLumaLogTxt))
                        {
                            string logStr = File.ReadAllText(GLFileTools.GreenLumaLogTxt);
                            data += "-----[GL_log.log]-----\n" + logStr + "\n";
                        }
                        string dataB64 = Base64.Base64Encode(Encoding.UTF8, data);
                        dataB64 = HttpUtility.UrlEncode(dataB64);
                        Dictionary<string, string> dic = new()
                        {
                            { "logString", dataB64  ?? ""}
                        };
                        //发送日志
                        OutAPI.Post(SteamWebData.LogUploadAddress, dic);
                    }
                    catch (Exception e)
                    {
                        string data = $"[v{Program.Version}]\n";
                        data += $"{e.Message}\n";
                        data += "Have expection when send log\n";
                        data += $"{e.StackTrace}\n";
                        string dataB64 = Base64.Base64Encode(Encoding.UTF8, data);
                        dataB64 = HttpUtility.UrlEncode(dataB64);
                        Dictionary<string, string> dic = new()
                        {
                            { "logString", dataB64 ?? ""}
                        };
                        //发送日志发送错误的日志
                        OutAPI.Post(SteamWebData.LogUploadAddress, dic);
                    }
                }
                await Task.Delay(50);
                lock (this)
                {
                    CancelWait = true;
                }
            }
            else if (!isNoCheckedGame)
            {
                CloseAfterSteamStartIfEnabled();
            }

            lastStartType = 0;
        }
        private Dictionary<int, string> retValueNeedHandle => new()
        {
            { 2048, LocalizationService.GetString("Dock_InjectorBlockedByAV")},
            { 2049, LocalizationService.GetString("Dock_InjectorCrashed")},
            { -10010, LocalizationService.GetString("Dock_InjectorUnknownError")},
            { -10020, LocalizationService.GetString("Dock_InjectorStartFileFailed")},
            { -10030, LocalizationService.GetString("Dock_InjectorDllReadFailed")},
            { -10040, LocalizationService.GetString("Dock_InjectorSteamNotFound")},
            { -10050, LocalizationService.GetString("Dock_InjectorConfigMissing")},
            { -10100, LocalizationService.GetString("Dock_InjectorEndFileFailed")}
        };
        private void KillSteam()
        {
            OutAPI.CleanProcess();
            // Use a fresh snapshot: the watcher may still hold an exited process from its last poll.
            foreach (var process in Process.GetProcessesByName("steam"))
            {
                using (process)
                {
                    try
                    {
                        if (!process.HasExited) process.Kill(true);
                        if (!process.WaitForExit(10000))
                            throw new TimeoutException(LocalizationService.GetString("Dock_SteamStopTimedOut"));
                    }
                    catch (InvalidOperationException) { /* The process exited between checks. */ }
                }
            }
        }
        private void WaitForSteamClientExit()
        {
            // Kill(true) and WaitForExit() only confirm that the root process exited.
            // A restart must also wait for Steam's web helpers to finish exiting.
            var wait = Stopwatch.StartNew();
            TimeSpan? quietSince = null;
            while (wait.Elapsed < TimeSpan.FromSeconds(20))
            {
                if (IsSteamProcessRunning() || IsProcessRunning("steamwebhelper"))
                    quietSince = null;
                else if (quietSince is null)
                    quietSince = wait.Elapsed;
                else if (wait.Elapsed - quietSince.Value >= TimeSpan.FromSeconds(2))
                    return;
                Thread.Sleep(250);
            }
            throw new TimeoutException(LocalizationService.GetString("Dock_SteamStopTimedOut"));
        }
        private static bool IsProcessRunning(string name)
        {
            var processes = Process.GetProcessesByName(name);
            try { return processes.Length > 0; }
            finally
            {
                foreach (var process in processes) process.Dispose();
            }
        }
        public void StateToDisable()
        {
            launchReadyForDetection = false;
            Interlocked.Exchange(ref patchCleanupPending, 1);
            buttonState = "Disable";
            StartButtonColor = darkStartButtonColor;
            StartButtonContent = darkStartButtonContent;
            LoadingBarEcho = Visibility.Visible;
            IsExpanded = false;
            OnPropertyChanged(nameof(NormalStartButtonVisibility));
        }
        public void StateToStartSteam()
        {
            launchReadyForDetection = false;
            buttonState = "StartSteam";
            StartButtonColor = defStartButtonColor;
            StartButtonContent = defStartButtonContent;
            LoadingBarEcho = Visibility.Hidden;
            IsExpanded = false;
            OnPropertyChanged(nameof(NormalStartButtonVisibility));
        }
        public void StateToCloseSteam()
        {
            buttonState = "CloseSteam";
            StartButtonColor = closeStartButtonColor;
            StartButtonContent = closeStartButtonContent;
            LoadingBarEcho = Visibility.Hidden;
            IsExpanded = true;
            OnPropertyChanged(nameof(NormalStartButtonVisibility));
        }
        private volatile int startSteamTimesNormal = 0;
        private volatile int startSteamTimes = 0;
        private void UpdateSteamState()
        {
            while (true)
            {
                var steamProcesses = Process.GetProcessesByName("steam");
                try
                {
                    if (steamProcesses.Length > 0)
                    {
                        Interlocked.Exchange(ref patchCleanupPending, 1);
                        if (buttonState != "CloseSteam" &&
                            (buttonState != "Disable" || launchReadyForDetection))
                        {
                            if (lastStartType < 0)
                                startSteamTimesNormal++;
                            if (lastStartType > 0)
                            {
                                startSteamTimes++;
                                DataSystem.Instance.StartSuccessTimes++;
                            }
                        }
                        if (buttonState != "Disable" || launchReadyForDetection)
                            StateToCloseSteam();
                        Application.Current?.Dispatcher.Invoke((Action)delegate ()
                        {
                            ButtonPromptTextEcho = Visibility.Collapsed;
                        });
                    }
                    else
                    {
                        if (buttonState != "Disable")
                            StateToStartSteam();
                        lock (this)
                        {
                            if (CancelWait)
                                StateToStartSteam();
                        }
                        if (buttonState != "Disable")
                            CleanupPatchAfterSteamClosed();
                    }
                }
                finally
                {
                    foreach (var process in steamProcesses) process.Dispose();
                }
                Thread.Sleep(1000);
            }
        }
        private void CleanupPatchAfterSteamClosed()
        {
            var steamPath = DataSystem.Instance.SteamPath;
            if (string.IsNullOrWhiteSpace(steamPath) || !File.Exists(steamPath)) return;
            lock (patchPreparationLock)
            {
                if (buttonState == "Disable") return;
                if (Interlocked.CompareExchange(ref patchCleanupPending, 0, 1) != 1) return;
                try
                {
                    FamilyPatchManager.Apply(steamPath, false);
                    SpacewarLaunchOptions.Apply(steamPath, Enumerable.Empty<long>());
                }
                catch (Exception ex)
                {
                    Interlocked.Exchange(ref patchCleanupPending, 1);
                    if ((DateTime.UtcNow - lastPatchCleanupErrorLog).TotalSeconds >= 10)
                    {
                        OutAPI.PrintLog($"Automatic family patch cleanup failed: {ex}");
                        lastPatchCleanupErrorLog = DateTime.UtcNow;
                    }
                }
            }
        }
        private bool isExpanded = true;
        public bool IsExpanded
        {
            get => isExpanded;
            set
            {
                if (isExpanded != value)
                {
                    isExpanded = value;
                    ExecuteGridAnimation(value);
                    OnPropertyChanged(nameof(IsExpanded));
                }
            }
        }
        private void ExecuteGridAnimation(bool expand)
        {
            Application.Current.Dispatcher.Invoke((Action)delegate ()
            {
                VisualStateManager.GoToElementState(windowFrom.RestartContainer, expand ? "RestartContainerExpanded" : "RestartContainerCollapsed", true);
            });
        }
    }
}

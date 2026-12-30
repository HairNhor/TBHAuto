using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using TBHAutoStudio.Services;

namespace TBHAutoStudio;

public partial class MainWindow : Window
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_TEXT_COLOR = 36;

    private AppPreferences _prefs = new();
    private TbhConfigModel _config = new();
    private bool _suppressUiEvents = true;
    private bool _isInstalling;
    private bool _isUpdatingApp;
    private string _lastLogSignature = "";
    private UpdateCheckResult _latestUpdate;

    private readonly DispatcherTimer _pollTimer;
    private readonly DispatcherTimer _toastTimer;

    private bool IsEn => string.Equals(_prefs.Language, "en", StringComparison.OrdinalIgnoreCase);

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += OnWindowSourceInitialized;

        _prefs = TbhService.LoadPrefs();
        InitDropdownOptions();
        ReloadConfigIntoUi();
        LoadUpdatePrefsIntoUi();
        ApplyLanguage();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastBanner.Visibility = Visibility.Collapsed;
        };

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0) };
        _pollTimer.Tick += (_, _) => RefreshLiveState();
        _pollTimer.Start();

        RefreshLiveState();
        _ = RunStartupUpdateCheckAsync();
    }

    private void OnWindowSourceInitialized(object sender, EventArgs e)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int dark = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            int captionColor = 0x00100E13;
            DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref captionColor, sizeof(int));
            int textColor = 0x00F2EEF5;
            DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref textColor, sizeof(int));
        }
        catch
        {
        }
    }

    private void InitDropdownOptions()
    {
        bool prev = _suppressUiEvents;
        _suppressUiEvents = true;

        int selMax = CmbMaxGrade.SelectedIndex;
        int selDeco = CmbCorrDecoration.SelectedIndex;
        int selEng = CmbCorrEngraving.SelectedIndex;
        int selCraft = CmbCorrCrafting.SelectedIndex;
        int selGear = CmbCorrGear.SelectedIndex;
        int selTabG = CmbTabGear.SelectedIndex;
        int selTabRq = CmbTabReliquary.SelectedIndex;
        int selTabRl = CmbTabRelic.SelectedIndex;
        int selTabLow = CmbTabLow.SelectedIndex;

        CmbMaxGrade.Items.Clear();
        foreach (string g in TbhService.GetGradeOptions(IsEn)) CmbMaxGrade.Items.Add(g);

        string[] optGrades = TbhService.GetOptionalGradeOptions(IsEn);
        foreach (var cmb in new[] { CmbCorrDecoration, CmbCorrEngraving, CmbCorrCrafting, CmbCorrGear })
        {
            cmb.Items.Clear();
            foreach (string g in optGrades) cmb.Items.Add(g);
        }

        string offLabel = IsEn ? "Don't stash" : "Không cất";
        foreach (var cmb in new[] { CmbTabGear, CmbTabReliquary, CmbTabRelic, CmbTabLow })
        {
            cmb.Items.Clear();
            cmb.Items.Add(offLabel);
            for (int t = 1; t <= 7; t++) cmb.Items.Add($"Tab {t}");
        }

        if (selMax >= 0) CmbMaxGrade.SelectedIndex = selMax;
        if (selDeco >= 0) CmbCorrDecoration.SelectedIndex = selDeco;
        if (selEng >= 0) CmbCorrEngraving.SelectedIndex = selEng;
        if (selCraft >= 0) CmbCorrCrafting.SelectedIndex = selCraft;
        if (selGear >= 0) CmbCorrGear.SelectedIndex = selGear;
        if (selTabG >= 0) CmbTabGear.SelectedIndex = selTabG;
        if (selTabRq >= 0) CmbTabReliquary.SelectedIndex = selTabRq;
        if (selTabRl >= 0) CmbTabRelic.SelectedIndex = selTabRl;
        if (selTabLow >= 0) CmbTabLow.SelectedIndex = selTabLow;

        _suppressUiEvents = prev;
    }

    private void ReloadConfigIntoUi()
    {
        _suppressUiEvents = true;
        _config = TbhService.LoadConfig(_prefs.GameDir);

        SwAutoStart.IsChecked = _config.AutoStart;
        SwPauseOnActivity.IsChecked = _config.PauseOnActivity;
        SwOpenChest.IsChecked = _config.AutoOpenChest;
        SwCorrosion.IsChecked = _config.AutoCorrosion;
        SwSynthesis.IsChecked = _config.EnableSynthesis;
        SwAutoOpenCube.IsChecked = _config.AutoOpenCube;
        SwOrganizeStash.IsChecked = _config.AutoOrganizeStash;
        SwRepeatFullSynth.IsChecked = _config.RepeatFullSynth;

        CmbMaxGrade.SelectedIndex = Math.Clamp(_config.MaxGradeEquipment, 0, 9);
        CmbCorrDecoration.SelectedIndex = Math.Clamp(_config.CorrosionMaxGradeDecoration, -1, 9) + 1;
        CmbCorrEngraving.SelectedIndex = Math.Clamp(_config.CorrosionMaxGradeEngraving, -1, 9) + 1;
        CmbCorrCrafting.SelectedIndex = Math.Clamp(_config.CorrosionMaxGradeCrafting, -1, 9) + 1;
        CmbCorrGear.SelectedIndex = Math.Clamp(_config.CorrosionMaxGradeGear, -1, 9) + 1;

        CmbTabGear.SelectedIndex = Math.Clamp(_config.TabHighGear, 0, 7);
        CmbTabReliquary.SelectedIndex = Math.Clamp(_config.TabHighReliquary, 0, 7);
        CmbTabRelic.SelectedIndex = Math.Clamp(_config.TabHighRelic, 0, 7);
        CmbTabLow.SelectedIndex = Math.Clamp(_config.TabLowRelicReliquary, 0, 7);

        SwStashOffering.IsChecked = _config.StashOfferingMaterials;
        SwStashDecoration.IsChecked = _config.StashDecorationMaterials;
        SwStashEngraving.IsChecked = _config.StashEngravingMaterials;
        SwStashCrafting.IsChecked = _config.StashCraftingMaterials;
        SwStashInscription.IsChecked = _config.StashInscriptionScrolls;
        SwStashSoulstone.IsChecked = _config.StashSoulstones;

        TxtCycleInterval.Text = _config.CycleIntervalSeconds.ToString();
        TxtMaxSynthRepeats.Text = _config.MaxSynthRepeatsPerCycle.ToString();
        TxtMaxCorrosionBatches.Text = _config.MaxCorrosionBatchesPerCycle.ToString();
        TxtAfterFillSec.Text = _config.AfterFillSeconds.ToString("0.##", CultureInfo.InvariantCulture);
        TxtAfterSynthSec.Text = _config.AfterSynthesisSeconds.ToString("0.##", CultureInfo.InvariantCulture);
        TxtAfterCorrosionSec.Text = _config.AfterCorrosionClickSeconds.ToString("0.##", CultureInfo.InvariantCulture);
        TxtActivityIdleSec.Text = _config.ActivityIdleSeconds.ToString("0.##", CultureInfo.InvariantCulture);

        TxtSettingsGamePath.Text = string.IsNullOrEmpty(_prefs.GameDir)
            ? (IsEn ? "(Taskbar Hero folder not found)" : "(Chưa tìm thấy thư mục Taskbar Hero)")
            : _prefs.GameDir;
        FooterPathText.Text = string.IsNullOrEmpty(_prefs.GameDir)
            ? (IsEn ? "Game folder not selected" : "Chưa chọn thư mục game")
            : _prefs.GameDir;
        _suppressUiEvents = false;
    }

    private void CollectUiIntoConfig()
    {
        _config.AutoStart = SwAutoStart.IsChecked == true;
        _config.PauseOnActivity = SwPauseOnActivity.IsChecked == true;
        _config.AutoOpenChest = SwOpenChest.IsChecked == true;
        _config.AutoCorrosion = SwCorrosion.IsChecked == true;
        _config.EnableSynthesis = SwSynthesis.IsChecked == true;
        _config.AutoOpenCube = SwAutoOpenCube.IsChecked == true;
        _config.AutoOrganizeStash = SwOrganizeStash.IsChecked == true;
        _config.RepeatFullSynth = SwRepeatFullSynth.IsChecked == true;

        if (CmbMaxGrade.SelectedIndex >= 0) _config.MaxGradeEquipment = CmbMaxGrade.SelectedIndex;
        if (CmbCorrDecoration.SelectedIndex >= 0) _config.CorrosionMaxGradeDecoration = CmbCorrDecoration.SelectedIndex - 1;
        if (CmbCorrEngraving.SelectedIndex >= 0) _config.CorrosionMaxGradeEngraving = CmbCorrEngraving.SelectedIndex - 1;
        if (CmbCorrCrafting.SelectedIndex >= 0) _config.CorrosionMaxGradeCrafting = CmbCorrCrafting.SelectedIndex - 1;
        if (CmbCorrGear.SelectedIndex >= 0) _config.CorrosionMaxGradeGear = CmbCorrGear.SelectedIndex - 1;

        if (CmbTabGear.SelectedIndex >= 0) _config.TabHighGear = CmbTabGear.SelectedIndex;
        if (CmbTabReliquary.SelectedIndex >= 0) _config.TabHighReliquary = CmbTabReliquary.SelectedIndex;
        if (CmbTabRelic.SelectedIndex >= 0) _config.TabHighRelic = CmbTabRelic.SelectedIndex;
        if (CmbTabLow.SelectedIndex >= 0) _config.TabLowRelicReliquary = CmbTabLow.SelectedIndex;

        _config.StashOfferingMaterials = SwStashOffering.IsChecked == true;
        _config.StashDecorationMaterials = SwStashDecoration.IsChecked == true;
        _config.StashEngravingMaterials = SwStashEngraving.IsChecked == true;
        _config.StashCraftingMaterials = SwStashCrafting.IsChecked == true;
        _config.StashInscriptionScrolls = SwStashInscription.IsChecked == true;
        _config.StashSoulstones = SwStashSoulstone.IsChecked == true;

        if (int.TryParse(TxtCycleInterval.Text.Trim(), out int cyc)) _config.CycleIntervalSeconds = Math.Max(15, cyc);
        if (int.TryParse(TxtMaxSynthRepeats.Text.Trim(), out int sr)) _config.MaxSynthRepeatsPerCycle = Math.Max(1, sr);
        if (int.TryParse(TxtMaxCorrosionBatches.Text.Trim(), out int cb)) _config.MaxCorrosionBatchesPerCycle = Math.Max(1, cb);

        if (float.TryParse(TxtAfterFillSec.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float af)) _config.AfterFillSeconds = Math.Max(0.2f, af);
        if (float.TryParse(TxtAfterSynthSec.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float asy)) _config.AfterSynthesisSeconds = Math.Max(0.5f, asy);
        if (float.TryParse(TxtAfterCorrosionSec.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float aco)) _config.AfterCorrosionClickSeconds = Math.Max(0.2f, aco);
        if (float.TryParse(TxtActivityIdleSec.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float aid)) _config.ActivityIdleSeconds = Math.Max(5f, aid);
    }

    private void ApplyLanguage()
    {
        bool en = IsEn;
        InitDropdownOptions();

        LblLangToggle.Text = en ? "EN / VI" : "VI / EN";
        LblBackHome.Text = en ? "Home" : "Trang chủ";
        LblBrandSubtitle.Text = en ? "Safe Cube & Stash QoL Automation for Taskbar Hero" : "Tự động hóa Cube & Kho đồ an toàn cho Taskbar Hero";
        LblBtnGameFolder.Text = en ? "Game Folder" : "Thư mục Game";
        LblBtnLogs.Text = en ? "Logs" : "Nhật ký";
        LblBtnSettings.Text = en ? "Settings" : "Cài đặt";

        BannerTitleText.Text = en ? "Taskbar Hero detected — Mod loader not installed yet" : "Đã tìm thấy Taskbar Hero — chưa cài bộ nạp Mod Tự Động";
        BannerSubText.Text = en ? $"Click the button to install BepInEx + TBH Auto Community v{TbhService.BundledModVersion} in 1 click." : $"Bấm nút bên phải để cài BepInEx + TBH Auto Community v{TbhService.BundledModVersion} chỉ với 1 chạm.";
        LblBannerInstallBtn.Text = en ? "⚡ 1-Click Install" : "⚡ Cài Mod 1 Chạm";
        LblBannerUpdateNow.Text = en ? "Update Now" : "Cập nhật ngay";
        LblBannerViewRelease.Text = en ? "View Release" : "Xem Release";

        LblLeftColTitle.Text = en ? "Game & Automation" : "Vào game & Tự động hóa";
        LblLeftColSub.Text = en ? "Instant mouse-free control — 100% clean QoL utility" : "Điều khiển tức thì không chiếm chuột — 100% tiện ích QoL an toàn";
        LblStatPhase.Text = en ? "CURRENT PHASE" : "PHA HIỆN TẠI";
        LblStatCycles.Text = en ? "CYCLES" : "VÒNG ĐÃ CHẠY";
        LblStatChests.Text = en ? "CHESTS" : "MỞ RƯƠNG";
        LblStatCorroded.Text = en ? "CORRODED" : "ĐÃ ĂN MÒN";
        LblStatSynth.Text = en ? "SYNTHESIZED" : "TỔNG HỢP";
        LblStatStashed.Text = en ? "STASHED" : "ĐÃ CẤT KHO";

        LblBtnRunOnce.Text = en ? "Run 1 Cycle (F7)" : "Chạy 1 vòng (F7)";
        LblBtnToggleAuto.Text = en ? "Toggle Auto (F8)" : "Bật / Tắt Auto (F8)";
        LblBtnRestartGame.Text = en ? "Restart Game" : "Mở lại Game";

        LblFeat1Title.Text = en ? "1. Auto Open Stage Chests" : "1. Tự động mở rương màn chơi";
        LblFeat1Desc.Text = en ? "Opens all Normal, Boss, and Plague stage chests at the start of each cycle." : "Mở toàn bộ rương Thường, Boss và Vùng Đất Dịch Bệnh mỗi đầu chu kỳ.";
        LblFeat2Title.Text = en ? "2. Auto Corrosion (Stones / Materials / Gear)" : "2. Tự động Ăn Mòn (Đá / Nguyên liệu / Trang bị)";
        LblFeat2Desc.Text = en ? "Corrodes items up to your chosen grade filters on the right (locked items & Relics are always protected)." : "Ăn mòn vật phẩm theo phẩm cấp bạn chọn ở bảng bên phải (tự bảo vệ đồ khóa tay & Thánh Tích).";
        LblFeat3Title.Text = en ? "3. Equipment-Only Cube Synthesis" : "3. Chỉ Tổng hợp Trang bị trong Cube";
        LblFeat3Desc.Text = en ? "Locks Synthesis to Gear only, repeats when 9 slots fill, and skips materials / accessories." : "Khóa đúng mục Tổng hợp Trang bị, tự lặp khi đầy 9 ô và bỏ qua nguyên liệu / phụ kiện.";
        LblFeat4Title.Text = en ? "4. Auto Stash & Material Stash Organizer" : "4. Tự động phân loại Kho đồ & Kho Nguyên Liệu";
        LblFeat4Desc.Text = en ? "Sorts Gear, Reliquaries & Relics into Tabs 1–7; moves Offering items, Scrolls & Soulstones to Material Stash." : "Cất Trang bị, Hộp & Thánh Tích vào Tab 1–7; cất Đá Hiến Dâng, Cuộn giấy, Đá Linh Hồn vào Kho Nguyên Liệu.";

        LblRightColTitle.Text = en ? "Your Way" : "Theo cách của bạn";
        LblRightColSub.Text = en ? "Quickly tune synthesis grade, corrosion filters, and stash routing" : "Chỉnh nhanh phẩm cấp ghép, bộ lọc ăn mòn và ngăn kho đồ";

        LblCard1Title.Text = en ? "Synthesis Limit & Timing" : "Giới hạn Tổng hợp & Nhịp độ";
        LblCard1Sub.Text = en ? "Applies live in-game (~0.25s)" : "Tự động áp dụng ngay trong game (~0.25 giây)";
        LblMaxGrade.Text = en ? "Max Gear Synthesis Grade:" : "Phẩm cấp tổng hợp Trang bị tối đa:";
        LblCycleSec.Text = en ? "Cycle Interval (seconds):" : "Chu kỳ lặp lại mỗi vòng (giây):";
        LblAutoStart.Text = en ? "Auto-start on launch" : "Tự chạy khi mở game";
        LblPauseMouse.Text = en ? "Pause on mouse activity" : "Tạm dừng khi di chuột";

        LblCard2Title.Text = en ? "Corrosion Filter (≤ Selected Grade)" : "Bộ lọc Ăn Mòn (≤ phẩm cấp chọn)";
        LblCard2Sub.Text = en ? "Set max grade per category (Relics & locked items are always excluded)" : "Chọn mức tối đa cho từng loại đá, nguyên liệu & trang bị (trừ Thánh Tích)";
        LblCorrDeco.Text = en ? "Decoration Stones:" : "Đá Trang trí:";
        LblCorrEng.Text = en ? "Engraving Stones:" : "Đá Chạm khắc:";
        LblCorrCraft.Text = en ? "Crafting Materials:" : "Nguyên liệu Chế tạo:";
        LblCorrGear.Text = en ? "Equipment (No Relics):" : "Trang bị (trừ Thánh Tích):";

        LblCard3Title.Text = en ? "Stash Tabs & Material Stash" : "Phân bổ Ngăn Kho đồ & Kho Nguyên Liệu";
        LblCard3Sub.Text = en ? "Pick target Tab (or Don't stash) and toggle Material Stash items" : "Chọn Tab muốn cất (hoặc Không cất) và bật/tắt từng loại nguyên liệu";
        LblTabGear.Text = en ? "High-Grade Gear (> Synth limit):" : "Trang bị cấp cao (> giới hạn ghép):";
        LblTabReliquary.Text = en ? "Reliquaries (Immortal+):" : "Hộp Thánh Tích (Bất tử trở lên):";
        LblTabRelic.Text = en ? "Relics (Immortal+):" : "Thánh Tích lẻ (Bất tử trở lên):";
        LblTabLow.Text = en ? "Low Relics & Reliquaries (≤ Legendary):" : "Đồ Thánh Tích cấp thấp (≤ Huyền thoại):";
        LblMatStashHeader.Text = en ? "Auto-move to Material Stash:" : "Tự động cất vào Kho Nguyên Liệu:";
        LblMatOffer.Text = en ? "Offering Stones / Coins" : "Đá / Xu Hiến Dâng";
        LblMatSoul.Text = en ? "Soulstones" : "Đá Linh Hồn";
        LblMatDeco.Text = en ? "Decoration (High)" : "Đá Trang trí (cao)";
        LblMatEng.Text = en ? "Engraving (High)" : "Đá Chạm khắc (cao)";
        LblMatCraft.Text = en ? "Crafting (High)" : "NL Chế tạo (cao)";
        LblMatIns.Text = en ? "Inscription Scrolls" : "Cuộn giấy Khắc Ấn";

        LblKeyF7.Text = en ? "Run 1 cycle" : "Chạy 1 vòng";
        LblKeyF8.Text = en ? "Toggle auto" : "Bật / Tắt tự động";
        LblKeyF9.Text = en ? "Trigger Cube" : "Kích hoạt Cube";
        LblKeyF10.Text = en ? "Dump status" : "Kiểm tra trạng thái";

        LblNavHeader.Text = en ? "SETTINGS" : "CÀI ĐẶT";
        LblNavModTitle.Text = en ? "Game, Mod & Updates" : "Game, Mod & Cập nhật";
        LblNavModSub.Text = en ? "Steam path, Mod setup, SHA-256 Updater" : "Đường dẫn Steam, cài Mod, Auto-Updater";
        LblNavCubeTitle.Text = en ? "Cube & Safety Limits" : "Cube & Giới hạn an toàn";
        LblNavCubeSub.Text = en ? "Max synth repeats & corrosion batches" : "Số mẻ ghép, ăn mòn tối đa / vòng";
        LblNavTimeTitle.Text = en ? "Timing & Delays" : "Nhịp độ & Độ trễ thao tác";
        LblNavTimeSub.Text = en ? "Cube click pace & mouse idle delay" : "Tốc độ bấm Cube, thời gian chờ chuột";

        LblSetModTitle.Text = en ? "Game, Mod & Verified Auto-Updater" : "Game, Mod & Tự động cập nhật";
        LblSetModSub.Text = en ? $"1-click BepInEx + TBH Auto Community v{TbhService.BundledModVersion} setup & SHA-256 updates" : $"Cài đặt BepInEx + TBH Auto Community v{TbhService.BundledModVersion} và xác thực cập nhật SHA-256";
        LblGameDirHeader.Text = en ? "Taskbar Hero Install Folder (Windows)" : "Thư mục cài đặt Taskbar Hero (Windows)";
        BtnBrowseDir.Content = en ? "Browse..." : "Đổi thư mục...";
        BtnAutoSteam.Content = en ? "Auto-Detect Steam" : "Tự dò Steam";
        LblModInstallHeader.Text = en ? "1-Click Install / Update / Uninstall Mod" : "Cài đặt / Cập nhật / Gỡ bỏ Mod 1 chạm";
        LblModInstallDesc.Text = en ? $"Bundled payload: Unity Doorstop x64 + .NET 6 CoreCLR + BepInEx 6 IL2CPP + TBH Auto Community v{TbhService.BundledModVersion} (keeps your existing .cfg on update)." : $"Gói nhúng sẵn: Unity Doorstop x64 + .NET 6 CoreCLR + BepInEx 6 IL2CPP + TBH Auto Community v{TbhService.BundledModVersion} (giữ nguyên file .cfg của bạn khi cập nhật).";
        LblBtnInstallMod.Text = en ? $"⚡ Install / Update Mod v{TbhService.BundledModVersion}" : $"⚡ Cài đặt / Cập nhật Mod v{TbhService.BundledModVersion}";
        BtnOpenExplorer.Content = en ? "Open Game Folder" : "Mở thư mục Game";
        BtnOpenCfg.Content = en ? "Open .cfg File" : "Mở file .cfg";
        BtnUninstallMod.Content = en ? "Uninstall Mod" : "Gỡ Mod về nguyên bản";

        LblUpdaterHeader.Text = en ? "Verified Auto-Updater (GitHub Releases + SHA-256)" : "Tự động cập nhật an toàn (GitHub Releases + SHA-256)";
        LblUpdaterDesc.Text = en ? "Downloads strictly from official GitHub HTTPS hosts and verifies SHA256SUMS.txt before replacing TBHAuto.exe." : "Chỉ tải từ tên miền HTTPS chính thức của GitHub và tự động kiểm tra mã băm SHA-256 (SHA256SUMS.txt) trước khi thay thế file.";
        BtnSaveRepo.Content = en ? "Save Repo" : "Lưu kho GitHub";
        LblAutoCheck.Text = en ? "Automatically check for updates on startup" : "Tự động kiểm tra cập nhật mỗi khi mở TBH Auto";
        LblBtnCheckUpdate.Text = en ? "↻ Check for Updates" : "↻ Kiểm tra cập nhật ngay";
        LblBtnApplyUpdate.Text = en ? "⬇ Download & Update" : "⬇ Tải & Cập nhật ngay";
        BtnOpenRelease.Content = en ? "Open Release Page" : "Mở trang Release";

        LblSetCubeTitle.Text = en ? "Cube & Per-Cycle Safety Limits" : "Cube & Giới hạn an toàn mỗi chu kỳ";
        LblSetCubeSub.Text = en ? "Keep gameplay smooth and protect high-tier items" : "Kiểm soát số mẻ xử lý tối đa để game luôn mượt và bảo vệ vật phẩm quý";
        LblAutoOpenCube.Text = en ? "Auto-open Cube panel on cycle start" : "Tự động mở bảng Cube khi tới chu kỳ";
        LblAutoOpenCubeSub.Text = en ? "Automatically opens the main menu and Cube window if closed" : "Tự bật menu chính và mở bảng Cube nếu đang đóng";
        LblRepeatSynth.Text = en ? "Repeat synthesis when all 9 slots fill" : "Ghép liên hoàn khi Cube điền đủ 9 ô Trang bị";
        LblRepeatSynthSub.Text = en ? "Continues synthesizing in the same cycle while 9 matching gear pieces remain" : "Tiếp tục ghép thêm mẻ mới ngay trong cùng vòng nếu túi đồ vẫn đủ 9 trang bị cùng cấp";
        LblMaxSynthRep.Text = en ? "Max consecutive gear syntheses / cycle:" : "Số lần ghép Trang bị liên tiếp tối đa / vòng:";
        LblMaxCorrBat.Text = en ? "Max corrosion batches / cycle (9 slots each):" : "Số mẻ Ăn Mòn tối đa / vòng (mỗi mẻ 9 ô):";
        BtnSaveLimits.Content = en ? "✔ Save Safety Limits" : "✔ Lưu thông số giới hạn";

        LblSetTimeTitle.Text = en ? "Timing & Action Delays" : "Nhịp độ & Độ trễ thao tác";
        LblSetTimeSub.Text = en ? "Adjust wait times between Cube actions" : "Điều chỉnh thời gian chờ giữa các bước bấm để phù hợp cấu hình máy";
        LblAfterFill.Text = en ? "Delay after filling Cube before trigger (sec):" : "Chờ sau khi điền ô Cube trước khi bấm (giây):";
        LblAfterSynth.Text = en ? "Delay after triggering Cube (sec):" : "Chờ sau khi bấm kích hoạt Cube (giây):";
        LblAfterCorr.Text = en ? "Delay per Corrosion item click (sec):" : "Độ trễ đưa từng món vào Ăn Mòn (giây):";
        LblIdleSec.Text = en ? "Mouse idle time before resuming (sec):" : "Chuột đứng yên bao lâu thì chạy tiếp (giây):";
        BtnSaveTiming.Content = en ? "✔ Save Timing Settings" : "✔ Lưu thông số độ trễ";

        BtnRefreshLogs.Content = en ? "Refresh" : "Làm mới";
        BtnCopyLogs.Content = en ? "Copy Logs" : "Sao chép nhật ký";
        BtnOpenLogFile.Content = en ? "Open LogOutput.log" : "Mở LogOutput.log";

        if (CmbLogFilter.Items.Count >= 4)
        {
            ((ComboBoxItem)CmbLogFilter.Items[0]).Content = en ? "All Log Lines" : "Tất cả dòng nhật ký";
            ((ComboBoxItem)CmbLogFilter.Items[1]).Content = en ? "Warnings & Errors Only" : "Chỉ Cảnh báo & Lỗi";
            ((ComboBoxItem)CmbLogFilter.Items[2]).Content = en ? "Synthesis & Cube" : "Tổng hợp & Cube";
            ((ComboBoxItem)CmbLogFilter.Items[3]).Content = en ? "Corrosion & Stash" : "Ăn Mòn & Cất Kho";
        }

        LoadUpdatePrefsIntoUi();
        RefreshLiveState();
    }

    private void SaveAndApply(string toastVi, string toastEn)
    {
        if (_suppressUiEvents) return;
        CollectUiIntoConfig();
        if (TbhService.IsValidGameDir(_prefs.GameDir))
        {
            if (TbhService.SaveConfig(_prefs.GameDir, _config))
            {
                ShowToast(IsEn ? toastEn : toastVi);
            }
        }
        else
        {
            ShowToast(IsEn ? "Please select your Taskbar Hero folder first." : "Hãy chọn thư mục game Taskbar Hero trước khi lưu.");
        }
    }

    private void RefreshLiveState()
    {
        if (_isInstalling) return;
        bool en = IsEn;
        bool validDir = TbhService.IsValidGameDir(_prefs.GameDir);
        bool modInstalled = TbhService.IsModInstalled(_prefs.GameDir, out bool hasInterop, out string modDetail, en);
        bool gameRunning = TbhService.IsGameRunning();
        string gameVer = TbhService.GetGameVersion(_prefs.GameDir);
        ModStatusSnapshot st = TbhService.ReadLiveStatus();
        bool statusFresh = st.HasFile && (DateTime.UtcNow - st.UpdatedUtc).TotalSeconds < 15;

        VersionChipText.Text = validDir
            ? $"Game v{gameVer} • {(modInstalled ? $"v{TbhService.BundledModVersion}" : (en ? "Mod not installed" : "Chưa cài Mod"))}"
            : (en ? "Game not found" : "Chưa tìm thấy Game");

        SettingsModStatusText.Text = validDir
            ? $"{modDetail} | Game v{gameVer} | {(gameRunning ? (en ? "Running" : "Game đang mở") : (en ? "Stopped" : "Game đang tắt"))}"
            : (en ? "TaskBarHero.exe not found — click Browse..." : "Chưa tìm thấy TaskBarHero.exe — hãy bấm Đổi thư mục...");

        InstallModHeaderText.Text = modInstalled
            ? (en ? "Update Mod" : "Cập nhật Mod")
            : (en ? "Install Mod" : "Cài đặt Mod");
        ModSetupBanner.Visibility = (validDir && !modInstalled) ? Visibility.Visible : Visibility.Collapsed;

        Brush green = (Brush)FindResource("SuccessBrush");
        Brush amber = (Brush)FindResource("WarningBrush");
        Brush crimson = (Brush)FindResource("DangerBrush");

        if (!validDir)
        {
            SetHeroState(crimson,
                en ? "Game Folder Missing" : "Chưa chọn thư mục Game",
                en ? "Select Taskbar Hero Folder" : "Chọn thư mục Taskbar Hero",
                en ? "Steam path was not auto-detected. Click below to locate TaskBarHero.exe." : "Không tự tìm thấy thư mục Steam. Bấm nút bên dưới để trỏ tới Taskbar Hero.",
                "\uE8B7", en ? "Browse Game Folder..." : "Chọn thư mục Game...");
        }
        else if (!modInstalled)
        {
            SetHeroState(amber,
                en ? "Mod Not Installed" : "Chưa cài đặt Mod",
                en ? "1-Click Mod Setup" : "Cài bộ nạp Tự Động 1 chạm",
                en ? $"Found Taskbar Hero v{gameVer}. Click below to install BepInEx + TBH Auto v{TbhService.BundledModVersion}." : $"Đã tìm thấy Taskbar Hero v{gameVer}. Bấm bên dưới để cài BepInEx + Mod v{TbhService.BundledModVersion}.",
                "\uE896", en ? $"Install TBH Auto v{TbhService.BundledModVersion}" : $"Cài đặt Mod Tự Động v{TbhService.BundledModVersion}");
        }
        else if (!gameRunning)
        {
            SetHeroState(amber,
                en ? "Game Stopped" : "Game đang tắt",
                en ? "Ready to launch?" : "Sẵn sàng vào game?",
                en ? "BepInEx + TBH Auto Community is ready. Click Start to launch Taskbar Hero via Steam." : "Bộ nạp BepInEx + TBH Auto đã sẵn sàng. Bấm Bắt đầu để mở Taskbar Hero trên Steam.",
                "\uE768", en ? "Launch Game & Start Auto" : "Mở Game & Bắt đầu Tự Động");
        }
        else if (!hasInterop && !statusFresh)
        {
            SetHeroState(amber,
                en ? "Initializing Il2Cpp" : "Đang khởi tạo Il2Cpp",
                en ? "Generating interop libs (~20s)..." : "Đang tạo thư viện tương thích (~20 giây)...",
                en ? "First launch after install/update scans GameAssembly.dll. Please wait a moment..." : "Lần mở game đầu tiên sau khi cài/cập nhật, BepInEx đang quét GameAssembly.dll...",
                "\uE895", en ? "Initializing..." : "Đang khởi tạo trong Game...");
        }
        else if (statusFresh && st.Auto && st.Paused)
        {
            SetHeroState(amber,
                en ? "Paused (Mouse Active)" : "Tạm dừng (Đang thao tác)",
                en ? "Yielding mouse to you" : "Đang nhường chuột cho bạn",
                en ? "Paused while you interact with the game and will resume automatically when idle." : "Tool tạm dừng khi bạn thao tác chuột và sẽ tự chạy tiếp khi bạn ngừng di chuột.",
                "\uE768", en ? "Resume Now (F7)" : "Tiếp tục chạy ngay (F7)");
        }
        else if ((statusFresh && st.Auto) || (!statusFresh && _config.AutoStart))
        {
            string phaseTxt = TbhService.TranslatePhase(st.Phase, en);
            SetHeroState(green,
                en ? "Auto Running" : "Đang chạy tự động",
                en ? $"Active: {phaseTxt}" : $"Đang hoạt động: {phaseTxt}",
                en ? "All enabled QoL tasks are running cleanly in the background without stealing your cursor." : "Mọi tính năng đã chọn đang vận hành tự động ngầm trong game mà không chiếm chuột của bạn.",
                "\uE769", en ? "Pause Automation (F8)" : "Tạm dừng Tự Động (F8)");
        }
        else
        {
            SetHeroState(crimson,
                en ? "Auto Paused" : "Tự động đang tắt",
                en ? "Game Running — Standby" : "Game đang mở — Chế độ chờ",
                en ? "Mod is loaded. Click below to start the automation loop or run a single cycle." : "Game đã nạp Mod thành công. Bấm nút bên dưới để bật vòng lặp tự động hoặc chạy lẻ 1 vòng.",
                "\uE768", en ? "Enable Automation (F8)" : "Bật Tự Động Hóa (F8)");
        }

        if (st.HasFile)
        {
            StatPhaseText.Text = gameRunning ? TbhService.TranslatePhase(st.Phase, en) : (en ? "Stopped" : "Game đang tắt");
            StatCyclesText.Text = st.Cycles.ToString();
            StatChestsText.Text = st.LastChestOpens.ToString();
            StatCorrodedText.Text = st.LastCorroded.ToString();
            StatSynthText.Text = st.LastCount >= 0 ? st.LastCount.ToString() : "0";
            StatStashedText.Text = st.LastStashed.ToString();
        }

        RefreshLogsView();
    }

    private void SetHeroState(Brush dotBrush, string badge, string headline, string detail, string btnGlyph, string btnLabel)
    {
        HeroStatusDot.Fill = dotBrush;
        HeaderStatusDot.Fill = dotBrush;
        HeroStatusBadge.Text = badge;
        HeaderStatusText.Text = badge;
        HeroHeadlineText.Text = headline;
        HeroDetailText.Text = detail;
        HeroPrimaryIcon.Text = btnGlyph;
        HeroPrimaryLabel.Text = btnLabel;
    }

    private void RefreshLogsView()
    {
        List<string> lines = TbhService.ReadRecentLogLines(_prefs.GameDir, 250);
        string sig = lines.Count == 0 ? "EMPTY" : $"{lines.Count}:{lines[^1]}";
        if (sig == _lastLogSignature) return;
        _lastLogSignature = sig;

        if (lines.Count == 0)
        {
            FullLogBox.Text = IsEn
                ? "No logs yet. Launch Taskbar Hero after installing the Mod to view live activity."
                : "Chưa có nhật ký mới. Hãy mở game Taskbar Hero sau khi cài Mod để xem hoạt động.";
            return;
        }
        ApplyFullLogFilter(lines);
    }

    private void ApplyFullLogFilter(List<string> lines = null)
    {
        lines ??= TbhService.ReadRecentLogLines(_prefs.GameDir, 250);
        string tag = (CmbLogFilter.SelectedItem as ComboBoxItem)?.Tag as string ?? "ALL";

        IEnumerable<string> filtered = lines;
        if (tag == "WARN_ERR")
            filtered = lines.Where(l => l.Contains("[Warning", StringComparison.OrdinalIgnoreCase) || l.Contains("[Error", StringComparison.OrdinalIgnoreCase));
        else if (tag == "CUBE")
            filtered = lines.Where(l => l.Contains("Tổng hợp", StringComparison.OrdinalIgnoreCase) || l.Contains("Cube", StringComparison.OrdinalIgnoreCase));
        else if (tag == "CORR_STASH")
            filtered = lines.Where(l => l.Contains("Ăn Mòn", StringComparison.OrdinalIgnoreCase) || l.Contains("Cất Kho", StringComparison.OrdinalIgnoreCase));

        FullLogBox.Text = string.Join(Environment.NewLine, filtered);
        FullLogBox.ScrollToEnd();
    }

    private void ShowToast(string message)
    {
        ToastText.Text = message;
        ToastBanner.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    // ==================== NAVIGATION ====================

    private void ShowView(string view)
    {
        HomeView.Visibility = view == "Home" ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = view == "Settings" ? Visibility.Visible : Visibility.Collapsed;
        LogsView.Visibility = view == "Logs" ? Visibility.Visible : Visibility.Collapsed;
        SubPageHeader.Visibility = view == "Home" ? Visibility.Collapsed : Visibility.Visible;

        if (view == "Settings") SubPageTitleText.Text = IsEn ? "Settings" : "Cài đặt";
        else if (view == "Logs") SubPageTitleText.Text = IsEn ? "Live Activity Logs" : "Nhật ký hoạt động trực tiếp";
    }

    private void OnBackToHomeClick(object sender, RoutedEventArgs e) => ShowView("Home");
    private void OnOpenSettingsViewClick(object sender, RoutedEventArgs e) => ShowView("Settings");
    private void OnOpenLogsViewClick(object sender, RoutedEventArgs e)
    {
        _lastLogSignature = "";
        RefreshLogsView();
        ShowView("Logs");
    }

    private void OnSettingsNavChecked(object sender, RoutedEventArgs e)
    {
        if (PanelSettingsMod == null) return;
        string tag = (sender as RadioButton)?.Tag as string ?? "Mod";
        PanelSettingsMod.Visibility = tag == "Mod" ? Visibility.Visible : Visibility.Collapsed;
        PanelSettingsCube.Visibility = tag == "Cube" ? Visibility.Visible : Visibility.Collapsed;
        PanelSettingsTiming.Visibility = tag == "Timing" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnToggleLanguageClick(object sender, RoutedEventArgs e)
    {
        _prefs.Language = IsEn ? "vi" : "en";
        TbhService.SavePrefs(_prefs);
        ApplyLanguage();
        ShowToast(IsEn ? "Switched language to English." : "Đã chuyển ngôn ngữ sang Tiếng Việt.");
    }

    // ==================== ACTIONS ====================

    private async void OnHeroPrimaryActionClick(object sender, RoutedEventArgs e)
    {
        if (!TbhService.IsValidGameDir(_prefs.GameDir)) { OnBrowseGameDirClick(sender, e); return; }
        if (!TbhService.IsModInstalled(_prefs.GameDir, out _, out _, IsEn)) { await RunInstallModAsync(); return; }
        if (!TbhService.IsGameRunning())
        {
            TbhService.LaunchGame(_prefs.GameDir);
            ShowToast(IsEn ? "Launching Taskbar Hero via Steam..." : "Đang mở Taskbar Hero qua Steam...");
            return;
        }
        ModStatusSnapshot st = TbhService.ReadLiveStatus();
        if (st.HasFile && st.Auto && st.Paused)
        {
            TbhService.SendCommand("RUN_ONCE");
            ShowToast(IsEn ? "Resumed automation cycle!" : "Đã gửi lệnh tiếp tục chạy ngay!");
        }
        else
        {
            TbhService.SendCommand("TOGGLE_AUTO");
            ShowToast(IsEn ? "Toggled automation (F8)!" : "Đã gửi lệnh Bật / Tắt tự động!");
        }
    }

    private void OnRunOnceClick(object sender, RoutedEventArgs e)
    {
        TbhService.SendCommand("RUN_ONCE");
        ShowToast(IsEn ? "Triggered 1 automation cycle (F7)." : "Đã gửi lệnh chạy 1 vòng ngay (F7).");
    }

    private void OnToggleAutoClick(object sender, RoutedEventArgs e)
    {
        TbhService.SendCommand("TOGGLE_AUTO");
        ShowToast(IsEn ? "Toggled automation (F8)." : "Đã gửi lệnh Bật / Tắt tự động (F8).");
    }

    private async void OnRestartGameClick(object sender, RoutedEventArgs e)
    {
        ShowToast(IsEn ? "Restarting Taskbar Hero..." : "Đang khởi động lại game Taskbar Hero...");
        await TbhService.RestartGameAsync(_prefs.GameDir);
    }

    private void OnFeatureSwitchChanged(object sender, RoutedEventArgs e)
        => SaveAndApply("Đã cập nhật tính năng & đồng bộ vào game!", "Settings saved & synced live!");

    private void OnQuickComboChanged(object sender, SelectionChangedEventArgs e)
        => SaveAndApply("Đã cập nhật cài đặt & áp dụng tức thì!", "Settings updated & applied live!");

    private void OnQuickTextLostFocus(object sender, RoutedEventArgs e)
        => SaveAndApply("Đã lưu chu kỳ lặp lại!", "Cycle interval saved!");

    private void OnPresetInterval60Click(object sender, RoutedEventArgs e)
    {
        TxtCycleInterval.Text = "60";
        SaveAndApply("Đã đặt chu kỳ 60 giây!", "Cycle interval set to 60s!");
    }

    private void OnPresetInterval120Click(object sender, RoutedEventArgs e)
    {
        TxtCycleInterval.Text = "120";
        SaveAndApply("Đã đặt chu kỳ 120 giây!", "Cycle interval set to 120s!");
    }

    private void OnSaveAdvancedSettingsClick(object sender, RoutedEventArgs e)
        => SaveAndApply("Đã lưu toàn bộ thông số nâng cao!", "Advanced settings saved!");

    private async void OnInstallModClick(object sender, RoutedEventArgs e) => await RunInstallModAsync();

    private async Task RunInstallModAsync()
    {
        if (_isInstalling) return;
        if (!TbhService.IsValidGameDir(_prefs.GameDir)) { OnBrowseGameDirClick(this, new RoutedEventArgs()); return; }

        _isInstalling = true;
        ShowToast(IsEn ? "Installing BepInEx + TBH Auto Community..." : "Đang cài đặt BepInEx + TBH Auto Community...");
        var (ok, msg) = await TbhService.InstallOrUpdateModAsync(_prefs.GameDir, IsEn);
        _isInstalling = false;
        ReloadConfigIntoUi();
        RefreshLiveState();
        ShowToast(msg);
        if (!ok) MessageBox.Show(msg, "TBH Auto", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private async void OnUninstallModClick(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            IsEn ? "Remove BepInEx and TBH Auto from Taskbar Hero?" : "Gỡ bỏ hoàn toàn BepInEx và TBH Auto khỏi thư mục game?",
            "TBH Auto", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        var (_, msg) = await TbhService.UninstallModAsync(_prefs.GameDir, IsEn);
        RefreshLiveState();
        ShowToast(msg);
    }

    private void OnOpenGameFolderClick(object sender, RoutedEventArgs e)
    {
        if (TbhService.IsValidGameDir(_prefs.GameDir)) OnExplorerGameDirClick(sender, e);
        else OnBrowseGameDirClick(sender, e);
    }

    private void OnBrowseGameDirClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = IsEn ? "Select TaskBarHero.exe" : "Chọn file TaskBarHero.exe trong thư mục game",
            Filter = "Taskbar Hero (TaskBarHero.exe)|TaskBarHero.exe;TaskbarHero.exe|Executable (*.exe)|*.exe"
        };
        if (dlg.ShowDialog() == true)
        {
            string dir = Path.GetDirectoryName(dlg.FileName) ?? "";
            if (TbhService.IsValidGameDir(dir))
            {
                _prefs.GameDir = dir;
                TbhService.SavePrefs(_prefs);
                ReloadConfigIntoUi();
                RefreshLiveState();
                ShowToast(IsEn ? "Game folder updated!" : "Đã chọn thư mục game thành công!");
            }
        }
    }

    private void OnAutoDetectSteamClick(object sender, RoutedEventArgs e)
    {
        string found = TbhService.AutoDetectSteamGameDir();
        if (TbhService.IsValidGameDir(found))
        {
            _prefs.GameDir = found;
            TbhService.SavePrefs(_prefs);
            ReloadConfigIntoUi();
            RefreshLiveState();
            ShowToast(IsEn ? $"Found Steam game: {found}" : $"Đã tìm thấy game Steam: {found}");
        }
        else
        {
            ShowToast(IsEn ? "Could not auto-detect Steam folder." : "Không tự tìm thấy thư mục game trên Steam.");
        }
    }

    private void OnExplorerGameDirClick(object sender, RoutedEventArgs e)
    {
        if (Directory.Exists(_prefs.GameDir))
            Process.Start(new ProcessStartInfo { FileName = _prefs.GameDir, UseShellExecute = true });
    }

    private void OnOpenCfgFileClick(object sender, RoutedEventArgs e)
    {
        string cfg = TbhService.GetConfigPath(_prefs.GameDir);
        if (File.Exists(cfg))
            Process.Start(new ProcessStartInfo { FileName = cfg, UseShellExecute = true });
        else
            ShowToast(IsEn ? "Config file not created yet." : "Chưa có file cấu hình .cfg.");
    }

    private void OnLogFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FullLogBox != null) ApplyFullLogFilter();
    }

    private void OnRefreshLogsClick(object sender, RoutedEventArgs e)
    {
        _lastLogSignature = "";
        RefreshLogsView();
    }

    private void OnCopyLogsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(FullLogBox.Text ?? "");
            ShowToast(IsEn ? "Copied logs to clipboard!" : "Đã sao chép nhật ký!");
        }
        catch { }
    }

    private void OnOpenLogFileClick(object sender, RoutedEventArgs e)
    {
        string log = TbhService.GetLogPath(_prefs.GameDir);
        if (File.Exists(log))
            Process.Start(new ProcessStartInfo { FileName = log, UseShellExecute = true });
    }

    // ==================== VERIFIED SHA-256 AUTO-UPDATER ====================

    private void LoadUpdatePrefsIntoUi()
    {
        bool prev = _suppressUiEvents;
        _suppressUiEvents = true;
        if (TxtGitHubRepo != null) TxtGitHubRepo.Text = _prefs.GitHubRepo;
        if (SwAutoCheckUpdates != null) SwAutoCheckUpdates.IsChecked = _prefs.AutoCheckUpdates;
        if (UpdateStatusText != null)
        {
            string slug = UpdateService.NormalizeRepoSlug(_prefs.GitHubRepo);
            UpdateStatusText.Text = string.IsNullOrEmpty(slug)
                ? (IsEn ? $"Current: TBH Auto Community v{TbhService.BundledModVersion} • Repo not set" : $"Hiện tại: TBH Auto Community v{TbhService.BundledModVersion} • Chưa gắn kho GitHub")
                : (IsEn ? $"Current: TBH Auto Community v{TbhService.BundledModVersion} • Repo: {slug}" : $"Hiện tại: TBH Auto Community v{TbhService.BundledModVersion} • Kho: {slug}");
        }
        _suppressUiEvents = prev;
    }

    private void OnSaveUpdatePrefsClick(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents) return;
        SaveUpdatePrefsInternal(showToast: true);
    }

    private void OnSaveUpdatePrefsLostFocus(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents) return;
        SaveUpdatePrefsInternal(showToast: false);
    }

    private void SaveUpdatePrefsInternal(bool showToast)
    {
        string raw = TxtGitHubRepo?.Text?.Trim() ?? "";
        string slug = UpdateService.NormalizeRepoSlug(raw);
        _prefs.GitHubRepo = string.IsNullOrEmpty(slug) ? raw : slug;
        _prefs.AutoCheckUpdates = SwAutoCheckUpdates?.IsChecked == true;
        if (!string.IsNullOrEmpty(slug) && TxtGitHubRepo != null) TxtGitHubRepo.Text = slug;
        TbhService.SavePrefs(_prefs);
        LoadUpdatePrefsIntoUi();
        if (showToast)
        {
            ShowToast(IsEn ? "Update settings saved." : "Đã lưu cài đặt cập nhật GitHub.");
        }
    }

    private async Task RunStartupUpdateCheckAsync()
    {
        if (!_prefs.AutoCheckUpdates || string.IsNullOrWhiteSpace(UpdateService.NormalizeRepoSlug(_prefs.GitHubRepo)))
            return;
        await Task.Delay(2500);
        await CheckForUpdatesAsync(silent: true);
    }

    private async void OnCheckUpdateClick(object sender, RoutedEventArgs e)
    {
        SaveUpdatePrefsInternal(showToast: false);
        await CheckForUpdatesAsync(silent: false);
    }

    private async Task CheckForUpdatesAsync(bool silent)
    {
        string repo = TxtGitHubRepo?.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(UpdateService.NormalizeRepoSlug(repo)))
        {
            if (!silent)
            {
                UpdateStatusText.Text = IsEn ? "Enter a GitHub repository (owner/repo) first." : "Hãy nhập kho GitHub (vd: ten-github/TBHAuto) trước.";
                ShowToast(UpdateStatusText.Text);
            }
            return;
        }

        BtnCheckUpdate.IsEnabled = false;
        if (!silent) UpdateStatusText.Text = IsEn ? "Checking latest GitHub release..." : "Đang kiểm tra bản phát hành mới nhất...";

        UpdateCheckResult res = await UpdateService.CheckLatestReleaseAsync(repo, IsEn);
        _latestUpdate = res;
        BtnCheckUpdate.IsEnabled = true;
        UpdateStatusText.Text = res.Message;

        if (res.Success && res.HasUpdate)
        {
            UpdateBannerTitleText.Text = IsEn ? $"TBH Auto v{res.LatestVersion} is available!" : $"Đã có bản TBH Auto v{res.LatestVersion} mới!";
            UpdateBannerSubText.Text = string.IsNullOrEmpty(res.DownloadUrl)
                ? (IsEn ? "Click View Release to download." : "Bấm Xem Release để tải về.")
                : (IsEn ? $"Click Update Now to download & verify {res.AssetFileName}." : $"Bấm Cập nhật ngay để tự tải & xác thực {res.AssetFileName}.");
            UpdateAvailableBanner.Visibility = Visibility.Visible;
            BtnBannerUpdateNow.Visibility = string.IsNullOrEmpty(res.DownloadUrl) ? Visibility.Collapsed : Visibility.Visible;
            BtnApplyUpdate.Visibility = string.IsNullOrEmpty(res.DownloadUrl) ? Visibility.Collapsed : Visibility.Visible;
            BtnOpenRelease.Visibility = string.IsNullOrEmpty(res.ReleasePageUrl) ? Visibility.Collapsed : Visibility.Visible;
            if (!silent) ShowToast(res.Message);
        }
        else
        {
            UpdateAvailableBanner.Visibility = Visibility.Collapsed;
            BtnApplyUpdate.Visibility = Visibility.Collapsed;
            BtnOpenRelease.Visibility = string.IsNullOrEmpty(res.ReleasePageUrl) ? Visibility.Collapsed : Visibility.Visible;
            if (!silent) ShowToast(res.Message);
        }
    }

    private async void OnApplyUpdateClick(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingApp || _latestUpdate == null || string.IsNullOrEmpty(_latestUpdate.DownloadUrl)) return;
        _isUpdatingApp = true;
        BtnApplyUpdate.IsEnabled = false;
        BtnBannerUpdateNow.IsEnabled = false;
        UpdateStatusText.Text = IsEn ? "Downloading & verifying update..." : "Đang tải & xác thực bản cập nhật...";

        var (ok, msg) = await UpdateService.DownloadAndApplyUpdateAsync(
            _latestUpdate, IsEn,
            pct => Dispatcher.Invoke(() =>
            {
                UpdateStatusText.Text = IsEn ? $"Downloading v{_latestUpdate.LatestVersion}... {pct}%" : $"Đang tải v{_latestUpdate.LatestVersion}... {pct}%";
                UpdateBannerSubText.Text = UpdateStatusText.Text;
            }));

        UpdateStatusText.Text = msg;
        if (ok)
        {
            ShowToast(msg);
            await Task.Delay(600);
            Application.Current.Shutdown();
        }
        else
        {
            _isUpdatingApp = false;
            BtnApplyUpdate.IsEnabled = true;
            BtnBannerUpdateNow.IsEnabled = true;
            ShowToast(msg);
        }
    }

    private void OnOpenReleasePageClick(object sender, RoutedEventArgs e)
    {
        string url = _latestUpdate?.ReleasePageUrl;
        if (string.IsNullOrEmpty(url))
        {
            string slug = UpdateService.NormalizeRepoSlug(TxtGitHubRepo?.Text ?? "");
            if (!string.IsNullOrEmpty(slug)) url = $"https://github.com/{slug}/releases";
        }
        if (!string.IsNullOrEmpty(url) && UpdateService.IsTrustedGitHubUrl(url))
        {
            try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
        }
    }

    // ==================== SELF-VERIFY HARNESS ====================

    public void RunUiVerification(string outDir)
    {
        Directory.CreateDirectory(outDir);
        long payloadBytes = TbhService.GetEmbeddedPayloadSize();
        string gameVer = TbhService.GetGameVersion(_prefs.GameDir);
        bool modInstalled = TbhService.IsModInstalled(_prefs.GameDir, out bool hasDoorstop, out string modVer, IsEn);

        string report = string.Join(Environment.NewLine, new[]
        {
            $"GameDir={_prefs.GameDir}",
            $"IsValidGameDir={TbhService.IsValidGameDir(_prefs.GameDir)}",
            $"GameVersion={gameVer}",
            $"ModInstalled={modInstalled} (doorstop={hasDoorstop}, modVer={modVer})",
            $"EmbeddedPayloadBytes={payloadBytes}",
            $"WindowSize={ActualWidth}x{ActualHeight}"
        });
        File.WriteAllText(Path.Combine(outDir, "verify_report.txt"), report);

        _prefs.Language = "vi";
        ApplyLanguage();
        ShowView("Home");
        UpdateLayout();
        SaveVisualPng(Content as FrameworkElement, Path.Combine(outDir, "verify_home_vi.png"));

        _prefs.Language = "en";
        ApplyLanguage();
        ShowView("Home");
        UpdateLayout();
        SaveVisualPng(Content as FrameworkElement, Path.Combine(outDir, "verify_home_en.png"));

        ShowView("Settings");
        UpdateLayout();
        SaveVisualPng(Content as FrameworkElement, Path.Combine(outDir, "verify_settings_en.png"));
    }

    private static void SaveVisualPng(FrameworkElement element, string filePath)
    {
        if (element == null) return;
        int w = Math.Max(100, (int)Math.Round(element.ActualWidth));
        int h = Math.Max(100, (int)Math.Round(element.ActualHeight));
        if (w <= 100 || h <= 100)
        {
            w = 1344;
            h = 800;
            element.Measure(new Size(w, h));
            element.Arrange(new Rect(0, 0, w, h));
            element.UpdateLayout();
        }
        double dpi = 144.0;
        int pxW = (int)Math.Round(w * dpi / 96.0);
        int pxH = (int)Math.Round(h * dpi / 96.0);
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(element);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        using var fs = File.Create(filePath);
        enc.Save(fs);
    }
}

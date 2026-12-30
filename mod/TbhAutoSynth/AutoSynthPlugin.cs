using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;

namespace TbhAutoSynth;

[BepInPlugin("com.nhh.tbh.auto", "TBH Auto Community", "1.0.0")]
public class AutoSynthPlugin : BasePlugin
{
	internal const string Version = "1.0.0";

	internal static ManualLogSource Logger;

	private static ConfigFile _conf;

	private static ConfigEntry<float> _afterFillE;

	private static ConfigEntry<float> _afterSynthE;

	private static ConfigEntry<float> _cycleE;

	private static ConfigEntry<float> _afterChestE;

	private static ConfigEntry<float> _afterCorrosionE;

	private static ConfigEntry<float> _activityIdleE;

	private static ConfigEntry<int> _maxGradeE;

	private static ConfigEntry<int> _maxGradeEquipmentE;

	private static ConfigEntry<int> _corrMaxDecorationE;

	private static ConfigEntry<int> _corrMaxEngravingE;

	private static ConfigEntry<int> _corrMaxCraftingE;

	private static ConfigEntry<int> _corrMaxGearE;

	private static ConfigEntry<int> _desiredLevelE;

	private static ConfigEntry<int> _maxChestOpensE;

	private static ConfigEntry<int> _maxSynthRepeatsE;

	private static ConfigEntry<int> _maxCorrosionBatchesE;

	private static ConfigEntry<int> _tabHighGearE;

	private static ConfigEntry<int> _tabHighReliquaryE;

	private static ConfigEntry<int> _tabHighRelicE;

	private static ConfigEntry<int> _tabLowRelicReliquaryE;

	private static ConfigEntry<bool> _stashOfferingE;

	private static ConfigEntry<bool> _stashDecorationE;

	private static ConfigEntry<bool> _stashEngravingE;

	private static ConfigEntry<bool> _stashCraftingE;

	private static ConfigEntry<bool> _stashInscriptionE;

	private static ConfigEntry<bool> _stashSoulstoneE;

	private static ConfigEntry<bool> _autoStartE;

	private static ConfigEntry<bool> _autoOpenE;

	private static ConfigEntry<bool> _enableSynthE;

	private static ConfigEntry<bool> _autoChestE;

	private static ConfigEntry<bool> _repeatFullSynthE;

	private static ConfigEntry<bool> _autoCorrosionE;

	private static ConfigEntry<bool> _autoOrganizeStashE;

	private static ConfigEntry<bool> _pauseOnActivityE;

	private static bool? _prevAutoStart;

	internal static float AfterFillDelay => (_afterFillE != null) ? _afterFillE.Value : 1f;

	internal static float AfterSynthDelay => (_afterSynthE != null) ? _afterSynthE.Value : 4f;

	internal static float AfterClearDelay => (_cycleE != null) ? _cycleE.Value : 120f;

	internal static float AfterChestOpenDelay => (_afterChestE != null) ? _afterChestE.Value : 1.5f;

	internal static float AfterCorrosionClickDelay => (_afterCorrosionE != null) ? _afterCorrosionE.Value : 0.35f;

	internal static int MaxGrade => (_maxGradeE != null) ? _maxGradeE.Value : 4;

	internal static int MaxGradeEquipment => (_maxGradeEquipmentE != null) ? _maxGradeEquipmentE.Value : MaxGrade;

	internal static int CorrosionMaxGradeDecoration => (_corrMaxDecorationE != null) ? Math.Clamp(_corrMaxDecorationE.Value, -1, 9) : 3;

	internal static int CorrosionMaxGradeEngraving => (_corrMaxEngravingE != null) ? Math.Clamp(_corrMaxEngravingE.Value, -1, 9) : 3;

	internal static int CorrosionMaxGradeCrafting => (_corrMaxCraftingE != null) ? Math.Clamp(_corrMaxCraftingE.Value, -1, 9) : 3;

	internal static int CorrosionMaxGradeGear => (_corrMaxGearE != null) ? Math.Clamp(_corrMaxGearE.Value, -1, 9) : -1;

	internal static int DesiredLevel => (_desiredLevelE != null) ? _desiredLevelE.Value : 0;

	internal static int MaxChestOpensPerCycle => (_maxChestOpensE != null) ? _maxChestOpensE.Value : 40;

	internal static int MaxSynthRepeatsPerCycle => (_maxSynthRepeatsE != null) ? _maxSynthRepeatsE.Value : 10;

	internal static bool RepeatFullSynth => (_repeatFullSynthE != null) ? _repeatFullSynthE.Value : true;

	internal static bool AutoStart => (_autoStartE != null) ? _autoStartE.Value : true;

	internal static bool PauseOnActivity => (_pauseOnActivityE != null) ? _pauseOnActivityE.Value : true;

	internal static float ActivityIdleSeconds => (_activityIdleE != null) ? Math.Max(5f, _activityIdleE.Value) : 30f;

	internal static bool AutoOpenCube => (_autoOpenE != null) ? _autoOpenE.Value : true;

	internal static bool AutoOpenChest => (_autoChestE != null) ? _autoChestE.Value : true;

	internal static bool EnableSynthesis => (_enableSynthE != null) ? _enableSynthE.Value : true;

	internal static bool AutoCorrosion => (_autoCorrosionE != null) ? _autoCorrosionE.Value : true;

	internal static int MaxCorrosionBatchesPerCycle => (_maxCorrosionBatchesE != null) ? Math.Max(1, _maxCorrosionBatchesE.Value) : 15;

	internal static bool AutoOrganizeStash => (_autoOrganizeStashE != null) ? _autoOrganizeStashE.Value : true;

	internal static int TabHighGear => (_tabHighGearE != null) ? Math.Clamp(_tabHighGearE.Value, 0, 7) : 1;

	internal static int TabHighReliquary => (_tabHighReliquaryE != null) ? Math.Clamp(_tabHighReliquaryE.Value, 0, 7) : 2;

	internal static int TabHighRelic => (_tabHighRelicE != null) ? Math.Clamp(_tabHighRelicE.Value, 0, 7) : 3;

	internal static int TabLowRelicReliquary => (_tabLowRelicReliquaryE != null) ? Math.Clamp(_tabLowRelicReliquaryE.Value, 0, 7) : 4;

	internal static bool StashOfferingMaterials => (_stashOfferingE != null) ? _stashOfferingE.Value : true;

	internal static bool StashDecorationMaterials => (_stashDecorationE != null) ? _stashDecorationE.Value : true;

	internal static bool StashEngravingMaterials => (_stashEngravingE != null) ? _stashEngravingE.Value : true;

	internal static bool StashCraftingMaterials => (_stashCraftingE != null) ? _stashCraftingE.Value : true;

	internal static bool StashInscriptionScrolls => (_stashInscriptionE != null) ? _stashInscriptionE.Value : true;

	internal static bool StashSoulstones => (_stashSoulstoneE != null) ? _stashSoulstoneE.Value : true;

	internal static List<int> EnabledTypes()
	{
		return new List<int> { 0 };
	}

	internal static void ReloadConfig()
	{
		if (_conf == null)
		{
			return;
		}
		try
		{
			string before = Summary();
			_conf.Reload();
			string after = Summary();
			if (after != before)
			{
				Logger.LogInfo("Config reloaded: " + after);
			}
		}
		catch (Exception ex)
		{
			Logger.LogWarning("Config reload failed: " + ex.Message);
		}
	}

	private static string Summary()
	{
		return $"MaxGradeEquipment={MaxGradeEquipment}, Cycle={AfterClearDelay}s, AutoStart={AutoStart}, PauseOnActivity={PauseOnActivity}, Chest={AutoOpenChest}, Corrosion={AutoCorrosion}(Deco={CorrosionMaxGradeDecoration},Eng={CorrosionMaxGradeEngraving},Craft={CorrosionMaxGradeCrafting},Gear={CorrosionMaxGradeGear}), Synth={EnableSynthesis}, Stash={AutoOrganizeStash}(Tabs={TabHighGear}/{TabHighReliquary}/{TabHighRelic}/{TabLowRelicReliquary})";
	}

	internal static bool? ConsumeAutoStartChange()
	{
		bool autoStart = AutoStart;
		if (!_prevAutoStart.HasValue)
		{
			_prevAutoStart = autoStart;
			return null;
		}
		if (_prevAutoStart.Value == autoStart)
		{
			return null;
		}
		_prevAutoStart = autoStart;
		return autoStart;
	}

	public override void Load()
	{
		Logger = base.Log;
		_conf = base.Config;
		_afterFillE = base.Config.Bind("Timing", "AfterFillSeconds", 1f, "Delay after filling Cube before triggering");
		_afterSynthE = base.Config.Bind("Timing", "AfterSynthesisSeconds", 4f, "Delay after triggering Cube synthesis");
		_cycleE = base.Config.Bind("Timing", "CycleIntervalSeconds", 120f, "Interval between automation cycles (seconds)");
		_afterChestE = base.Config.Bind("Timing", "AfterChestOpenSeconds", 1.5f, "Delay after opening chests");
		_afterCorrosionE = base.Config.Bind("Timing", "AfterCorrosionClickSeconds", 0.35f, "Delay between adding items to Corrosion");
		_activityIdleE = base.Config.Bind("Timing", "ActivityIdleSeconds", 30f, "Mouse idle time before resuming when PauseOnActivity is enabled");

		_autoStartE = base.Config.Bind("General", "AutoStart", defaultValue: true, "Start automation automatically on game launch");
		_pauseOnActivityE = base.Config.Bind("General", "PauseOnActivity", defaultValue: true, "Pause automation while moving or clicking mouse in-game");
		_autoChestE = base.Config.Bind("General", "AutoOpenChest", defaultValue: true, "Automatically open stage chests");
		_autoCorrosionE = base.Config.Bind("General", "AutoCorrosion", defaultValue: true, "Automatically corrode selected materials/gear up to configured grade");
		_enableSynthE = base.Config.Bind("General", "EnableSynthesis", defaultValue: true, "Equipment-only Cube synthesis");
		_autoOpenE = base.Config.Bind("General", "AutoOpenCube", defaultValue: true, "Automatically open Cube panel when needed");
		_autoOrganizeStashE = base.Config.Bind("General", "AutoOrganizeStash", defaultValue: true, "Automatically sort items into Stash Tabs (1-7) & Material Stash");
		_tabHighGearE = base.Config.Bind("General", "TabHighGear", 1, "Stash tab for high-grade gear (0 = Disabled, 1-7)");
		_tabHighReliquaryE = base.Config.Bind("General", "TabHighReliquary", 2, "Stash tab for Immortal+ Reliquaries (0 = Disabled, 1-7)");
		_tabHighRelicE = base.Config.Bind("General", "TabHighRelic", 3, "Stash tab for Immortal+ Relics (0 = Disabled, 1-7)");
		_tabLowRelicReliquaryE = base.Config.Bind("General", "TabLowRelicReliquary", 4, "Stash tab for <= Legendary Relics & Reliquaries (0 = Disabled, 1-7)");
		_stashOfferingE = base.Config.Bind("General", "StashOfferingMaterials", defaultValue: true, "Move Offering materials to Material Stash");
		_stashDecorationE = base.Config.Bind("General", "StashDecorationMaterials", defaultValue: true, "Move Decoration stones above Corrosion threshold to Material Stash");
		_stashEngravingE = base.Config.Bind("General", "StashEngravingMaterials", defaultValue: true, "Move Engraving stones above Corrosion threshold to Material Stash");
		_stashCraftingE = base.Config.Bind("General", "StashCraftingMaterials", defaultValue: true, "Move Crafting materials above Corrosion threshold to Material Stash");
		_stashInscriptionE = base.Config.Bind("General", "StashInscriptionScrolls", defaultValue: true, "Move Inscription scrolls to Material Stash");
		_stashSoulstoneE = base.Config.Bind("General", "StashSoulstones", defaultValue: true, "Move Soulstones to Material Stash");
		_repeatFullSynthE = base.Config.Bind("General", "RepeatFullSynth", defaultValue: true, "Repeat synthesis immediately if Cube fills all 9 slots");
		_desiredLevelE = base.Config.Bind("General", "DesiredLevel", 0, "Synthesis recipe level tier (0 = highest unlocked)");

		_maxCorrosionBatchesE = base.Config.Bind("Safety", "MaxCorrosionBatchesPerCycle", 15, "Maximum Corrosion batches per cycle");
		_maxChestOpensE = base.Config.Bind("Safety", "MaxChestOpensPerCycle", 40, "Maximum chest opens per cycle");
		_maxSynthRepeatsE = base.Config.Bind("Safety", "MaxSynthRepeatsPerCycle", 10, "Maximum consecutive synthesis repeats per cycle");
		_maxGradeE = base.Config.Bind("Safety", "MaxGrade", 4, "Default max synthesis grade (0=Common .. 4=Immortal .. 9=Cosmic)");
		_maxGradeEquipmentE = base.Config.Bind("Safety", "MaxGradeEquipment", MaxGrade, "Maximum Equipment grade allowed for Cube Synthesis");
		_corrMaxDecorationE = base.Config.Bind("Safety", "CorrosionMaxGradeDecoration", 3, "Max Decoration grade to corrode (-1=Off, 0..9)");
		_corrMaxEngravingE = base.Config.Bind("Safety", "CorrosionMaxGradeEngraving", 3, "Max Engraving grade to corrode (-1=Off, 0..9)");
		_corrMaxCraftingE = base.Config.Bind("Safety", "CorrosionMaxGradeCrafting", 3, "Max Crafting material grade to corrode (-1=Off, 0..9)");
		_corrMaxGearE = base.Config.Bind("Safety", "CorrosionMaxGradeGear", -1, "Max Equipment grade to corrode (-1=Off, 0..9)");

		if (!ClassInjector.IsTypeRegisteredInIl2Cpp<AutoSynthBehaviour>())
		{
			ClassInjector.RegisterTypeInIl2Cpp<AutoSynthBehaviour>();
		}
		AddComponent<AutoSynthBehaviour>();
		Logger.LogInfo("TBH Auto Community v1.0.0 loaded: F7 = run 1 cycle, F8 = toggle auto, F9 = trigger Cube, F10 = dump status.");
	}
}

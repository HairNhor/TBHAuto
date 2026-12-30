using System;
using BepInEx.Core.Logging.Interpolation;
using BepInEx.Logging;
using TaskbarHero;
using TaskbarHero.Data;
using TaskbarHero.StatusSystem;
using TaskbarHero.UI;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TbhAutoSynth;

internal sealed class ChestOpenRunner
{
	internal enum TickResult
	{
		InProgress,
		Done
	}

	private enum OpenMode
	{
		SingleLeft,
		OneTypeRight,
		AllTypesKey
	}

	private const int StaleAbort = 3;

	private const int KeySettleTicks = 4;

	private const int KeyMaxRetries = 2;

	private UI_Stage _stageUi;

	private float _phaseEnteredAt;

	private int _opensThisCycle;

	private int _index;

	private OpenMode _mode;

	private bool _keyFired;

	private int _keyRetries;

	private int _keySettleTicks;

	private const int SlotCap = 12;

	private readonly bool[] _slotDone = new bool[12];

	private readonly int[] _staleFails = new int[12];

	private readonly int[] _countBeforeClick = new int[12]
	{
		-1, -1, -1, -1, -1, -1, -1, -1, -1, -1,
		-1, -1
	};

	internal int OpensThisCycle => _opensThisCycle;

	internal int LastOpens { get; private set; }

	private static float PhaseBudgetSeconds(OpenMode mode)
	{
		float num = Math.Max(1f, AutoSynthPlugin.AfterChestOpenDelay) + 0.5f;
		return mode switch
		{
			OpenMode.AllTypesKey => num * 3f * 4f + 15f, 
			OpenMode.OneTypeRight => 12f * num + 15f, 
			_ => (float)AutoSynthPlugin.MaxChestOpensPerCycle * num + 15f, 
		};
	}

	internal void BeginPhase()
	{
		ClearState();
		_phaseEnteredAt = Time.unscaledTime;
		_mode = DetectMode();
		AutoSynthPlugin.Logger.LogInfo("chest phase mode: " + ModeLabel(_mode));
	}

	internal void ResetSession()
	{
		ClearState();
		LastOpens = 0;
		_stageUi = null;
	}

	private void ClearState()
	{
		_opensThisCycle = 0;
		_index = 0;
		_keyFired = false;
		_keyRetries = 0;
		_keySettleTicks = 0;
		_stageUi = null;
		for (int i = 0; i < 12; i++)
		{
			_slotDone[i] = false;
			_staleFails[i] = 0;
			_countBeforeClick[i] = -1;
		}
	}

	private static OpenMode DetectMode()
	{
		if (GameInterop.HasAccountStatus(EAccountStatus.OpenAllTypeChestAllAtOnce))
		{
			return OpenMode.AllTypesKey;
		}
		if (GameInterop.HasAccountStatus(EAccountStatus.OpenOneTypeChestAllAtOnce))
		{
			return OpenMode.OneTypeRight;
		}
		return OpenMode.SingleLeft;
	}

	private static string ModeLabel(OpenMode mode)
	{
		return mode switch
		{
			OpenMode.AllTypesKey => "OpenAllType (Space / open-all key)", 
			OpenMode.OneTypeRight => "OpenOneType (right-click per chest type)", 
			_ => "single left-click", 
		};
	}

	internal TickResult Tick(bool loud, out float nextDelay)
	{
		nextDelay = Math.Max(0.75f, AutoSynthPlugin.AfterChestOpenDelay);
		bool isEnabled;
		if (_mode == OpenMode.SingleLeft && _opensThisCycle >= AutoSynthPlugin.MaxChestOpensPerCycle)
		{
			if (loud)
			{
				ManualLogSource logger = AutoSynthPlugin.Logger;
				BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(39, 1, out isEnabled);
				if (isEnabled)
				{
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral("chest phase: hit MaxChestOpensPerCycle=");
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(AutoSynthPlugin.MaxChestOpensPerCycle);
				}
				logger.LogInfo(bepInExInfoLogInterpolatedStringHandler);
			}
			return Finish(loud);
		}
		float num = PhaseBudgetSeconds(_mode);
		if (Time.unscaledTime - _phaseEnteredAt >= num)
		{
			ManualLogSource logger2 = AutoSynthPlugin.Logger;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(61, 3, out isEnabled);
			if (isEnabled)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("chest phase: timed out after ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(num, "0");
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("s ");
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("(mode=");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(_mode);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(", opens=");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(_opensThisCycle);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(") — ending phase");
			}
			logger2.LogWarning(bepInExWarningLogInterpolatedStringHandler);
			return Finish(loud);
		}
		UI_Stage uI_Stage = FindStageUi();
		if (uI_Stage == null)
		{
			AutoSynthPlugin.Logger.LogWarning("chest phase: UI_Stage not found — ending phase");
			return Finish(loud);
		}
		StageBox[] array = Boxes(uI_Stage);
		if (array.Length == 0)
		{
			AutoSynthPlugin.Logger.LogWarning("chest phase: no StageBox slots on UI_Stage — ending phase");
			return Finish(loud);
		}
		if (_mode == OpenMode.AllTypesKey)
		{
			return TickAllTypesKey(array, loud, ref nextDelay);
		}
		bool flag = _mode == OpenMode.OneTypeRight;
		PointerEventData.InputButton button = (flag ? PointerEventData.InputButton.Right : PointerEventData.InputButton.Left);
		return TickSlots(array, button, flag, loud, ref nextDelay);
	}

	private TickResult TickAllTypesKey(StageBox[] boxes, bool loud, ref float nextDelay)
	{
		int num = TotalCount(boxes);
		bool isEnabled;
		if (!_keyFired)
		{
			if (num == 0)
			{
				return Finish(loud);
			}
			if (!GameInterop.TryInvokeOpenAllBoxes())
			{
				if (GameInterop.HasAccountStatus(EAccountStatus.OpenOneTypeChestAllAtOnce))
				{
					AutoSynthPlugin.Logger.LogWarning("chest phase: open-all key unavailable — falling back to right-click");
					_mode = OpenMode.OneTypeRight;
				}
				else
				{
					AutoSynthPlugin.Logger.LogWarning("chest phase: open-all key unavailable — falling back to left-click");
					_mode = OpenMode.SingleLeft;
				}
				return Tick(loud, out nextDelay);
			}
			_keyFired = true;
			_opensThisCycle += Math.Max(1, num);
			if (loud)
			{
				ManualLogSource logger = AutoSynthPlugin.Logger;
				BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(44, 1, out isEnabled);
				if (isEnabled)
				{
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral("chest open-all key pressed (about ");
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(num);
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" chest(s))");
				}
				logger.LogInfo(bepInExInfoLogInterpolatedStringHandler);
			}
			nextDelay = Math.Max(nextDelay, 2.5f);
			return TickResult.InProgress;
		}
		if (num <= 0)
		{
			return Finish(loud);
		}
		_keySettleTicks++;
		if (_keySettleTicks < 4)
		{
			nextDelay = Math.Max(nextDelay, 1.5f);
			return TickResult.InProgress;
		}
		if (_keyRetries < 2)
		{
			_keyRetries++;
			_keySettleTicks = 0;
			if (GameInterop.TryInvokeOpenAllBoxes())
			{
				if (loud)
				{
					ManualLogSource logger2 = AutoSynthPlugin.Logger;
					BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(35, 3, out isEnabled);
					if (isEnabled)
					{
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral("chest open-all retry ");
						bepInExInfoLogInterpolatedStringHandler.AppendFormatted(_keyRetries);
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral("/");
						bepInExInfoLogInterpolatedStringHandler.AppendFormatted(2);
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" (remaining≈");
						bepInExInfoLogInterpolatedStringHandler.AppendFormatted(num);
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral(")");
					}
					logger2.LogInfo(bepInExInfoLogInterpolatedStringHandler);
				}
				nextDelay = Math.Max(nextDelay, 2.5f);
				return TickResult.InProgress;
			}
		}
		ManualLogSource logger3 = AutoSynthPlugin.Logger;
		BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(66, 1, out isEnabled);
		if (isEnabled)
		{
			bepInExWarningLogInterpolatedStringHandler.AppendLiteral("chest phase: open-all left ≈");
			bepInExWarningLogInterpolatedStringHandler.AppendFormatted(num);
			bepInExWarningLogInterpolatedStringHandler.AppendLiteral(" chest(s) after retries — ending phase");
		}
		logger3.LogWarning(bepInExWarningLogInterpolatedStringHandler);
		return Finish(loud);
	}

	private TickResult TickSlots(StageBox[] boxes, PointerEventData.InputButton button, bool onePerSlot, bool loud, ref float nextDelay)
	{
		bool flag = false;
		for (int i = 0; i < boxes.Length; i++)
		{
			int num = (_index + i) % boxes.Length;
			if (_slotDone[num] || _staleFails[num] >= 3)
			{
				continue;
			}
			StageBox box = boxes[num];
			NotePriorClickResult(num, box);
			if (_slotDone[num] || _staleFails[num] >= 3)
			{
				continue;
			}
			if (!SlotOpenable(box, out var whySkip))
			{
				if (onePerSlot)
				{
					_slotDone[num] = true;
				}
				if (loud && whySkip != null && whySkip != "inactive")
				{
					ManualLogSource logger = AutoSynthPlugin.Logger;
					bool isEnabled;
					BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(13, 2, out isEnabled);
					if (isEnabled)
					{
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral("chest skip ");
						bepInExInfoLogInterpolatedStringHandler.AppendFormatted(Label(box));
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral(": ");
						bepInExInfoLogInterpolatedStringHandler.AppendFormatted(whySkip);
					}
					logger.LogInfo(bepInExInfoLogInterpolatedStringHandler);
				}
				continue;
			}
			flag = true;
			_index = (num + 1) % boxes.Length;
			int num2 = GameInterop.BoxCount(box);
			if (!TryClickOpen(box, button, loud))
			{
				if (onePerSlot)
				{
					_slotDone[num] = true;
				}
				continue;
			}
			_opensThisCycle += ((!onePerSlot) ? 1 : Math.Max(1, num2));
			_countBeforeClick[num] = num2;
			if (onePerSlot)
			{
				_slotDone[num] = true;
			}
			nextDelay = Math.Max(nextDelay, OpenDelay(box));
			return TickResult.InProgress;
		}
		if (!flag)
		{
			return Finish(loud);
		}
		nextDelay = 1.5f;
		return TickResult.InProgress;
	}

	private void NotePriorClickResult(int slot, StageBox box)
	{
		if (_countBeforeClick[slot] < 0 || box == null)
		{
			return;
		}
		int num = GameInterop.BoxCount(box);
		if (num < 0)
		{
			_countBeforeClick[slot] = -1;
			return;
		}
		if (num < _countBeforeClick[slot])
		{
			_staleFails[slot] = 0;
			_countBeforeClick[slot] = -1;
			return;
		}
		_staleFails[slot]++;
		_countBeforeClick[slot] = -1;
		if (_staleFails[slot] >= 3)
		{
			_slotDone[slot] = true;
		}
	}

	private TickResult Finish(bool loud)
	{
		LastOpens = _opensThisCycle;
		if (loud || _opensThisCycle > 0)
		{
			ManualLogSource logger = AutoSynthPlugin.Logger;
			bool isEnabled;
			BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(25, 1, out isEnabled);
			if (isEnabled)
			{
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral("chest phase done: opened ");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(_opensThisCycle);
			}
			logger.LogInfo(bepInExInfoLogInterpolatedStringHandler);
		}
		return TickResult.Done;
	}

	private UI_Stage FindStageUi()
	{
		if (_stageUi == null)
		{
			_stageUi = UnityEngine.Object.FindObjectOfType<UI_Stage>(includeInactive: true);
		}
		return _stageUi;
	}

	private static StageBox[] Boxes(UI_Stage stage)
	{
		if (stage == null)
		{
			return Array.Empty<StageBox>();
		}
		return new StageBox[12]
		{
			stage.m_normalBox, stage.m_bossBox, stage.m_actBossBox, stage.m_contaminNormalbox, stage.m_contaminBossBox, stage.m_contaminActBossBox, stage.m_normalBoxSmall, stage.m_bossBoxSmall, stage.m_actBossBoxSmall, stage.m_contaminNormalboxSmall,
			stage.m_contaminBossBoxSmall, stage.m_contaminActBossBoxSmall
		};
	}

	private static int TotalCount(StageBox[] boxes)
	{
		int num = 0;
		bool flag = false;
		foreach (StageBox box in boxes)
		{
			if (SlotOpenable(box, out var _))
			{
				int num2 = GameInterop.BoxCount(box);
				if (num2 > 0)
				{
					num += num2;
				}
				else if (num2 < 0)
				{
					flag = true;
				}
			}
		}
		if (num > 0)
		{
			return num;
		}
		return flag ? 1 : 0;
	}

	private static string Label(StageBox box)
	{
		if (box == null)
		{
			return "?";
		}
		try
		{
			string text = box.m_boxType switch
			{
				EBoxType.NORMAL => "Normal", 
				EBoxType.BOSS => "Boss", 
				EBoxType.ACTBOSS => "ActBoss", 
				_ => box.m_boxType.ToString(), 
			};
			return (box.m_contentType == EContentType.PLAGUE) ? ("Plague " + text) : text;
		}
		catch
		{
			return box.name ?? "StageBox";
		}
	}

	private static bool SlotOpenable(StageBox box, out string whySkip)
	{
		whySkip = null;
		if (box == null || !box.gameObject.activeInHierarchy)
		{
			whySkip = "inactive";
			return false;
		}
		try
		{
			GameObject noticeInventoryFull = box.m_noticeInventoryFull;
			if (noticeInventoryFull != null && noticeInventoryFull.activeInHierarchy)
			{
				whySkip = "inventory full";
				return false;
			}
		}
		catch
		{
		}
		int num = GameInterop.BoxCount(box);
		if (num > 0)
		{
			return true;
		}
		if (num == 0)
		{
			whySkip = "count=0";
			return false;
		}
		var clickDetector = box.m_clickDetector;
		if (clickDetector == null || !clickDetector.gameObject.activeInHierarchy)
		{
			whySkip = "click detector missing";
			return false;
		}
		return true;
	}

	private static bool TryClickOpen(StageBox box, PointerEventData.InputButton button, bool loud)
	{
		bool isEnabled2;
		try
		{
			var sf = ((box != null) ? box.m_clickDetector : null);
			if (sf == null)
			{
				ManualLogSource logger = AutoSynthPlugin.Logger;
				bool isEnabled;
				BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(34, 1, out isEnabled);
				if (isEnabled)
				{
					bepInExWarningLogInterpolatedStringHandler.AppendLiteral("chest open (");
					bepInExWarningLogInterpolatedStringHandler.AppendFormatted(Label(box));
					bepInExWarningLogInterpolatedStringHandler.AppendLiteral("): click detector null");
				}
				logger.LogWarning(bepInExWarningLogInterpolatedStringHandler);
				return false;
			}
			if (!sf.gameObject.activeInHierarchy)
			{
				if (loud)
				{
					ManualLogSource logger2 = AutoSynthPlugin.Logger;
					BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(32, 1, out isEnabled2);
					if (isEnabled2)
					{
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral("chest open (");
						bepInExInfoLogInterpolatedStringHandler.AppendFormatted(Label(box));
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral("): detector inactive");
					}
					logger2.LogInfo(bepInExInfoLogInterpolatedStringHandler);
				}
				return false;
			}
			PointerEventData eventData = new PointerEventData(EventSystem.current)
			{
				button = button,
				clickCount = 1
			};
			sf.OnPointerClick(eventData);
			if (loud)
			{
				ManualLogSource logger3 = AutoSynthPlugin.Logger;
				BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(34, 2, out isEnabled2);
				if (isEnabled2)
				{
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral("clicked chest open (");
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(Label(box));
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral(") via ");
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(button.ToString().ToLowerInvariant());
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" pointer");
				}
				logger3.LogInfo(bepInExInfoLogInterpolatedStringHandler);
			}
			return true;
		}
		catch (Exception ex)
		{
			ManualLogSource logger4 = AutoSynthPlugin.Logger;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(19, 1, out isEnabled2);
			if (isEnabled2)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("chest open failed: ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(ex.Message);
			}
			logger4.LogWarning(bepInExWarningLogInterpolatedStringHandler);
			return false;
		}
	}

	private static float OpenDelay(StageBox box)
	{
		float afterChestOpenDelay = AutoSynthPlugin.AfterChestOpenDelay;
		try
		{
			if (box != null && box.m_openBoxAnimationDelayTime > 0f)
			{
				return Math.Max(afterChestOpenDelay, box.m_openBoxAnimationDelayTime + 0.25f);
			}
		}
		catch
		{
		}
		return afterChestOpenDelay;
	}

	internal void Dump()
	{
		bool isEnabled;
		try
		{
			UI_Stage uI_Stage = FindStageUi();
			int t = GameInterop.AccountStatusValue(EAccountStatus.OpenOneTypeChestAllAtOnce);
			int t2 = GameInterop.AccountStatusValue(EAccountStatus.OpenAllTypeChestAllAtOnce);
			ManualLogSource logger = AutoSynthPlugin.Logger;
			BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(61, 5, out isEnabled);
			if (isEnabled)
			{
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral("dump: stageUi=");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(uI_Stage != null);
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" autoOpenChest=");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(AutoSynthPlugin.AutoOpenChest);
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" ");
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral("OpenOneType=");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(t);
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" OpenAllType=");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(t2);
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" mode=");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(DetectMode());
			}
			logger.LogInfo(bepInExInfoLogInterpolatedStringHandler);
			if (uI_Stage == null)
			{
				return;
			}
			StageBox[] array = Boxes(uI_Stage);
			foreach (StageBox stageBox in array)
			{
				if (stageBox == null)
				{
					AutoSynthPlugin.Logger.LogInfo("dump: StageBox null");
					continue;
				}
				int t3 = GameInterop.BoxCount(stageBox);
				var clickDetector = stageBox.m_clickDetector;
				string t4 = ((clickDetector == null) ? "null" : $"active={clickDetector.gameObject.activeInHierarchy}");
				ManualLogSource logger2 = AutoSynthPlugin.Logger;
				bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(37, 4, out isEnabled);
				if (isEnabled)
				{
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral("dump: chest ");
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(Label(stageBox));
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" type=");
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(stageBox.m_boxType);
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" count=");
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(t3);
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" detector=[");
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(t4);
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral("]");
				}
				logger2.LogInfo(bepInExInfoLogInterpolatedStringHandler);
			}
		}
		catch (Exception t5)
		{
			ManualLogSource logger3 = AutoSynthPlugin.Logger;
			BepInExErrorLogInterpolatedStringHandler bepInExErrorLogInterpolatedStringHandler = new BepInExErrorLogInterpolatedStringHandler(19, 1, out isEnabled);
			if (isEnabled)
			{
				bepInExErrorLogInterpolatedStringHandler.AppendLiteral("dump chest failed: ");
				bepInExErrorLogInterpolatedStringHandler.AppendFormatted(t5);
			}
			logger3.LogError(bepInExErrorLogInterpolatedStringHandler);
		}
	}
}

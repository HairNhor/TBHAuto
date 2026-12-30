using System;
using System.Collections.Generic;
using TaskbarHero;
using TaskbarHero.Data;
using TaskbarHero.UI;
using UnityEngine;
using UnityEngine.UI;

namespace TbhAutoSynth;

internal sealed class CorrosionRunner
{
	internal enum TickResult
	{
		InProgress,
		Done
	}

	private enum Step
	{
		EnsureBag,
		Precheck,
		Recipe,
		ClearInitial,
		Fill,
		Trigger,
		Confirm,
		Settle,
		Restore,
		Finished
	}

	private const int MaxItemsPerBatch = 9;

	private const int MaxRecipeAttempts = 8;

	private const int MaxConfirmAttempts = 4;

	private const int MaxSettleAttempts = 6;

	private const int MaxRejects = 5;

	private Step _step;

	private int _bagAttempts;

	private int _recipeAttempts;

	private int _restoreAttempts;

	private int _confirmAttempts;

	private int _settleAttempts;

	private int _batches;

	private int _rejects;

	private int _batchItemCount;

	private int _corrodedThisCycle;

	private int _filledBeforeAdd = -1;

	private float _phaseEnteredAt;

	private UI_Hero _hero;

	private bool _recipeSwitched;

	private readonly HashSet<int> _offeredSlots = new HashSet<int>();

	internal int LastCorroded { get; private set; }

	private static float PhaseBudgetSeconds()
	{
		float clickDelay = Math.Max(0.2f, AutoSynthPlugin.AfterCorrosionClickDelay);
		float perBatch = 9f * clickDelay + 2f * AutoSynthPlugin.AfterSynthDelay + 8f;
		return (float)AutoSynthPlugin.MaxCorrosionBatchesPerCycle * perBatch + 20f;
	}

	internal void BeginPhase()
	{
		ClearState();
		_phaseEnteredAt = Time.unscaledTime;
	}

	internal void ResetSession()
	{
		ClearState();
		LastCorroded = 0;
		_hero = null;
	}

	private void ClearState()
	{
		_step = Step.EnsureBag;
		_bagAttempts = 0;
		_recipeAttempts = 0;
		_restoreAttempts = 0;
		_confirmAttempts = 0;
		_settleAttempts = 0;
		_batches = 0;
		_corrodedThisCycle = 0;
		_recipeSwitched = false;
		_hero = null;
		BeginBatch();
	}

	private void BeginBatch()
	{
		_rejects = 0;
		_batchItemCount = 0;
		_filledBeforeAdd = -1;
		_offeredSlots.Clear();
	}

	internal TickResult Tick(UI_Cube cube, bool loud, out float nextDelay)
	{
		nextDelay = Math.Max(0.2f, AutoSynthPlugin.AfterCorrosionClickDelay);
		if (Time.unscaledTime - _phaseEnteredAt >= PhaseBudgetSeconds() && _step != Step.Restore)
		{
			AutoSynthPlugin.Logger.LogWarning($"[Ăn Mòn] Quá thời gian xử lý (bước={_step}, mẻ={_batches}) — quay về Tổng hợp");
			_step = Step.Restore;
		}
		try
		{
			return _step switch
			{
				Step.EnsureBag => TickEnsureBag(loud, ref nextDelay),
				Step.Precheck => TickPrecheck(loud, ref nextDelay),
				Step.Recipe => TickRecipe(loud, ref nextDelay),
				Step.ClearInitial => TickClearInitial(cube, ref nextDelay),
				Step.Fill => TickFill(cube, loud, ref nextDelay),
				Step.Trigger => TickTrigger(cube, loud, ref nextDelay),
				Step.Confirm => TickConfirm(cube, ref nextDelay),
				Step.Settle => TickSettle(cube, ref nextDelay),
				_ => TickRestore(loud, ref nextDelay),
			};
		}
		catch (Exception ex)
		{
			AutoSynthPlugin.Logger.LogError("[Ăn Mòn] Lỗi xử lý: " + ex);
			_step = Step.Restore;
			return TickResult.InProgress;
		}
	}

	private TickResult TickEnsureBag(bool loud, ref float nextDelay)
	{
		if (_hero == null)
		{
			_hero = UnityEngine.Object.FindObjectOfType<UI_Hero>(includeInactive: true);
		}
		if (_hero != null && _hero.gameObject.activeInHierarchy && !GameInterop.EnsureHeroInventoryTab(_hero, loud))
		{
			_bagAttempts++;
			if (_bagAttempts < 3)
			{
				nextDelay = 0.5f;
				return TickResult.InProgress;
			}
		}
		_step = Step.Precheck;
		nextDelay = 0.1f;
		return TickResult.InProgress;
	}

	private TickResult TickPrecheck(bool loud, ref float nextDelay)
	{
		if (!GameInterop.CanReadInventoryItems || !GameInterop.CanIdentifyOfferingMaterials || !GameInterop.CanMoveItemsToCube)
		{
			AutoSynthPlugin.Logger.LogWarning("[Ăn Mòn] Không đọc được dữ liệu nguyên liệu hoặc API Cube — bỏ qua");
			return Finish(loud);
		}
		if (HasActiveInventorySlots() && !NextEligible(out _, out _, out _))
		{
			if (loud)
			{
				AutoSynthPlugin.Logger.LogInfo("[Ăn Mòn] Không có vật phẩm (Đá/Nguyên liệu/Trang bị) nào khớp mức phẩm cấp đã chọn trong túi đồ");
			}
			return Finish(loud);
		}
		_step = Step.Recipe;
		nextDelay = 0.1f;
		return TickResult.InProgress;
	}

	private TickResult TickRecipe(bool loud, ref float nextDelay)
	{
		_recipeAttempts++;
		if (_recipeAttempts == 1)
		{
			OpenRecipeDropdown();
			nextDelay = AutoSynthPlugin.AfterFillDelay;
			return TickResult.InProgress;
		}
		if (GameInterop.TrySelectMainRecipe(ERecipeType.CORROSION, out var detail))
		{
			_recipeSwitched = true;
			AutoSynthPlugin.Logger.LogInfo("[Ăn Mòn] Đã chọn công thức Ăn Mòn");
			CloseRecipeDropdown();
			_step = Step.ClearInitial;
			nextDelay = AutoSynthPlugin.AfterFillDelay;
			return TickResult.InProgress;
		}
		if (detail != null && detail.IndexOf("locked", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			AutoSynthPlugin.Logger.LogWarning("[Ăn Mòn] Công thức Ăn Mòn chưa mở khóa — bỏ qua");
			CloseRecipeDropdown();
			return Finish(loud);
		}
		if (_recipeAttempts >= MaxRecipeAttempts)
		{
			AutoSynthPlugin.Logger.LogWarning("[Ăn Mòn] Không chọn được công thức Ăn Mòn (" + detail + ") — bỏ qua vòng này");
			CloseRecipeDropdown();
			return Finish(loud);
		}
		OpenRecipeDropdown();
		nextDelay = AutoSynthPlugin.AfterFillDelay;
		return TickResult.InProgress;
	}

	private TickResult TickClearInitial(UI_Cube cube, ref float nextDelay)
	{
		int filled = GameInterop.CubeFilledCount(cube, out _);
		if (filled > 0)
		{
			CubeSlotResetButton trash = cube.m_trashToggleBtn;
			if (trash != null && trash.gameObject.activeInHierarchy && trash.m_button != null && trash.m_button.onClick != null)
			{
				trash.m_button.onClick.Invoke();
				AutoSynthPlugin.Logger.LogInfo($"[Ăn Mòn] Đã dọn {filled} vật phẩm tồn đọng trong Cube trước khi điền");
				nextDelay = AutoSynthPlugin.AfterFillDelay;
				_step = Step.Fill;
				return TickResult.InProgress;
			}
		}
		_step = Step.Fill;
		nextDelay = 0.1f;
		return TickResult.InProgress;
	}

	private TickResult TickFill(UI_Cube cube, bool loud, ref float nextDelay)
	{
		int filled = GameInterop.CubeFilledCount(cube, out var slotCount);
		int targetSlots = ((slotCount > 0) ? Math.Min(slotCount, MaxItemsPerBatch) : MaxItemsPerBatch);
		if (_filledBeforeAdd >= 0)
		{
			if (filled > _filledBeforeAdd)
			{
				_rejects = 0;
			}
			else
			{
				_rejects++;
			}
			_filledBeforeAdd = -1;
		}
		if (filled >= targetSlots)
		{
			_step = Step.Trigger;
			nextDelay = AutoSynthPlugin.AfterFillDelay;
			return TickResult.InProgress;
		}
		if (_rejects >= MaxRejects)
		{
			AutoSynthPlugin.Logger.LogWarning($"[Ăn Mòn] Game từ chối {MaxRejects} nguyên liệu liên tiếp — tiến hành ăn mòn {filled} ô hiện có");
			_step = ((filled > 0) ? Step.Trigger : Step.Restore);
			return TickResult.InProgress;
		}
		if (!NextEligible(out var slot, out var info, out var position))
		{
			if (filled > 0)
			{
				_step = Step.Trigger;
				nextDelay = AutoSynthPlugin.AfterFillDelay;
			}
			else
			{
				if (_batches == 0 && loud)
				{
					AutoSynthPlugin.Logger.LogInfo("[Ăn Mòn] Không còn vật phẩm nào khớp mức phẩm cấp đã chọn để ăn mòn");
				}
				_step = Step.Restore;
			}
			return TickResult.InProgress;
		}
		_offeredSlots.Add(position);
		_filledBeforeAdd = filled;
		AutoSynthPlugin.Logger.LogInfo($"[Ăn Mòn] Đưa vật phẩm key={info.ItemKey} ({info.ITEMTYPE}, phẩm cấp={info.GRADE}) từ ô {position} vào Cube");
		if (!GameInterop.TryMoveItemToCube(slot, out var detail))
		{
			AutoSynthPlugin.Logger.LogWarning($"[Ăn Mòn] Ô {position} — {detail}");
		}
		return TickResult.InProgress;
	}

	private TickResult TickTrigger(UI_Cube cube, bool loud, ref float nextDelay)
	{
		int filled = GameInterop.CubeFilledCount(cube, out _);
		if (filled <= 0)
		{
			_step = Step.Restore;
			return TickResult.InProgress;
		}
		if (!AllCubeSlotsSafe(cube, out var badDesc))
		{
			AutoSynthPlugin.Logger.LogWarning("[Ăn Mòn] Phát hiện vật phẩm không thuộc diện ăn mòn trong Cube (" + badDesc + ") — hủy mẻ để bảo vệ đồ!");
			CubeSlotResetButton trash = cube.m_trashToggleBtn;
			if (trash != null && trash.gameObject.activeInHierarchy && trash.m_button != null && trash.m_button.onClick != null)
			{
				trash.m_button.onClick.Invoke();
			}
			_step = Step.Restore;
			nextDelay = AutoSynthPlugin.AfterFillDelay;
			return TickResult.InProgress;
		}
		_batchItemCount = filled;
		AutoSynthPlugin.Logger.LogInfo($"[Ăn Mòn] Kích hoạt mẻ {_batches + 1} ({filled} ô vật phẩm đã lọc)");
		GameInterop.Click(cube.toggleButton_Trigger, "nút kích hoạt Ăn Mòn", loud);
		_confirmAttempts = 0;
		_settleAttempts = 0;
		_step = Step.Confirm;
		nextDelay = AutoSynthPlugin.AfterFillDelay;
		return TickResult.InProgress;
	}

	private bool AllCubeSlotsSafe(UI_Cube cube, out string badDesc)
	{
		badDesc = null;
		CubeSlotSetter setter = cube.m_cubeSlotSetter;
		Il2CppSystem.Collections.Generic.List<CubeInventorySlot> slots = ((setter != null) ? setter.m_cubeInventorySlots : null);
		if (slots == null)
		{
			return true;
		}
		Il2CppSystem.Collections.Generic.List<ItemInfoData> allItems = GameInterop.ItemInfoList();
		Dictionary<int, ItemInfoData> map = null;
		if (allItems != null)
		{
			map = new Dictionary<int, ItemInfoData>(allItems.Count);
			for (int i = 0; i < allItems.Count; i++)
			{
				ItemInfoData d = allItems[i];
				if (d != null)
				{
					map[d.ItemKey] = d;
				}
			}
		}
		if (map == null)
		{
			return true;
		}
		for (int j = 0; j < slots.Count; j++)
		{
			CubeInventorySlot s = slots[j];
			CubeInData data = ((s != null) ? s._cubeData : null);
			if (data == null)
			{
				continue;
			}
			int key = 0;
			try
			{
				key = GameInterop.CubeItemKey(data);
			}
			catch
			{
				key = 0;
			}
			if (key <= 0)
			{
				continue;
			}
			if (!map.TryGetValue(key, out var info) || !GameInterop.IsCorrodibleMaterial(info))
			{
				badDesc = $"ô {j}: key={key} ({((info != null) ? $"{info.ITEMTYPE}/{info.GRADE}" : "không rõ")})";
				return false;
			}
		}
		return true;
	}

	private TickResult TickConfirm(UI_Cube cube, ref float nextDelay)
	{
		GameObject warningPanel = cube.m_alchemyWarningPanel;
		if (warningPanel == null || !warningPanel.activeInHierarchy)
		{
			_settleAttempts = 0;
			_step = Step.Settle;
			nextDelay = AutoSynthPlugin.AfterSynthDelay;
			return TickResult.InProgress;
		}
		if (_confirmAttempts >= MaxConfirmAttempts)
		{
			AutoSynthPlugin.Logger.LogWarning("[Ăn Mòn] Bảng xác nhận không đóng sau nhiều lần bấm — quay về Tổng hợp");
			_step = Step.Restore;
			return TickResult.InProgress;
		}
		_confirmAttempts++;
		Button confirmBtn = cube.m_button_confirmAlchemy;
		if (confirmBtn != null && confirmBtn.onClick != null)
		{
			confirmBtn.onClick.Invoke();
			AutoSynthPlugin.Logger.LogInfo("[Ăn Mòn] Đã xác nhận hộp thoại cảnh báo");
		}
		else
		{
			_step = Step.Restore;
		}
		nextDelay = AutoSynthPlugin.AfterSynthDelay;
		return TickResult.InProgress;
	}

	private TickResult TickSettle(UI_Cube cube, ref float nextDelay)
	{
		int filled = GameInterop.CubeFilledCount(cube, out _);
		if (filled > 0)
		{
			_settleAttempts++;
			if (_settleAttempts < MaxSettleAttempts)
			{
				nextDelay = 1.5f;
				return TickResult.InProgress;
			}
			AutoSynthPlugin.Logger.LogWarning($"[Ăn Mòn] Vẫn còn {filled} vật phẩm trong Cube sau khi chờ — kết thúc pha Ăn Mòn");
			_step = Step.Restore;
			return TickResult.InProgress;
		}
		_corrodedThisCycle += _batchItemCount;
		_batches++;
		if (_batches >= AutoSynthPlugin.MaxCorrosionBatchesPerCycle)
		{
			AutoSynthPlugin.Logger.LogInfo($"[Ăn Mòn] Đã đạt giới hạn {AutoSynthPlugin.MaxCorrosionBatchesPerCycle} mẻ/chu kỳ");
			_step = Step.Restore;
			return TickResult.InProgress;
		}
		BeginBatch();
		_step = Step.Fill;
		nextDelay = AutoSynthPlugin.AfterFillDelay;
		return TickResult.InProgress;
	}

	private TickResult TickRestore(bool loud, ref float nextDelay)
	{
		if (!_recipeSwitched)
		{
			return Finish(loud);
		}
		_restoreAttempts++;
		if (_restoreAttempts == 1)
		{
			OpenRecipeDropdown();
			nextDelay = AutoSynthPlugin.AfterFillDelay;
			return TickResult.InProgress;
		}
		if (GameInterop.TrySelectMainRecipe(ERecipeType.SYNTHESIS, out var detail))
		{
			if (loud)
			{
				AutoSynthPlugin.Logger.LogInfo("[Ăn Mòn] Đã chuyển Cube về lại Tổng hợp");
			}
		}
		else if (_restoreAttempts < MaxRecipeAttempts)
		{
			OpenRecipeDropdown();
			nextDelay = AutoSynthPlugin.AfterFillDelay;
			return TickResult.InProgress;
		}
		else
		{
			AutoSynthPlugin.Logger.LogWarning("[Ăn Mòn] Không chuyển lại Tổng hợp được (" + detail + ")");
		}
		CloseRecipeDropdown();
		_recipeSwitched = false;
		return Finish(loud);
	}

	private static ComboBoxButton MainRecipeCombo()
	{
		UI_Cube cube = UnityEngine.Object.FindObjectOfType<UI_Cube>(includeInactive: true);
		return (cube != null) ? cube.m_mainRecipeToggleBtn : null;
	}

	private static void OpenRecipeDropdown()
	{
		GameInterop.OpenComboBox(MainRecipeCombo(), "danh sách công thức Cube (mở)");
	}

	private static void CloseRecipeDropdown()
	{
		GameInterop.CloseComboBox(MainRecipeCombo(), "danh sách công thức Cube (đóng)");
	}

	private TickResult Finish(bool loud)
	{
		LastCorroded = _corrodedThisCycle;
		_step = Step.Finished;
		if (loud || _corrodedThisCycle > 0)
		{
			AutoSynthPlugin.Logger.LogInfo($"[Ăn Mòn] Hoàn tất: đã ăn mòn {_corrodedThisCycle} ô vật phẩm trong {_batches} mẻ");
		}
		return TickResult.Done;
	}

	private bool HasActiveInventorySlots()
	{
		Il2CppSystem.Collections.Generic.List<InventorySlot> list = InventorySlots();
		if (list == null || list.Count == 0)
		{
			return false;
		}
		for (int i = 0; i < list.Count; i++)
		{
			if (list[i] != null && list[i].gameObject.activeInHierarchy)
			{
				return true;
			}
		}
		return false;
	}

	private bool NextEligible(out InventorySlot slot, out ItemInfoData info, out int position)
	{
		slot = null;
		info = null;
		position = -1;
		Il2CppSystem.Collections.Generic.List<InventorySlot> list = InventorySlots();
		if (list == null)
		{
			return false;
		}
		for (int i = 0; i < list.Count; i++)
		{
			if (_offeredSlots.Contains(i))
			{
				continue;
			}
			InventorySlot invSlot = list[i];
			if (invSlot == null || !invSlot.gameObject.activeInHierarchy)
			{
				continue;
			}
			ItemInfoData itemInfo = GameInterop.InventoryItemInfo(invSlot);
			if (itemInfo != null && IsEligible(invSlot, itemInfo))
			{
				slot = invSlot;
				info = itemInfo;
				position = i;
				return true;
			}
		}
		return false;
	}

	private static bool IsEligible(InventorySlot slot, ItemInfoData info)
	{
		if (!GameInterop.IsCorrodibleMaterial(info))
		{
			return false;
		}
		if (GameInterop.IsSlotLockedOrReserved(slot))
		{
			return false;
		}
		return true;
	}

	private Il2CppSystem.Collections.Generic.List<InventorySlot> InventorySlots()
	{
		if (_hero == null)
		{
			_hero = UnityEngine.Object.FindObjectOfType<UI_Hero>(includeInactive: true);
		}
		return (_hero != null) ? _hero.inventorySlots : null;
	}

	internal void Dump()
	{
		try
		{
			Il2CppSystem.Collections.Generic.List<InventorySlot> list = InventorySlots();
			int eligible = 0;
			if (list != null)
			{
				for (int i = 0; i < list.Count; i++)
				{
					InventorySlot s = list[i];
					ItemInfoData info = GameInterop.InventoryItemInfo(s);
					if (info != null && IsEligible(s, info))
					{
						eligible++;
					}
				}
			}
			AutoSynthPlugin.Logger.LogInfo($"[Kiểm tra Ăn Mòn] bật={AutoSynthPlugin.AutoCorrosion}, vật phẩm khớp bộ lọc khả dụng={eligible}");
		}
		catch (Exception ex)
		{
			AutoSynthPlugin.Logger.LogError("[Kiểm tra Ăn Mòn] Lỗi: " + ex);
		}
	}
}

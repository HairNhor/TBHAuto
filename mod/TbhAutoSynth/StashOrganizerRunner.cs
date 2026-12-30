using System;
using System.Collections.Generic;
using TaskbarHero;
using TaskbarHero.Data;
using TaskbarHero.UI;
using UnityEngine;

namespace TbhAutoSynth;

internal sealed class StashOrganizerRunner
{
	internal enum TickResult
	{
		InProgress,
		Done
	}

	private readonly struct StashDestination : IEquatable<StashDestination>
	{
		public readonly bool IsMaterialStash;

		public readonly EMaterialType MaterialType;

		public readonly int TabNumber;

		public bool IsValid => IsMaterialStash || TabNumber > 0;

		private StashDestination(bool isMat, EMaterialType matType, int tab)
		{
			IsMaterialStash = isMat;
			MaterialType = matType;
			TabNumber = tab;
		}

		public static StashDestination None => new StashDestination(isMat: false, EMaterialType.NONE, 0);

		public static StashDestination Material(EMaterialType matType)
		{
			return new StashDestination(isMat: true, matType, 0);
		}

		public static StashDestination NormalTab(int tabNumber)
		{
			return new StashDestination(isMat: false, EMaterialType.NONE, tabNumber);
		}

		public string Label
		{
			get
			{
				if (IsMaterialStash)
				{
					string matVi = MaterialType switch
					{
						EMaterialType.DECORATION => "Nguyên Liệu Trang Trí",
						EMaterialType.ENGRAVING => "Nguyên Liệu Chạm Khắc",
						EMaterialType.INSCRIPTION => "Nguyên Liệu Khắc Ấn (Cuộn giấy)",
						EMaterialType.CRAFTING => "Nguyên Liệu Chế Tạo",
						EMaterialType.OFFERING => "Nguyên Liệu Hiến (Xu 10 năm / 50 năm)",
						EMaterialType.SOULSTONE => "Đá Linh Hồn",
						_ => MaterialType.ToString(),
					};
					return $"Kho Nguyên Liệu [{matVi}]";
				}
				return $"Kho đồ Tab {TabNumber}";
			}
		}

		public bool Equals(StashDestination other)
		{
			return IsMaterialStash == other.IsMaterialStash && MaterialType == other.MaterialType && TabNumber == other.TabNumber;
		}

		public override bool Equals(object obj)
		{
			return obj is StashDestination other && Equals(other);
		}

		public override int GetHashCode()
		{
			return ((IsMaterialStash ? 1 : 0) * 397) ^ ((int)MaterialType * 31) ^ TabNumber;
		}
	}

	private enum Step
	{
		EnsureBag,
		ScanPrecheck,
		OpenStash,
		SelectTargetAndMove,
		VerifyMove,
		Finished
	}

	private const int MaxStashOpenAttempts = 4;

	private const int MaxTabSelectAttempts = 5;

	private Step _step;

	private UI_Hero _hero;

	private int _bagAttempts;

	private int _stashOpenAttempts;

	private int _tabSelectAttempts;

	private int _pendingSlotIndex = -1;

	private int _pendingItemKey;

	private StashDestination _currentDest;

	private int _movedThisCycle;

	private float _phaseEnteredAt;

	private readonly HashSet<int> _failedSlots = new HashSet<int>();

	private readonly Dictionary<StashDestination, int> _destConsecutiveFails = new Dictionary<StashDestination, int>();

	private readonly HashSet<StashDestination> _blockedDests = new HashSet<StashDestination>();

	internal int LastMoved { get; private set; }

	internal void BeginPhase()
	{
		ClearState();
		_phaseEnteredAt = Time.unscaledTime;
	}

	internal void ResetSession()
	{
		ClearState();
		LastMoved = 0;
	}

	private void ClearState()
	{
		_step = Step.EnsureBag;
		_hero = null;
		_bagAttempts = 0;
		_stashOpenAttempts = 0;
		_tabSelectAttempts = 0;
		_pendingSlotIndex = -1;
		_pendingItemKey = 0;
		_currentDest = StashDestination.None;
		_movedThisCycle = 0;
		_failedSlots.Clear();
		_destConsecutiveFails.Clear();
		_blockedDests.Clear();
	}

	internal TickResult Tick(bool loud, out float nextDelay)
	{
		nextDelay = 0.35f;
		if (Time.unscaledTime - _phaseEnteredAt >= 90f && _step != Step.Finished)
		{
			AutoSynthPlugin.Logger.LogWarning($"[Cất Kho] Quá thời gian xử lý (đã cất {_movedThisCycle} món) — kết thúc pha cất kho");
			return Finish(loud);
		}
		try
		{
			return _step switch
			{
				Step.EnsureBag => TickEnsureBag(loud, ref nextDelay),
				Step.ScanPrecheck => TickScanPrecheck(loud, ref nextDelay),
				Step.OpenStash => TickOpenStash(loud, ref nextDelay),
				Step.SelectTargetAndMove => TickSelectTargetAndMove(loud, ref nextDelay),
				Step.VerifyMove => TickVerifyMove(ref nextDelay),
				_ => Finish(loud),
			};
		}
		catch (Exception ex)
		{
			AutoSynthPlugin.Logger.LogError("[Cất Kho] Lỗi xử lý: " + ex);
			return Finish(loud);
		}
	}

	private TickResult TickEnsureBag(bool loud, ref float nextDelay)
	{
		if (!GameInterop.CanReadInventoryItems || !GameInterop.CanMoveItemsToCube)
		{
			return Finish(loud);
		}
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
		_step = Step.ScanPrecheck;
		nextDelay = 0.1f;
		return TickResult.InProgress;
	}

	private TickResult TickScanPrecheck(bool loud, ref float nextDelay)
	{
		if (!FindNextCandidate(StashDestination.None, out _, out _, out _, out _))
		{
			return Finish(loud);
		}
		MainMenuAccess.Reset();
		_stashOpenAttempts = 0;
		_step = Step.OpenStash;
		nextDelay = 0.15f;
		return TickResult.InProgress;
	}

	private TickResult TickOpenStash(bool loud, ref float nextDelay)
	{
		UI_RemakeStash stash = GameInterop.FindRemakeStash();
		if (stash != null && stash.gameObject.activeInHierarchy)
		{
			if (_hero == null)
			{
				_hero = UnityEngine.Object.FindObjectOfType<UI_Hero>(includeInactive: true);
			}
			if (_hero != null && !GameInterop.EnsureHeroInventoryTab(_hero, loud))
			{
				nextDelay = 0.5f;
				return TickResult.InProgress;
			}
			_step = Step.SelectTargetAndMove;
			nextDelay = 0.2f;
			return TickResult.InProgress;
		}
		if (_stashOpenAttempts >= MaxStashOpenAttempts)
		{
			AutoSynthPlugin.Logger.LogWarning("[Cất Kho] Không tự mở được Kho đồ — sẽ thử lại ở chu kỳ tiếp theo");
			return Finish(loud);
		}
		MainMenuAccess.PanelResult res = MainMenuAccess.TryOpenContentPanel("Stash", "Mở Kho đồ", loud: true, out nextDelay, out var spentAttempt);
		if (res == MainMenuAccess.PanelResult.Clicked || spentAttempt)
		{
			_stashOpenAttempts++;
			nextDelay = Math.Min(nextDelay, 1.5f);
		}
		else if (res == MainMenuAccess.PanelResult.Failed)
		{
			return Finish(loud);
		}
		return TickResult.InProgress;
	}

	private TickResult TickSelectTargetAndMove(bool loud, ref float nextDelay)
	{
		UI_RemakeStash stash = GameInterop.FindRemakeStash();
		if (stash == null || !stash.gameObject.activeInHierarchy)
		{
			_step = Step.OpenStash;
			nextDelay = 0.5f;
			return TickResult.InProgress;
		}
		if (!FindNextCandidate(_currentDest, out var slot, out var info, out var pos, out var dest))
		{
			return Finish(loud);
		}
		if (!dest.Equals(_currentDest))
		{
			_currentDest = dest;
			_tabSelectAttempts = 0;
		}
		bool ok;
		bool alreadySelected;
		string detail;
		if (dest.IsMaterialStash)
		{
			ok = GameInterop.TrySelectMaterialStash(stash, dest.MaterialType, out alreadySelected, out detail);
		}
		else
		{
			ok = GameInterop.TrySelectStashTab(stash, dest.TabNumber, out alreadySelected, out detail);
		}
		if (!ok)
		{
			_tabSelectAttempts++;
			if (_tabSelectAttempts >= MaxTabSelectAttempts)
			{
				AutoSynthPlugin.Logger.LogWarning($"[Cất Kho] Không mở được {dest.Label} ({detail}) — bỏ qua ngăn này");
				_blockedDests.Add(dest);
				_currentDest = StashDestination.None;
			}
			nextDelay = 0.5f;
			return TickResult.InProgress;
		}
		if (!alreadySelected)
		{
			if (loud && !string.IsNullOrEmpty(detail))
			{
				AutoSynthPlugin.Logger.LogInfo($"[Cất Kho] {detail}");
			}
			nextDelay = 0.5f;
			return TickResult.InProgress;
		}
		_tabSelectAttempts = 0;
		_pendingSlotIndex = pos;
		_pendingItemKey = info.ItemKey;
		AutoSynthPlugin.Logger.LogInfo($"[Cất Kho] Chuyển key={info.ItemKey} ({info.ITEMTYPE}/{info.GRADE}) từ ô {pos} vào {dest.Label}");
		bool moved = (dest.IsMaterialStash ? GameInterop.TryMoveItemToMaterialStash(slot, out var moveDetail) : GameInterop.TryMoveItemToStash(slot, out moveDetail));
		if (!moved)
		{
			AutoSynthPlugin.Logger.LogWarning($"[Cất Kho] Ô {pos} -> {dest.Label} thất bại: {moveDetail}");
			RecordMoveFailure(pos, dest);
			nextDelay = 0.35f;
			return TickResult.InProgress;
		}
		_step = Step.VerifyMove;
		nextDelay = 0.35f;
		return TickResult.InProgress;
	}

	private TickResult TickVerifyMove(ref float nextDelay)
	{
		Il2CppSystem.Collections.Generic.List<InventorySlot> list = InventorySlots();
		bool stillSame = false;
		if (list != null && _pendingSlotIndex >= 0 && _pendingSlotIndex < list.Count)
		{
			InventorySlot slot = list[_pendingSlotIndex];
			ItemInfoData cur = GameInterop.InventoryItemInfo(slot);
			if (cur != null && cur.ItemKey == _pendingItemKey)
			{
				stillSame = true;
			}
		}
		if (!stillSame)
		{
			_movedThisCycle++;
			_destConsecutiveFails[_currentDest] = 0;
		}
		else
		{
			RecordMoveFailure(_pendingSlotIndex, _currentDest);
		}
		_pendingSlotIndex = -1;
		_pendingItemKey = 0;
		_step = Step.SelectTargetAndMove;
		nextDelay = 0.25f;
		return TickResult.InProgress;
	}

	private void RecordMoveFailure(int slotPos, StashDestination dest)
	{
		_failedSlots.Add(slotPos);
		int fails = (_destConsecutiveFails.TryGetValue(dest, out var prev) ? (prev + 1) : 1);
		_destConsecutiveFails[dest] = fails;
		if (fails >= 3)
		{
			AutoSynthPlugin.Logger.LogWarning($"[Cất Kho] {dest.Label} có thể đã đầy — tạm bỏ qua ngăn này");
			_blockedDests.Add(dest);
			_currentDest = StashDestination.None;
		}
	}

	private TickResult Finish(bool loud)
	{
		LastMoved = _movedThisCycle;
		_step = Step.Finished;
		if (loud || _movedThisCycle > 0)
		{
			AutoSynthPlugin.Logger.LogInfo($"[Cất Kho] Hoàn tất: đã phân loại & cất {_movedThisCycle} vật phẩm vào Kho đồ / Kho Nguyên Liệu");
		}
		return TickResult.Done;
	}

	private Il2CppSystem.Collections.Generic.List<InventorySlot> InventorySlots()
	{
		if (_hero == null)
		{
			_hero = UnityEngine.Object.FindObjectOfType<UI_Hero>(includeInactive: true);
		}
		return (_hero != null) ? _hero.inventorySlots : null;
	}

	private static StashDestination ClassifyItem(ItemInfoData info)
	{
		if (info == null)
		{
			return StashDestination.None;
		}
		int grade = (int)info.GRADE;
		if (info.ITEMTYPE == EItemType.MATERIAL)
		{
			if (!GameInterop.TryGetMaterialInfo(info.ItemKey, out var matType, out var isMatStashSlot) || !isMatStashSlot)
			{
				return StashDestination.None;
			}
			switch (matType)
			{
			case EMaterialType.INSCRIPTION:
				return AutoSynthPlugin.StashInscriptionScrolls ? StashDestination.Material(EMaterialType.INSCRIPTION) : StashDestination.None;
			case EMaterialType.SOULSTONE:
				return AutoSynthPlugin.StashSoulstones ? StashDestination.Material(EMaterialType.SOULSTONE) : StashDestination.None;
			case EMaterialType.OFFERING:
				// Cất toàn bộ Đá / Xu Hiến Dâng vào Kho Nguyên Liệu để người dùng tự hiến dâng
				return AutoSynthPlugin.StashOfferingMaterials ? StashDestination.Material(EMaterialType.OFFERING) : StashDestination.None;
			case EMaterialType.DECORATION:
			{
				if (!AutoSynthPlugin.StashDecorationMaterials) return StashDestination.None;
				int maxCorr = AutoSynthPlugin.AutoCorrosion ? AutoSynthPlugin.CorrosionMaxGradeDecoration : -1;
				return (grade > maxCorr) ? StashDestination.Material(matType) : StashDestination.None;
			}
			case EMaterialType.ENGRAVING:
			{
				if (!AutoSynthPlugin.StashEngravingMaterials) return StashDestination.None;
				int maxCorr = AutoSynthPlugin.AutoCorrosion ? AutoSynthPlugin.CorrosionMaxGradeEngraving : -1;
				return (grade > maxCorr) ? StashDestination.Material(matType) : StashDestination.None;
			}
			case EMaterialType.CRAFTING:
			{
				if (!AutoSynthPlugin.StashCraftingMaterials) return StashDestination.None;
				int maxCorr = AutoSynthPlugin.AutoCorrosion ? AutoSynthPlugin.CorrosionMaxGradeCrafting : -1;
				return (grade > maxCorr) ? StashDestination.Material(matType) : StashDestination.None;
			}
			default:
				return StashDestination.None;
			}
		}
		if (info.ITEMTYPE == EItemType.GEAR)
		{
			bool isReliquary = info.PARTS == EItemParts.RELIQUARY || info.ItemSynthesisType == EItemSynthesisType.RELIQUARY;
			bool isRelic = info.PARTS == EItemParts.RELIC || info.ItemSynthesisType == EItemSynthesisType.RELIC;
			if (isReliquary)
			{
				int tab = (grade >= (int)EGradeType.IMMORTAL) ? AutoSynthPlugin.TabHighReliquary : AutoSynthPlugin.TabLowRelicReliquary;
				return (tab > 0) ? StashDestination.NormalTab(tab) : StashDestination.None;
			}
			if (isRelic)
			{
				int tab = (grade >= (int)EGradeType.IMMORTAL) ? AutoSynthPlugin.TabHighRelic : AutoSynthPlugin.TabLowRelicReliquary;
				return (tab > 0) ? StashDestination.NormalTab(tab) : StashDestination.None;
			}
			if (info.ItemSynthesisType == EItemSynthesisType.Gear && grade > AutoSynthPlugin.MaxGradeEquipment)
			{
				int tab = AutoSynthPlugin.TabHighGear;
				return (tab > 0) ? StashDestination.NormalTab(tab) : StashDestination.None;
			}
		}
		return StashDestination.None;
	}

	private static int DestinationSortOrder(StashDestination d)
	{
		if (d.IsMaterialStash)
		{
			return (int)d.MaterialType;
		}
		return 100 + d.TabNumber;
	}

	private bool FindNextCandidate(StashDestination preferredDest, out InventorySlot bestSlot, out ItemInfoData bestInfo, out int bestPos, out StashDestination bestDest)
	{
		bestSlot = null;
		bestInfo = null;
		bestPos = -1;
		bestDest = StashDestination.None;
		Il2CppSystem.Collections.Generic.List<InventorySlot> list = InventorySlots();
		if (list == null)
		{
			return false;
		}
		int bestOrder = int.MaxValue;
		for (int i = 0; i < list.Count; i++)
		{
			if (_failedSlots.Contains(i))
			{
				continue;
			}
			InventorySlot s = list[i];
			if (s == null || !s.gameObject.activeInHierarchy)
			{
				continue;
			}
			if (GameInterop.IsSlotLockedOrReserved(s))
			{
				continue;
			}
			ItemInfoData info = GameInterop.InventoryItemInfo(s);
			StashDestination dest = ClassifyItem(info);
			if (!dest.IsValid || _blockedDests.Contains(dest))
			{
				continue;
			}
			// Ưu tiên lấy hết các món cùng ngăn kho hiện tại trước khi chuyển tab khác
			if (preferredDest.IsValid && dest.Equals(preferredDest))
			{
				bestSlot = s;
				bestInfo = info;
				bestPos = i;
				bestDest = dest;
				return true;
			}
			int order = DestinationSortOrder(dest);
			if (order < bestOrder)
			{
				bestOrder = order;
				bestSlot = s;
				bestInfo = info;
				bestPos = i;
				bestDest = dest;
			}
		}
		return bestSlot != null;
	}

	internal void Dump()
	{
		try
		{
			Il2CppSystem.Collections.Generic.List<InventorySlot> list = InventorySlots();
			int count = 0;
			if (list != null)
			{
				for (int i = 0; i < list.Count; i++)
				{
					ItemInfoData info = GameInterop.InventoryItemInfo(list[i]);
					if (ClassifyItem(info).IsValid)
					{
						count++;
					}
				}
			}
			AutoSynthPlugin.Logger.LogInfo($"[Kiểm tra Cất Kho] bật={AutoSynthPlugin.AutoOrganizeStash}, số món chờ phân loại vào kho={count}");
		}
		catch (Exception ex)
		{
			AutoSynthPlugin.Logger.LogError("[Kiểm tra Cất Kho] Lỗi: " + ex);
		}
	}
}

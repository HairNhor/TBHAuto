using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TS;
using TaskbarHero;
using TaskbarHero.Data;
using TaskbarHero.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TbhAutoSynth;

public class AutoSynthBehaviour : MonoBehaviour
{
	private enum LoopMode
	{
		Off,
		Armed,
		OneShot
	}

	private enum Phase
	{
		Idle,
		Fill,
		Synth,
		Clear,
		Chest,
		Corrosion,
		Stash
	}

	private enum CycleStep
	{
		Chest,
		Corrosion,
		Synthesis,
		Stash
	}

	private enum TypeSelectResult
	{
		Pending,
		Selected,
		Unavailable
	}

	private const float BootDelaySeconds = 30f;

	private LoopMode _mode;

	private Phase _phase;

	private CycleStep[] _steps = Array.Empty<CycleStep>();

	private int _stepIndex;

	private int _cycles;

	private bool _mainRecipeSelected;

	private int _mainRecipeAttempts;

	private bool _recipeSelected;

	private int _recipeAttempts;

	private bool _typeSelected;

	private int _currentType;

	private float _nextTick;

	private float _nextOpenAttempt;

	private bool _loggedCubeOpenFailed;

	private int _cubePanelClicks;

	private readonly ChestOpenRunner _chests;

	private readonly CorrosionRunner _corrosion;

	private readonly StashOrganizerRunner _stash;

	private UI_Cube _cube;

	private bool _legacyInputBroken;

	private bool _autoStartApplied;

	private float _bootReadyAt = -1f;

	private float _nextConfigReload;

	private float _nextStatusWrite;

	private float _nextCmdCheck;

	private bool _paused;

	private float _resumeAt;

	private bool _haveMouse;

	private Vector3 _lastMouse;

	private int _lastSynthCount = -1;

	private int _lastSynthGrade = -1;

	private int _synthRepeats;

	private bool _lastFillFull;

	private static readonly string StatusPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "tbh-companion", "autosynth-status.json");

	private static readonly string CommandPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "tbh-companion", "autosynth-cmd.txt");

	private Dictionary<int, int> _gradeByItemKey;

	private Dictionary<int, bool> _isGearByItemKey;

	private static readonly string[] GradeNamesVi = new string[10]
	{
		"Thường", "Không thường", "Hiếm", "Huyền thoại", "Bất tử",
		"Arcana", "Siêu việt", "Thiên giới", "Thần thánh", "Vũ trụ"
	};

	private bool LoopRunning => _mode != LoopMode.Off;

	public AutoSynthBehaviour(IntPtr ptr)
		: base(ptr)
	{
		_chests = new ChestOpenRunner();
		_corrosion = new CorrosionRunner();
		_stash = new StashOrganizerRunner();
	}

	private void WriteStatus()
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(StatusPath));
			string contents = "{\"version\":\"1.0.0\",\"auto\":" + (LoopRunning ? "true" : "false")
				+ ",\"phase\":\"" + _phase.ToString() + "\""
				+ ",\"cycles\":" + _cycles
				+ ",\"lastCount\":" + _lastSynthCount
				+ ",\"lastGrade\":" + _lastSynthGrade
				+ ",\"lastChestOpens\":" + _chests.LastOpens
				+ ",\"lastCorroded\":" + _corrosion.LastCorroded
				+ ",\"lastStashed\":" + _stash.LastMoved
				+ ",\"autoCorrosion\":" + (AutoSynthPlugin.AutoCorrosion ? "true" : "false")
				+ ",\"autoOrganizeStash\":" + (AutoSynthPlugin.AutoOrganizeStash ? "true" : "false")
				+ ",\"maxGrade\":" + AutoSynthPlugin.MaxGradeEquipment
				+ ",\"autoOpenChest\":" + (AutoSynthPlugin.AutoOpenChest ? "true" : "false")
				+ ",\"enableSynthesis\":" + (AutoSynthPlugin.EnableSynthesis ? "true" : "false")
				+ ",\"pauseOnActivity\":" + (AutoSynthPlugin.PauseOnActivity ? "true" : "false")
				+ ",\"paused\":" + (_paused ? "true" : "false")
				+ ",\"cycleIntervalSeconds\":" + (int)AutoSynthPlugin.AfterClearDelay
				+ ",\"updatedUtc\":\"" + DateTime.UtcNow.ToString("o") + "\"}";
			File.WriteAllText(StatusPath, contents);
		}
		catch
		{
		}
	}

	private void Update()
	{
		if (_bootReadyAt < 0f)
		{
			_bootReadyAt = Time.unscaledTime + BootDelaySeconds;
			AutoSynthPlugin.Logger.LogInfo($"Đang chờ {BootDelaySeconds:0} giây để giao diện game khởi tạo xong...");
		}
		bool ready = Time.unscaledTime >= _bootReadyAt;
		if (Time.unscaledTime >= _nextConfigReload)
		{
			_nextConfigReload = Time.unscaledTime + 10f;
			AutoSynthPlugin.ReloadConfig();
			bool? autoChanged = AutoSynthPlugin.ConsumeAutoStartChange();
			if (autoChanged.HasValue && ready)
			{
				SetAuto(autoChanged.Value, "từ bảng điều khiển");
			}
		}
		if (Time.unscaledTime >= _nextCmdCheck)
		{
			_nextCmdCheck = Time.unscaledTime + 0.25f;
			ProcessExternalCommands(ready);
		}
		if (Time.unscaledTime >= _nextStatusWrite)
		{
			_nextStatusWrite = Time.unscaledTime + 2f;
			WriteStatus();
		}
		if (KeyDown(KeyCode.F7))
		{
			StartOneShotCycle();
		}
		if (KeyDown(KeyCode.F8))
		{
			SetAuto(_mode == LoopMode.Off, null);
		}
		if (KeyDown(KeyCode.F9))
		{
			UI_Cube cube = FindCube();
			if (CubeOpen(cube))
			{
				GameInterop.Click(cube.toggleButton_Trigger, "nút kích hoạt Cube", loud: true);
			}
			else
			{
				AutoSynthPlugin.Logger.LogInfo("F9: bảng Cube chưa mở");
			}
		}
		if (KeyDown(KeyCode.F10))
		{
			DumpState();
		}
		if (!ready)
		{
			return;
		}
		if (!_autoStartApplied)
		{
			_autoStartApplied = true;
			if (AutoSynthPlugin.AutoStart)
			{
				_mode = LoopMode.Armed;
				_phase = Phase.Idle;
				BeginCycleWork();
				AutoSynthPlugin.Logger.LogInfo("TBH Auto Community v1.0.0 ĐÃ BẬT khi vào game. F7 = chạy 1 vòng, F8 = bật/tắt.");
			}
			else
			{
				AutoSynthPlugin.Logger.LogInfo("Tự động hóa đang TẠM DỪNG (AutoStart=false). Nhấn F7 để chạy 1 vòng, hoặc F8 để bật tự động.");
			}
		}
		WatchActivity();
		if (!_paused && LoopRunning && !(Time.unscaledTime < _nextTick))
		{
			_nextTick = Time.unscaledTime + 1.5f;
			Tick();
		}
	}

	private void ProcessExternalCommands(bool ready)
	{
		try
		{
			if (!File.Exists(CommandPath))
			{
				return;
			}
			string raw = File.ReadAllText(CommandPath);
			File.Delete(CommandPath);
			if (string.IsNullOrWhiteSpace(raw))
			{
				return;
			}
			string[] lines = raw.Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
			foreach (string line in lines)
			{
				string cmd = line.Trim().ToUpperInvariant();
				switch (cmd)
				{
				case "RELOAD_CONFIG":
					AutoSynthPlugin.ReloadConfig();
					_nextStatusWrite = 0f;
					break;
				case "RUN_ONCE":
					AutoSynthPlugin.ReloadConfig();
					if (!ready)
					{
						_bootReadyAt = Time.unscaledTime;
					}
					StartOneShotCycle();
					_nextStatusWrite = 0f;
					break;
				case "TOGGLE_AUTO":
					AutoSynthPlugin.ReloadConfig();
					if (!ready)
					{
						_bootReadyAt = Time.unscaledTime;
						_autoStartApplied = true;
					}
					SetAuto(_mode == LoopMode.Off, "từ TBH Auto");
					_nextStatusWrite = 0f;
					break;
				case "SET_AUTO_ON":
					AutoSynthPlugin.ReloadConfig();
					if (!ready)
					{
						_bootReadyAt = Time.unscaledTime;
						_autoStartApplied = true;
					}
					SetAuto(on: true, "từ TBH Auto");
					_nextStatusWrite = 0f;
					break;
				case "SET_AUTO_OFF":
					SetAuto(on: false, "từ TBH Auto");
					_nextStatusWrite = 0f;
					break;
				case "TRIGGER_CUBE":
				{
					UI_Cube cube = FindCube();
					if (CubeOpen(cube))
					{
						GameInterop.Click(cube.toggleButton_Trigger, "nút kích hoạt Cube", loud: true);
					}
					break;
				}
				case "DUMP_STATE":
					DumpState();
					break;
				}
			}
		}
		catch
		{
		}
	}

	private void StartOneShotCycle()
	{
		ClearPause();
		if (_mode == LoopMode.Armed)
		{
			BeginCycleWork();
			AutoSynthPlugin.Logger.LogInfo("F7: chạy lại chu kỳ ngay (chế độ tự động vẫn BẬT)");
			return;
		}
		_mode = LoopMode.OneShot;
		BeginCycleWork();
		AutoSynthPlugin.Logger.LogInfo($"F7: bắt đầu chạy 1 vòng ({StepList()}), sau đó tự dừng");
	}

	private void SetAuto(bool on, string reason)
	{
		ClearPause();
		_mode = (on ? LoopMode.Armed : LoopMode.Off);
		_cycles = 0;
		_chests.ResetSession();
		_corrosion.ResetSession();
		_stash.ResetSession();
		if (on)
		{
			BeginCycleWork();
		}
		else
		{
			_phase = Phase.Idle;
			_nextStatusWrite = 0f;
		}
		string extra = (string.IsNullOrEmpty(reason) ? "" : (" (" + reason + ")"));
		AutoSynthPlugin.Logger.LogInfo("Chế độ tự động: " + (on ? "BẬT" : "TẮT") + extra);
	}

	private void WatchActivity()
	{
		if (!AutoSynthPlugin.PauseOnActivity)
		{
			if (_paused)
			{
				ResumeFromPause("đã tắt tạm dừng khi di chuột");
			}
		}
		else if (!LoopRunning)
		{
			ClearPause();
		}
		else if (MouseBusy())
		{
			_resumeAt = Time.unscaledTime + AutoSynthPlugin.ActivityIdleSeconds;
			if (!_paused)
			{
				_paused = true;
				_nextStatusWrite = 0f;
				AutoSynthPlugin.Logger.LogInfo("Tạm dừng vòng lặp (phát hiện thao tác chuột)");
			}
		}
		else if (_paused && Time.unscaledTime >= _resumeAt)
		{
			ResumeFromPause("hết thao tác chuột");
		}
	}

	private void ResumeFromPause(string reason)
	{
		ClearPause();
		if (LoopRunning)
		{
			BeginCycleWork();
		}
		AutoSynthPlugin.Logger.LogInfo("Tiếp tục vòng lặp (" + reason + ")");
	}

	private void ClearPause()
	{
		_paused = false;
		_resumeAt = 0f;
		_nextStatusWrite = 0f;
	}

	private bool MouseBusy()
	{
		if (!Application.isFocused)
		{
			_haveMouse = false;
			return false;
		}
		if (!_legacyInputBroken)
		{
			try
			{
				Vector3 mousePosition = Input.mousePosition;
				bool moved = _haveMouse && (mousePosition - _lastMouse).sqrMagnitude > 4f;
				_lastMouse = mousePosition;
				_haveMouse = true;
				return moved || Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
			}
			catch
			{
				_legacyInputBroken = true;
			}
		}
		Mouse current = Mouse.current;
		if (current == null)
		{
			return false;
		}
		return current.delta.ReadValue().sqrMagnitude > 4f || current.leftButton.isPressed || current.rightButton.isPressed || current.middleButton.isPressed;
	}

	private void BeginCycleWork()
	{
		_mainRecipeSelected = false;
		_mainRecipeAttempts = 0;
		_recipeSelected = false;
		_recipeAttempts = 0;
		_typeSelected = false;
		_nextTick = 0f;
		_nextOpenAttempt = 0f;
		_loggedCubeOpenFailed = false;
		_cubePanelClicks = 0;
		_synthRepeats = 0;
		_lastFillFull = false;
		_nextStatusWrite = 0f;
		MainMenuAccess.Reset();
		_steps = EnabledSteps();
		_stepIndex = 0;
		if (_steps.Length == 0)
		{
			AutoSynthPlugin.Logger.LogWarning("Bỏ qua chu kỳ: chưa bật tính năng tự động nào");
			_phase = Phase.Idle;
			if (_mode == LoopMode.OneShot)
			{
				_mode = LoopMode.Off;
				AutoSynthPlugin.Logger.LogInfo("Hoàn tất 1 vòng — tự động TẮT");
				_nextTick = 0f;
			}
			else if (_mode == LoopMode.Armed)
			{
				_nextTick = Time.unscaledTime + AutoSynthPlugin.AfterClearDelay;
			}
			else
			{
				_nextTick = 0f;
			}
		}
		else
		{
			if (Array.IndexOf(_steps, CycleStep.Synthesis) < 0)
			{
				_cycles++;
			}
			StartStep(_steps[0], loud: true);
		}
	}

	private string StepList()
	{
		if (_steps.Length != 0)
		{
			return string.Join(" -> ", Array.ConvertAll(_steps, StepNameVi));
		}
		return "chưa bật tính năng nào";
	}

	private static string StepNameVi(CycleStep s)
	{
		return s switch
		{
			CycleStep.Chest => "Mở rương",
			CycleStep.Corrosion => "Ăn Mòn",
			CycleStep.Synthesis => "Tổng hợp Trang bị",
			CycleStep.Stash => "Phân loại & Cất Kho",
			_ => s.ToString(),
		};
	}

	private static CycleStep[] EnabledSteps()
	{
		List<CycleStep> list = new List<CycleStep>(4);
		if (AutoSynthPlugin.AutoOpenChest)
		{
			list.Add(CycleStep.Chest);
		}
		if (AutoSynthPlugin.AutoCorrosion)
		{
			list.Add(CycleStep.Corrosion);
		}
		if (AutoSynthPlugin.EnableSynthesis)
		{
			list.Add(CycleStep.Synthesis);
		}
		if (AutoSynthPlugin.AutoOrganizeStash)
		{
			list.Add(CycleStep.Stash);
		}
		return list.ToArray();
	}

	private void StartStep(CycleStep step, bool loud)
	{
		switch (step)
		{
		case CycleStep.Chest:
			StartChestPhase(loud);
			break;
		case CycleStep.Corrosion:
			StartCorrosionPhase(loud);
			break;
		case CycleStep.Synthesis:
			StartSynthesisPhase();
			break;
		case CycleStep.Stash:
			StartStashPhase(loud);
			break;
		}
	}

	private void AdvanceAfterStep(bool loud, string detailIfEnd)
	{
		_stepIndex++;
		if (_stepIndex >= _steps.Length)
		{
			EndCycleAndScheduleNext(loud, detailIfEnd);
		}
		else
		{
			StartStep(_steps[_stepIndex], loud);
		}
	}

	private void StartSynthesisPhase()
	{
		BeginSynthesisTypePass(0f);
	}

	private void BeginSynthesisTypePass(float delay)
	{
		_mainRecipeSelected = false;
		_mainRecipeAttempts = 0;
		_typeSelected = false;
		_recipeSelected = false;
		_recipeAttempts = 0;
		_synthRepeats = 0;
		_lastFillFull = false;
		_phase = Phase.Fill;
		_nextTick = ((delay <= 0f) ? 0f : (Time.unscaledTime + delay));
	}

	private void StartChestPhase(bool loud)
	{
		_chests.BeginPhase();
		_phase = Phase.Chest;
		_nextTick = Time.unscaledTime + AutoSynthPlugin.AfterFillDelay;
		if (loud)
		{
			AutoSynthPlugin.Logger.LogInfo($"Vòng {_cycles}: bắt đầu Mở rương");
		}
	}

	private void StartCorrosionPhase(bool loud)
	{
		_corrosion.BeginPhase();
		_phase = Phase.Corrosion;
		_nextTick = Time.unscaledTime + AutoSynthPlugin.AfterFillDelay;
		if (loud)
		{
			AutoSynthPlugin.Logger.LogInfo($"Vòng {_cycles}: bắt đầu Ăn Mòn (Đá Trang trí<={AutoSynthPlugin.CorrosionMaxGradeDecoration}, Chạm khắc<={AutoSynthPlugin.CorrosionMaxGradeEngraving}, Chế tạo<={AutoSynthPlugin.CorrosionMaxGradeCrafting}, Trang bị<={AutoSynthPlugin.CorrosionMaxGradeGear})");
		}
	}

	private void StartStashPhase(bool loud)
	{
		_stash.BeginPhase();
		_phase = Phase.Stash;
		_nextTick = Time.unscaledTime + 0.35f;
		if (loud)
		{
			AutoSynthPlugin.Logger.LogInfo($"Vòng {_cycles}: bắt đầu Phân loại & Cất vật phẩm vào Kho đồ / Kho Nguyên Liệu");
		}
	}

	private void EndCycleAndScheduleNext(bool loud, string detail)
	{
		if (loud || !string.IsNullOrEmpty(detail))
		{
			string extra = (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")"));
			AutoSynthPlugin.Logger.LogInfo($"Vòng {_cycles} hoàn tất{extra}");
		}
		if (_mode == LoopMode.OneShot)
		{
			_mode = LoopMode.Off;
			_phase = Phase.Idle;
			AutoSynthPlugin.Logger.LogInfo("Đã chạy xong 1 vòng — tự động TẮT (nhấn F7 nếu muốn chạy thêm)");
			_nextTick = 0f;
		}
		else
		{
			_phase = Phase.Idle;
			_nextTick = Time.unscaledTime + AutoSynthPlugin.AfterClearDelay;
		}
	}

	private bool EnsureSynthesisMainRecipe(UI_Cube cube, bool loud)
	{
		if (GameInterop.IsSynthesisRecipeActive(cube))
		{
			GameInterop.CloseComboBox(cube.m_mainRecipeToggleBtn, "danh sách công thức Cube (đóng)");
			return true;
		}
		_mainRecipeAttempts++;
		if (_mainRecipeAttempts == 1)
		{
			GameInterop.OpenComboBox(cube.m_mainRecipeToggleBtn, "danh sách công thức Cube (mở)");
			return false;
		}
		if (GameInterop.TrySelectMainRecipe(ERecipeType.SYNTHESIS, out var detail))
		{
			GameInterop.CloseComboBox(cube.m_mainRecipeToggleBtn, "danh sách công thức Cube (đóng)");
			AutoSynthPlugin.Logger.LogInfo("[Tổng hợp] Đã chuyển Cube về công thức Tổng hợp");
			return true;
		}
		if (_mainRecipeAttempts >= 8)
		{
			GameInterop.CloseComboBox(cube.m_mainRecipeToggleBtn, "danh sách công thức Cube (đóng)");
			AutoSynthPlugin.Logger.LogWarning("[Tổng hợp] Không chuyển sang công thức Tổng hợp được (" + detail + ") — tạm bỏ qua lượt này");
			return false;
		}
		GameInterop.OpenComboBox(cube.m_mainRecipeToggleBtn, "danh sách công thức Cube (mở)");
		return false;
	}

	private void Tick()
	{
		try
		{
			if (_phase == Phase.Idle)
			{
				BeginCycleWork();
				return;
			}
			if (_phase == Phase.Chest)
			{
				bool loudChest = _cycles < 2 || _cycles % 20 == 0;
				if (_chests.Tick(loudChest, out var nextDelay) == ChestOpenRunner.TickResult.Done)
				{
					_nextStatusWrite = 0f;
					AdvanceAfterStep(loudChest || _chests.LastOpens > 0, $"đã mở {_chests.LastOpens} rương");
				}
				else
				{
					_nextTick = Time.unscaledTime + nextDelay;
				}
				return;
			}
			if (_phase == Phase.Stash)
			{
				bool loudStash = _cycles < 2 || _cycles % 20 == 0;
				if (_stash.Tick(loudStash, out var nextDelayStash) == StashOrganizerRunner.TickResult.Done)
				{
					_nextStatusWrite = 0f;
					AdvanceAfterStep(loudStash || _stash.LastMoved > 0, $"cất kho {_stash.LastMoved} món");
				}
				else
				{
					_nextTick = Time.unscaledTime + nextDelayStash;
				}
				return;
			}
			UI_Cube uI_Cube = FindCube();
			if (!CubeOpen(uI_Cube))
			{
				TryOpenCube();
				return;
			}
			bool loudCube = _cycles < 2 || _cycles % 20 == 0;
			if (_phase == Phase.Corrosion)
			{
				if (_corrosion.Tick(uI_Cube, loudCube, out var nextDelay4) == CorrosionRunner.TickResult.Done)
				{
					_nextStatusWrite = 0f;
					AdvanceAfterStep(loudCube || _corrosion.LastCorroded > 0, $"ăn mòn {_corrosion.LastCorroded} vật phẩm");
				}
				else
				{
					_nextTick = Time.unscaledTime + nextDelay4;
				}
				return;
			}
			switch (_phase)
			{
			case Phase.Fill:
				if (!GameInterop.IsSynthesisRecipeActive(uI_Cube))
				{
					_mainRecipeSelected = false;
					_typeSelected = false;
					_recipeSelected = false;
				}
				if (!_mainRecipeSelected)
				{
					_mainRecipeSelected = EnsureSynthesisMainRecipe(uI_Cube, loudCube);
					if (!_mainRecipeSelected)
					{
						if (_mainRecipeAttempts >= 8)
						{
							AdvanceToNextSynthesisType(loudCube);
							break;
						}
						_nextTick = Time.unscaledTime + AutoSynthPlugin.AfterFillDelay;
						break;
					}
				}
				if (!_typeSelected)
				{
					_currentType = 0; // Chỉ tổng hợp Trang bị (Gear)
					TypeSelectResult typeSelectResult = SelectSynthesisType(uI_Cube, _currentType, loudCube);
					if (typeSelectResult == TypeSelectResult.Unavailable)
					{
						AdvanceToNextSynthesisType(loudCube);
						break;
					}
					_typeSelected = typeSelectResult == TypeSelectResult.Selected;
					_nextTick = Time.unscaledTime + AutoSynthPlugin.AfterFillDelay;
					break;
				}
				if (!_recipeSelected)
				{
					_recipeAttempts++;
					_recipeSelected = SelectRecipe(_recipeAttempts <= 3);
					if (_recipeSelected || _recipeAttempts < 6)
					{
						_nextTick = Time.unscaledTime + AutoSynthPlugin.AfterFillDelay;
						break;
					}
					if (_recipeAttempts == 6)
					{
						AutoSynthPlugin.Logger.LogInfo("[Tổng hợp] Tiếp tục với mức cấp Tổng hợp đang chọn");
					}
				}
				if (!GameInterop.IsSynthesisRecipeActive(uI_Cube))
				{
					_mainRecipeSelected = false;
					_typeSelected = false;
					_recipeSelected = false;
					_nextTick = Time.unscaledTime + AutoSynthPlugin.AfterFillDelay;
					break;
				}
				GameInterop.ClickSynthesisAutoFill(uI_Cube, "Tự Động Điền (Trang bị)", loudCube);
				_phase = Phase.Synth;
				_nextTick = Time.unscaledTime + AutoSynthPlugin.AfterFillDelay;
				break;
			case Phase.Synth:
			{
				if (!GameInterop.IsSynthesisRecipeActive(uI_Cube))
				{
					AutoSynthPlugin.Logger.LogWarning($"[Tổng hợp] Cube đang ở mục {GameInterop.CurrentCubeRecipeType(uI_Cube)} thay vì Tổng hợp — hủy kích hoạt và chuyển lại");
					_lastFillFull = false;
					_phase = Phase.Clear;
					break;
				}
				if (!SlotsWithinGradeLimit(uI_Cube, out var offender, out var itemCount, out var maxGrade, out var slotCount))
				{
					AutoSynthPlugin.Logger.LogWarning($"[Tổng hợp] Vượt giới hạn phẩm cấp ({offender}) — bỏ qua lượt tổng hợp trang bị này");
					_lastFillFull = false;
					_phase = Phase.Clear;
					break;
				}
				if (itemCount == 0)
				{
					if (loudCube)
					{
						AutoSynthPlugin.Logger.LogInfo("[Tổng hợp] Chưa đủ 9 Trang bị cùng cấp để tổng hợp");
					}
					_lastFillFull = false;
					_phase = Phase.Clear;
					break;
				}
				_lastFillFull = itemCount >= slotCount;
				GameInterop.Click(uI_Cube.toggleButton_Trigger, "Kích Hoạt Tổng hợp Trang bị", loud: false);
				_lastSynthCount = itemCount;
				_lastSynthGrade = maxGrade;
				_nextStatusWrite = 0f;
				AutoSynthPlugin.Logger.LogInfo($"[Tổng hợp] Đã ghép Trang bị: {itemCount}/{slotCount} ô, phẩm cấp {GradeName(maxGrade)}");
				_phase = Phase.Clear;
				_nextTick = Time.unscaledTime + AutoSynthPlugin.AfterSynthDelay;
				break;
			}
			case Phase.Clear:
				ClickTrash(uI_Cube.m_trashToggleBtn, loudCube);
				if (_lastFillFull && AutoSynthPlugin.RepeatFullSynth && _synthRepeats < AutoSynthPlugin.MaxSynthRepeatsPerCycle)
				{
					_synthRepeats++;
					_lastFillFull = false;
					AutoSynthPlugin.Logger.LogInfo($"[Tổng hợp] Cube đầy 9 ô — tiếp tục ghép Trang bị lần {_synthRepeats}/{AutoSynthPlugin.MaxSynthRepeatsPerCycle}");
					_phase = Phase.Fill;
					_nextTick = Time.unscaledTime + AutoSynthPlugin.AfterFillDelay;
					break;
				}
				_lastFillFull = false;
				AdvanceToNextSynthesisType(loudCube);
				break;
			}
		}
		catch (Exception ex)
		{
			AutoSynthPlugin.Logger.LogError("Lỗi vòng lặp tự động: " + ex);
		}
	}

	private void EnsureGradeMap()
	{
		if (_gradeByItemKey != null)
		{
			return;
		}
		Il2CppSystem.Collections.Generic.List<ItemInfoData> list = null;
		try
		{
			list = GameInterop.ItemInfoList();
		}
		catch (Exception ex)
		{
			AutoSynthPlugin.Logger.LogWarning("Không đọc được bảng dữ liệu vật phẩm: " + ex.Message);
		}
		if (list == null || list.Count == 0)
		{
			return;
		}
		_gradeByItemKey = new Dictionary<int, int>();
		_isGearByItemKey = new Dictionary<int, bool>();
		for (int i = 0; i < list.Count; i++)
		{
			ItemInfoData itemInfoData = list[i];
			if (itemInfoData != null)
			{
				_gradeByItemKey[itemInfoData.ItemKey] = (int)itemInfoData.GRADE;
				_isGearByItemKey[itemInfoData.ItemKey] = itemInfoData.ITEMTYPE == EItemType.GEAR && itemInfoData.ItemSynthesisType == EItemSynthesisType.Gear;
			}
		}
		AutoSynthPlugin.Logger.LogInfo($"Đã nạp bảng phẩm cấp cho {_gradeByItemKey.Count} vật phẩm");
	}

	private void AdvanceToNextSynthesisType(bool loud)
	{
		_cycles++;
		AdvanceAfterStep(loud, null);
	}

	private TypeSelectResult SelectSynthesisType(UI_Cube cube, int type, bool loud)
	{
		try
		{
			string targetCategory = ((type == 0) ? "Gear" : ((EItemSynthesisType)type).ToString());
			string curCategory = GameInterop.CurrentAutoFillCategoryName(cube);
			AutoFillCategoryComboBoxButton combo = ((cube != null) ? cube._autoFillCategoryComboBoxButton : null);
			if (combo == null)
			{
				Il2CppArrayBase<MainRecipeComboBoxButton> mainCombos = UnityEngine.Object.FindObjectsOfType<MainRecipeComboBoxButton>(includeInactive: true);
				foreach (MainRecipeComboBoxButton mc in mainCombos)
				{
					if (mc != null && mc.m_synthesisItemTypeComboBoxButton != null)
					{
						combo = mc.m_synthesisItemTypeComboBoxButton;
						break;
					}
				}
			}
			if (string.Equals(curCategory, targetCategory, StringComparison.OrdinalIgnoreCase))
			{
				if (combo != null)
				{
					GameInterop.CloseComboBox(combo, "danh sách loại Tự Động Điền (đóng)");
				}
				return TypeSelectResult.Selected;
			}
			if (combo == null)
			{
				return TypeSelectResult.Pending;
			}
			if (combo.m_comboBoxObject != null && !combo.m_comboBoxObject.activeInHierarchy)
			{
				GameInterop.Click(combo, "mở chọn loại Tự Động Điền", loud: false);
				GameInterop.OpenComboBox(combo, "danh sách loại Tự Động Điền (mở)");
			}
			Il2CppSystem.Collections.Generic.List<AutoFillCategoryChangerButton> buttons = combo.m_buttons;
			if (buttons == null || buttons.Count == 0)
			{
				return TypeSelectResult.Pending;
			}
			for (int i = 0; i < buttons.Count; i++)
			{
				AutoFillCategoryChangerButton changerBtn = buttons[i];
				if (changerBtn == null || !GameInterop.IsAutoFillCategory(changerBtn, targetCategory))
				{
					continue;
				}
				if (changerBtn.m_selectObject != null && changerBtn.m_selectObject.activeSelf && string.IsNullOrEmpty(curCategory))
				{
					GameInterop.CloseComboBox(combo, "danh sách loại Tự Động Điền (đóng)");
					return TypeSelectResult.Selected;
				}
				Button button = changerBtn.m_button;
				if (button != null && button.onClick != null)
				{
					button.onClick.Invoke();
					GameInterop.CloseComboBox(combo, "danh sách loại Tự Động Điền (đóng)");
					if (loud)
					{
						AutoSynthPlugin.Logger.LogInfo("[Tổng hợp] Đã chọn loại vật phẩm: Trang bị");
					}
					return TypeSelectResult.Selected;
				}
				return TypeSelectResult.Pending;
			}
			return TypeSelectResult.Unavailable;
		}
		catch (Exception ex)
		{
			AutoSynthPlugin.Logger.LogError("[Tổng hợp] Lỗi chọn loại Trang bị: " + ex);
			return TypeSelectResult.Unavailable;
		}
	}

	private bool SelectRecipe(bool loud)
	{
		try
		{
			UI_Cube uI_Cube = FindCube();
			if (!GameInterop.IsSynthesisRecipeActive(uI_Cube))
			{
				return false;
			}
			SubRecipeComboBoxButton subRecipeComboBoxButton = null;
			Il2CppArrayBase<MainRecipeComboBoxButton> mainCombos = UnityEngine.Object.FindObjectsOfType<MainRecipeComboBoxButton>(includeInactive: true);
			foreach (MainRecipeComboBoxButton item2 in mainCombos)
			{
				SubRecipeComboBoxButton sub = ((item2 != null) ? item2.m_subRecipeComboBoxButton : null);
				if (sub != null && !sub.m_isDungeonDifficultyBox && sub.gameObject.activeInHierarchy)
				{
					subRecipeComboBoxButton = sub;
					break;
				}
			}
			if (subRecipeComboBoxButton == null)
			{
				Il2CppArrayBase<SubRecipeComboBoxButton> subCombos = UnityEngine.Object.FindObjectsOfType<SubRecipeComboBoxButton>(includeInactive: true);
				foreach (SubRecipeComboBoxButton item in subCombos)
				{
					if (item != null && !item.m_isDungeonDifficultyBox && item.gameObject.activeInHierarchy)
					{
						subRecipeComboBoxButton = item;
						break;
					}
				}
			}
			if (subRecipeComboBoxButton == null)
			{
				return false;
			}
			Il2CppSystem.Collections.Generic.List<SubRecipeSlotButton> subRecipeSlotButton = subRecipeComboBoxButton.m_subRecipeSlotButton;
			bool populated = false;
			if (subRecipeSlotButton != null && subRecipeSlotButton.Count > 0)
			{
				string firstText = null;
				for (int i = 0; i < subRecipeSlotButton.Count; i++)
				{
					SubRecipeSlotButton slotBtn = subRecipeSlotButton[i];
					if (slotBtn == null || !slotBtn.gameObject.activeSelf)
					{
						continue;
					}
					ERecipeType slotRecipe = GameInterop.SubRecipeSlotType(slotBtn);
					if (slotRecipe != ERecipeType.SYNTHESIS)
					{
						continue;
					}
					if (slotBtn.m_isSelected)
					{
						populated = true;
						break;
					}
					string txt = ((slotBtn.m_text != null) ? slotBtn.m_text.text : null);
					if (firstText == null)
					{
						firstText = txt;
					}
					else if (txt != firstText)
					{
						populated = true;
						break;
					}
				}
			}
			if (!populated)
			{
				GameObject comboBoxObject = subRecipeComboBoxButton.m_comboBoxObject;
				bool isOpen = comboBoxObject != null && comboBoxObject.activeInHierarchy;
				if (!isOpen)
				{
					GameInterop.Click(subRecipeComboBoxButton, "mở danh sách cấp Tổng hợp", loud);
				}
				else
				{
					GameInterop.CloseComboBox(subRecipeComboBoxButton, "làm mới danh sách cấp Tổng hợp (đóng)");
				}
				return false;
			}
			RecipeSlotButton bestBtn = null;
			string bestLabel = null;
			int bestLo = -1;
			int bestHi = -1;
			int bestIdx = -1;
			int desiredLevel = AutoSynthPlugin.DesiredLevel;
			for (int k = 0; k < subRecipeSlotButton.Count; k++)
			{
				SubRecipeSlotButton candidate = subRecipeSlotButton[k];
				if (candidate == null || !candidate.gameObject.activeSelf || candidate.m_isLocked)
				{
					continue;
				}
				if (GameInterop.SubRecipeSlotType(candidate) != ERecipeType.SYNTHESIS)
				{
					continue;
				}
				string label = ((candidate.m_text != null) ? candidate.m_text.text : $"#{k}");
				int lo = -1;
				int hi = -1;
				MatchCollection matches = Regex.Matches(label, "\\d+");
				if (matches.Count >= 1)
				{
					lo = int.Parse(matches[0].Value);
				}
				if (matches.Count >= 2)
				{
					hi = int.Parse(matches[1].Value);
				}
				if (BetterRecipe(desiredLevel, lo, hi, k, bestLo, bestHi, bestIdx, bestBtn == null))
				{
					bestBtn = candidate;
					bestLabel = label;
					bestLo = lo;
					bestHi = hi;
					bestIdx = k;
				}
			}
			if (bestBtn == null)
			{
				CloseDropdown(subRecipeComboBoxButton);
				return true;
			}
			if (bestBtn.m_isSelected)
			{
				CloseDropdown(subRecipeComboBoxButton);
				return true;
			}
			Button clickButton = bestBtn.m_clickButton;
			if (clickButton != null && clickButton.onClick != null)
			{
				clickButton.onClick.Invoke();
				AutoSynthPlugin.Logger.LogInfo($"[Tổng hợp] Đã chọn mức cấp Tổng hợp '{bestLabel}'");
				CloseDropdown(subRecipeComboBoxButton);
				return true;
			}
			return false;
		}
		catch (Exception ex)
		{
			AutoSynthPlugin.Logger.LogError("[Tổng hợp] Lỗi chọn mức cấp: " + ex);
			return false;
		}
	}

	private static bool BetterRecipe(int desired, int lo, int hi, int idx, int bestLo, int bestHi, int bestIdx, bool noBestYet)
	{
		if (noBestYet)
		{
			return true;
		}
		if (desired <= 0)
		{
			if (lo <= bestLo && (lo != bestLo || hi <= bestHi))
			{
				if (lo == bestLo && hi == bestHi)
				{
					return idx > bestIdx;
				}
				return false;
			}
			return true;
		}
		bool exact = lo == desired;
		bool bestExact = bestLo == desired;
		if (exact != bestExact)
		{
			return exact;
		}
		if (exact)
		{
			if (hi < 0 || (bestHi >= 0 && hi >= bestHi))
			{
				if (hi == bestHi)
				{
					return idx > bestIdx;
				}
				return false;
			}
			return true;
		}
		bool under = lo >= 0 && lo <= desired;
		bool bestUnder = bestLo >= 0 && bestLo <= desired;
		if (under != bestUnder)
		{
			return under;
		}
		if (under)
		{
			if (lo <= bestLo && (lo != bestLo || hi <= bestHi))
			{
				if (lo == bestLo && hi == bestHi)
				{
					return idx > bestIdx;
				}
				return false;
			}
			return true;
		}
		if (lo >= bestLo && (lo != bestLo || hi >= bestHi))
		{
			if (lo == bestLo && hi == bestHi)
			{
				return idx < bestIdx;
			}
			return false;
		}
		return true;
	}

	private static void CloseDropdown(SubRecipeComboBoxButton combo)
	{
		try
		{
			GameObject obj = ((combo != null) ? combo.m_comboBoxObject : null);
			if (obj != null && obj.activeInHierarchy)
			{
				GameInterop.Click(combo, "đóng danh sách cấp Tổng hợp", loud: false);
			}
		}
		catch
		{
		}
	}

	private static string GradeName(int grade)
	{
		if (grade >= 0 && grade < GradeNamesVi.Length)
		{
			return $"{GradeNamesVi[grade]} ({grade})";
		}
		return $"?({grade})";
	}

	private bool SlotsWithinGradeLimit(UI_Cube cube, out string offender, out int itemCount, out int maxGrade, out int slotCount)
	{
		offender = null;
		itemCount = 0;
		maxGrade = -1;
		slotCount = 0;
		CubeSlotSetter cubeSlotSetter = cube.m_cubeSlotSetter;
		Il2CppSystem.Collections.Generic.List<CubeInventorySlot> list = ((cubeSlotSetter != null) ? cubeSlotSetter.m_cubeInventorySlots : null);
		if (list == null)
		{
			return true;
		}
		slotCount = list.Count;
		int limit = AutoSynthPlugin.MaxGradeEquipment;
		EnsureGradeMap();
		for (int i = 0; i < list.Count; i++)
		{
			CubeInventorySlot cubeInventorySlot = list[i];
			CubeInData cubeInData = ((cubeInventorySlot != null) ? cubeInventorySlot._cubeData : null);
			if (cubeInData == null)
			{
				continue;
			}
			int itemKey = GetItemKey(cubeInData);
			if (itemKey > 0)
			{
				if (_gradeByItemKey == null || !_gradeByItemKey.TryGetValue(itemKey, out var value))
				{
					offender = $"ô {i}: itemKey {itemKey} chưa rõ phẩm cấp";
					return false;
				}
				if (_isGearByItemKey != null && _isGearByItemKey.TryGetValue(itemKey, out var isGear) && !isGear)
				{
					offender = $"ô {i}: itemKey {itemKey} không phải Trang bị";
					return false;
				}
				if (value > limit)
				{
					offender = $"ô {i}: phẩm cấp {GradeName(value)} > giới hạn {GradeName(limit)}";
					return false;
				}
				itemCount++;
				if (value > maxGrade)
				{
					maxGrade = value;
				}
			}
		}
		return true;
	}

	private static int GetItemKey(CubeInData data)
	{
		try
		{
			return GameInterop.CubeItemKey(data);
		}
		catch
		{
			return 0;
		}
	}

	private UI_Cube FindCube()
	{
		if (_cube == null)
		{
			_cube = UnityEngine.Object.FindObjectOfType<UI_Cube>(includeInactive: true);
		}
		return _cube;
	}

	private static bool CubeOpen(UI_Cube cube)
	{
		return cube != null && cube.gameObject.activeInHierarchy;
	}

	private ToggleButton CubeMenuButton()
	{
		return GameInterop.FindMenuToggle("Cube");
	}

	private void TryOpenCube()
	{
		if (!AutoSynthPlugin.AutoOpenCube || Time.unscaledTime < _nextOpenAttempt)
		{
			return;
		}
		MainMenuAccess.PanelResult panelResult = MainMenuAccess.TryOpenContentPanel("Cube", "Mở bảng Cube", loud: true, out var nextDelay, out var spentAttempt);
		_nextOpenAttempt = Time.unscaledTime + nextDelay;
		if (panelResult == MainMenuAccess.PanelResult.Failed && !_loggedCubeOpenFailed)
		{
			_loggedCubeOpenFailed = true;
			AutoSynthPlugin.Logger.LogWarning("Không tự mở được menu chính cho Cube — hãy mở bảng Cube thủ công");
			return;
		}
		if (panelResult == MainMenuAccess.PanelResult.Clicked || spentAttempt)
		{
			_cubePanelClicks++;
		}
		if (_cubePanelClicks >= 3 && !CubeOpen(FindCube()) && !_loggedCubeOpenFailed)
		{
			_loggedCubeOpenFailed = true;
			_nextOpenAttempt = Time.unscaledTime + AutoSynthPlugin.AfterClearDelay;
			AutoSynthPlugin.Logger.LogWarning("Bảng Cube chưa mở sau 3 lần bấm — tạm chờ tới chu kỳ tiếp theo");
		}
	}

	private static void ClickTrash(CubeSlotResetButton trash, bool loud)
	{
		if (trash == null || !trash.gameObject.activeInHierarchy)
		{
			return;
		}
		Button button = trash.m_button;
		if (button != null && button.onClick != null)
		{
			button.onClick.Invoke();
			if (loud)
			{
				AutoSynthPlugin.Logger.LogInfo("Đã dọn ô Cube");
			}
		}
	}

	private void DumpState()
	{
		try
		{
			UI_Cube uI_Cube = FindCube();
			AutoSynthPlugin.Logger.LogInfo($"[Trạng thái] cubeOpen={uI_Cube != null && uI_Cube.gameObject.activeInHierarchy}, cubeBtn={Describe(CubeMenuButton())}");
			_chests.Dump();
			_corrosion.Dump();
			_stash.Dump();
		}
		catch (Exception ex)
		{
			AutoSynthPlugin.Logger.LogError("Lỗi kiểm tra trạng thái: " + ex);
		}
	}

	private static string Describe(ToggleButton b)
	{
		if (b != null)
		{
			return $"[active={b.gameObject.activeInHierarchy} on={GameInterop.IsOn(b)}]";
		}
		return "null";
	}

	private bool KeyDown(KeyCode key)
	{
		if (!_legacyInputBroken)
		{
			try
			{
				return Input.GetKeyDown(key);
			}
			catch
			{
				_legacyInputBroken = true;
			}
		}
		Keyboard current = Keyboard.current;
		if (current == null)
		{
			return false;
		}
		return key switch
		{
			KeyCode.F7 => current.f7Key.wasPressedThisFrame,
			KeyCode.F8 => current.f8Key.wasPressedThisFrame,
			KeyCode.F9 => current.f9Key.wasPressedThisFrame,
			KeyCode.F10 => current.f10Key.wasPressedThisFrame,
			_ => false,
		};
	}
}

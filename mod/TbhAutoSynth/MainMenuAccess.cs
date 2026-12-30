using System;
using BepInEx.Core.Logging.Interpolation;
using BepInEx.Logging;
using TS;
using TaskbarHero;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TbhAutoSynth;

internal static class MainMenuAccess
{
	internal enum Status
	{
		Open,
		Waiting,
		Failed
	}

	internal readonly struct Outcome
	{
		public readonly Status Status;

		public readonly float NextDelay;

		public readonly bool SpentAttempt;

		public Outcome(Status status, float nextDelay, bool spentAttempt)
		{
			Status = status;
			NextDelay = nextDelay;
			SpentAttempt = spentAttempt;
		}
	}

	internal enum PanelResult
	{
		Clicked,
		Waiting,
		Failed
	}

	private const int MaxClicks = 3;

	private const int MaxFailedClicks = 3;

	private const float SettleSeconds = 1.5f;

	private const float RetrySeconds = 10f;

	private const float HudPollSeconds = 0.5f;

	private const float StuckOnSeconds = 8f;

	private const float HudWaitDeadlineSeconds = 60f;

	private static int _clicks;

	private static int _failedClicks;

	private static float _awaitUntil;

	private static float _nextRetryAt;

	private static float _stuckOnSince = -1f;

	private static float _hudWaitStarted = -1f;

	private static bool _loggedWaitingHud;

	private static bool _loggedFailed;

	internal static void Reset()
	{
		_clicks = 0;
		_failedClicks = 0;
		_awaitUntil = 0f;
		_nextRetryAt = 0f;
		_stuckOnSince = -1f;
		_hudWaitStarted = -1f;
		_loggedWaitingHud = false;
		_loggedFailed = false;
	}

	internal static bool IsOpen()
	{
		return GameInterop.IsMainMenuOpen();
	}

	internal static ToggleButton FindShowMainButton()
	{
		try
		{
			UI_Stage uI_Stage = UnityEngine.Object.FindObjectOfType<UI_Stage>(includeInactive: true);
			return (uI_Stage != null) ? uI_Stage.button_ShowMain : null;
		}
		catch
		{
			return null;
		}
	}

	internal static PanelResult TryOpenContentPanel(string menuName, string clickLogName, bool loud, out float nextDelay, out bool spentAttempt)
	{
		spentAttempt = false;
		ToggleButton toggleButton = GameInterop.FindMenuToggle(menuName);
		if (toggleButton != null && toggleButton.gameObject.activeInHierarchy)
		{
			return ClickMenuToggle(toggleButton, clickLogName, loud, out nextDelay, out spentAttempt);
		}
		Outcome outcome = Ensure(loud);
		nextDelay = outcome.NextDelay;
		spentAttempt = outcome.SpentAttempt;
		if (outcome.Status == Status.Failed)
		{
			return PanelResult.Failed;
		}
		if (outcome.Status == Status.Open)
		{
			toggleButton = GameInterop.FindMenuToggle(menuName);
			if (toggleButton != null && toggleButton.gameObject.activeInHierarchy)
			{
				return ClickMenuToggle(toggleButton, clickLogName, loud, out nextDelay, out spentAttempt);
			}
			nextDelay = 0.25f;
			return PanelResult.Waiting;
		}
		return PanelResult.Waiting;
	}

	private static PanelResult ClickMenuToggle(ToggleButton btn, string clickLogName, bool loud, out float nextDelay, out bool spentAttempt)
	{
		if (GameInterop.IsOn(btn))
		{
			nextDelay = 1f;
			spentAttempt = false;
			return PanelResult.Waiting;
		}
		GameInterop.Click(btn, clickLogName, loud);
		nextDelay = 10f;
		spentAttempt = true;
		return PanelResult.Clicked;
	}

	internal static Outcome Ensure(bool loud)
	{
		if (IsOpen())
		{
			Reset();
			return new Outcome(Status.Open, 0.25f, spentAttempt: false);
		}
		if (Time.unscaledTime < _awaitUntil)
		{
			return new Outcome(Status.Waiting, Math.Max(0.05f, _awaitUntil - Time.unscaledTime), spentAttempt: false);
		}
		if (_clicks >= 3 || _failedClicks >= 3)
		{
			return Fail(loud, "Show Main click budget spent");
		}
		if (Time.unscaledTime < _nextRetryAt)
		{
			return new Outcome(Status.Waiting, Math.Max(0.05f, _nextRetryAt - Time.unscaledTime), spentAttempt: false);
		}
		ToggleButton button = FindShowMainButton();
		if (button != null && button.gameObject.activeInHierarchy && GameInterop.IsOn(button))
		{
			if (_stuckOnSince < 0f)
			{
				_stuckOnSince = Time.unscaledTime;
			}
			if (Time.unscaledTime - _stuckOnSince >= 8f)
			{
				return Fail(loud, "Show Main is on but content row never appeared");
			}
			_awaitUntil = Time.unscaledTime + 1.5f;
			return new Outcome(Status.Waiting, 1.5f, spentAttempt: false);
		}
		_stuckOnSince = -1f;
		if (!TryGetReadyShowMain(out button))
		{
			if (_hudWaitStarted < 0f)
			{
				_hudWaitStarted = Time.unscaledTime;
			}
			if (Time.unscaledTime - _hudWaitStarted >= 60f)
			{
				return Fail(loud, "UIManager/UI_Hero/Show Main never became ready");
			}
			if (loud && !_loggedWaitingHud)
			{
				_loggedWaitingHud = true;
				AutoSynthPlugin.Logger.LogInfo("auto-open menu: waiting for UIManager/UI_Hero before Show Main");
			}
			_awaitUntil = Time.unscaledTime + 0.5f;
			return new Outcome(Status.Waiting, 0.5f, spentAttempt: false);
		}
		_hudWaitStarted = -1f;
		if (!TryClickShowMain(button))
		{
			_failedClicks++;
			_awaitUntil = Time.unscaledTime + 1.5f;
			_nextRetryAt = Time.unscaledTime + 10f;
			if (_failedClicks >= 3)
			{
				return Fail(loud, "Show Main click failed repeatedly");
			}
			return new Outcome(Status.Waiting, 10f, spentAttempt: true);
		}
		_clicks++;
		_stuckOnSince = -1f;
		_awaitUntil = Time.unscaledTime + 1.5f;
		_nextRetryAt = Time.unscaledTime + 10f;
		if (loud)
		{
			ManualLogSource logger = AutoSynthPlugin.Logger;
			bool isEnabled;
			BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(33, 2, out isEnabled);
			if (isEnabled)
			{
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral("auto-open menu: Show Main click ");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(_clicks);
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral("/");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(3);
			}
			logger.LogInfo(bepInExInfoLogInterpolatedStringHandler);
		}
		return new Outcome(Status.Waiting, 1.5f, spentAttempt: true);
	}

	private static Outcome Fail(bool loud, string reason)
	{
		if (loud && !_loggedFailed)
		{
			_loggedFailed = true;
			ManualLogSource logger = AutoSynthPlugin.Logger;
			bool isEnabled;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(16, 1, out isEnabled);
			if (isEnabled)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("auto-open menu: ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(reason);
			}
			logger.LogWarning(bepInExWarningLogInterpolatedStringHandler);
		}
		return new Outcome(Status.Failed, 10f, spentAttempt: true);
	}

	private static bool TryGetReadyShowMain(out ToggleButton button)
	{
		button = null;
		try
		{
			if (EventSystem.current == null)
			{
				return false;
			}
			UIManager uIManager = UnityEngine.Object.FindObjectOfType<UIManager>(includeInactive: true);
			if (uIManager == null || uIManager.ui_main == null || uIManager.Ui_Hero == null)
			{
				return false;
			}
			UI_Stage uI_Stage = UnityEngine.Object.FindObjectOfType<UI_Stage>(includeInactive: true);
			if (uI_Stage == null)
			{
				return false;
			}
			button = uI_Stage.button_ShowMain;
			return button != null && button.gameObject.activeInHierarchy;
		}
		catch
		{
			button = null;
			return false;
		}
	}

	private static bool TryClickShowMain(ToggleButton btn)
	{
		if (btn == null)
		{
			return false;
		}
		try
		{
			Button button = GameInterop.InnerButton(btn);
			if (button == null || button.onClick == null)
			{
				AutoSynthPlugin.Logger.LogWarning("auto-open menu: Show Main has no inner onClick");
				return false;
			}
			button.onClick.Invoke();
			AutoSynthPlugin.Logger.LogInfo("clicked Show Main (stage HUD) (+inner onClick)");
			return true;
		}
		catch (Exception)
		{
			if (IsOpen())
			{
				AutoSynthPlugin.Logger.LogInfo("clicked Show Main (stage HUD)");
				return true;
			}
			return false;
		}
	}
}

using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Core.Logging.Interpolation;
using BepInEx.Logging;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppSystem.Collections.Generic;
using TMPro;
using TS;
using TaskbarHero;
using TaskbarHero.Data;
using TaskbarHero.Manager;
using TaskbarHero.StatusSystem;
using TaskbarHero.UI;
using TaskbarHero.UI.Rune;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TbhAutoSynth;

internal static class GameInterop
{
	private static bool _obfResolved;

	private static Exception _resolveError;

	private static PropertyInfo _pRecipeType;

	private static PropertyInfo _pInnerButton;

	private static PropertyInfo _pIsOn;

	private static PropertyInfo _pCubeItemData;

	private static PropertyInfo _pItemInfoData;

	private static PropertyInfo _pRecipeSlotType;

	private static PropertyInfo _pInvSlotItem;

	private static PropertyInfo _pInvItemInfo;

	private static MethodInfo _mSlotUniqueId;

	private static PropertyInfo _pCubeSourceType;

	private static PropertyInfo _pCubeUniqueId;

	private static Type _tSlotRef;

	private static MethodInfo _mExecuteSlotAction;

	private static MethodInfo _mBuildSlotContext;

	private static MethodInfo _mDestinationOfAction;

	private static PropertyInfo _pRuneNodeSave;

	private static PropertyInfo _pRuneLevelCost;

	private static PropertyInfo _pRuneSaveLevel;

	private static PropertyInfo[] _pRuneNodeLevelInfos;

	private static MethodInfo _mRuneTooltipBind;

	private static MethodInfo _mSubRecipeOpen;

	private static MethodInfo _mSubRecipeLearned;

	private static MethodInfo[] _mRuneLevelInfo;

	private static MethodInfo[] _mMaterialInfo;

	private static MethodInfo[] _mSubRecipeActions;

	private static PropertyInfo _pMaterialType;

	private static PropertyInfo _pIsMaterialStashSlot;

	private static PropertyInfo _pAutoFillCategory;

	private static PropertyInfo _pCubeCurrentCache;

	private static PropertyInfo _pCacheRecipeInfo;

	private static PropertyInfo _pCacheRecipeType;

	private static PropertyInfo[] _pSubSlotCaches = Array.Empty<PropertyInfo>();

	private static Type _dbType;

	private static PropertyInfo _pStageInfoData;

	private static Type _saveHolderType;

	private static Type _stageCacheType;

	private static PropertyInfo _pPlayerSave;

	private static PropertyInfo _pNodeStageCache;

	private static PropertyInfo _pCacheStageInfo;

	private static PropertyInfo[] _playerSaveCandidates = Array.Empty<PropertyInfo>();

	private static MethodInfo _mItemCount;

	private static Type _boxInvType;

	private static PropertyInfo _pBoxInvSingleton;

	private static PropertyInfo _pAccountStatus;

	private static MethodInfo[] _mBoxCount;

	private static MethodInfo _mBoxCountLearned;

	private static MethodInfo _mAccountStatusValue;

	private static bool _runeMenuFallbackLogged;

	private static MethodInfo _mRuneLevelInfoLearned;

	private static object _dbInstance;

	private static UI_Hero _uiHero;

	private static readonly System.Collections.Generic.Dictionary<long, int> _runeCostCache = new System.Collections.Generic.Dictionary<long, int>();

	private static readonly System.Collections.Generic.Dictionary<int, bool> _offeringMaterialCache = new System.Collections.Generic.Dictionary<int, bool>();

	private static readonly System.Collections.Generic.Dictionary<int, EMaterialType> _materialTypeCache = new System.Collections.Generic.Dictionary<int, EMaterialType>();

	private static readonly System.Collections.Generic.Dictionary<int, bool> _materialStashSlotCache = new System.Collections.Generic.Dictionary<int, bool>();

	private const BindingFlags DeclInstance = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

	private static readonly (EBoxType box, EContentType content)[] BoxCountProbes = new(EBoxType, EContentType)[6]
	{
		(EBoxType.NORMAL, EContentType.NONE),
		(EBoxType.BOSS, EContentType.NONE),
		(EBoxType.ACTBOSS, EContentType.NONE),
		(EBoxType.NORMAL, EContentType.PLAGUE),
		(EBoxType.BOSS, EContentType.PLAGUE),
		(EBoxType.ACTBOSS, EContentType.PLAGUE)
	};

	private static object _saveHolderInstance;

	private static CommonSaveData _commonSave;

	private static LocalInventoryManager _inventory;

	internal static bool CanReadInventoryItems
	{
		get
		{
			Resolve();
			if (_pInvSlotItem != null)
			{
				return _pInvItemInfo != null;
			}
			return false;
		}
	}

	internal static bool CanIdentifyOfferingMaterials
	{
		get
		{
			Resolve();
			if (_mMaterialInfo != null && _mMaterialInfo.Length != 0)
			{
				return _pMaterialType != null;
			}
			return false;
		}
	}

	internal static bool CanMoveItemsToCube
	{
		get
		{
			Resolve();
			if (_mExecuteSlotAction != null)
			{
				return _tSlotRef != null;
			}
			return false;
		}
	}

	internal static bool CanReadStageProgress
	{
		get
		{
			if (_saveHolderType != null)
			{
				return _pPlayerSave != null;
			}
			return false;
		}
	}

	internal static bool CanReadPortalNodes
	{
		get
		{
			if (_pNodeStageCache != null)
			{
				return _pCacheStageInfo != null;
			}
			return false;
		}
	}

	private static PropertyInfo OnlyProp(Type declaring, Type propType, bool readOnly)
	{
		PropertyInfo propertyInfo = null;
		PropertyInfo[] properties = declaring.GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		bool isEnabled;
		foreach (PropertyInfo propertyInfo2 in properties)
		{
			if (propertyInfo2.PropertyType != propType || (readOnly && propertyInfo2.CanWrite))
			{
				continue;
			}
			if (propertyInfo != null)
			{
				ManualLogSource logger = AutoSynthPlugin.Logger;
				BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(47, 6, out isEnabled);
				if (isEnabled)
				{
					bepInExWarningLogInterpolatedStringHandler.AppendLiteral("interop resolve: ");
					bepInExWarningLogInterpolatedStringHandler.AppendFormatted(declaring.Name);
					bepInExWarningLogInterpolatedStringHandler.AppendLiteral(" has >1 ");
					bepInExWarningLogInterpolatedStringHandler.AppendFormatted(propType.Name);
					bepInExWarningLogInterpolatedStringHandler.AppendFormatted(readOnly ? " read-only" : "");
					bepInExWarningLogInterpolatedStringHandler.AppendLiteral(" property (");
					bepInExWarningLogInterpolatedStringHandler.AppendFormatted(propertyInfo.Name);
					bepInExWarningLogInterpolatedStringHandler.AppendLiteral(", ");
					bepInExWarningLogInterpolatedStringHandler.AppendFormatted(propertyInfo2.Name);
					bepInExWarningLogInterpolatedStringHandler.AppendLiteral("); using ");
					bepInExWarningLogInterpolatedStringHandler.AppendFormatted(propertyInfo.Name);
				}
				logger.LogWarning(bepInExWarningLogInterpolatedStringHandler);
				break;
			}
			propertyInfo = propertyInfo2;
		}
		if (propertyInfo == null)
		{
			ManualLogSource logger2 = AutoSynthPlugin.Logger;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(33, 3, out isEnabled);
			if (isEnabled)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("interop resolve: no ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(propType.Name);
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(readOnly ? " read-only" : "");
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(" property on ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(declaring.Name);
			}
			logger2.LogWarning(bepInExWarningLogInterpolatedStringHandler);
		}
		return propertyInfo;
	}

	private static MethodInfo[] Methods(Type declaring, Type returnType, params Type[] args)
	{
		System.Collections.Generic.List<MethodInfo> list = new System.Collections.Generic.List<MethodInfo>();
		if (declaring == null)
		{
			return list.ToArray();
		}
		MethodInfo[] methods = declaring.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		foreach (MethodInfo methodInfo in methods)
		{
			if (methodInfo.IsSpecialName || methodInfo.ReturnType != returnType)
			{
				continue;
			}
			ParameterInfo[] parameters = methodInfo.GetParameters();
			if (parameters.Length != args.Length)
			{
				continue;
			}
			bool flag = true;
			for (int j = 0; j < args.Length; j++)
			{
				if (parameters[j].ParameterType != args[j])
				{
					flag = false;
					break;
				}
			}
			if (flag)
			{
				list.Add(methodInfo);
			}
		}
		return list.ToArray();
	}

	private static MethodInfo PreferMethod(string role, MethodInfo[] candidates)
	{
		if (candidates == null || candidates.Length == 0)
		{
			return null;
		}
		if (candidates.Length > 1)
		{
			ManualLogSource logger = AutoSynthPlugin.Logger;
			bool isEnabled;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(43, 4, out isEnabled);
			if (isEnabled)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("interop resolve: ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(role);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(" has ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(candidates.Length);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(" matches ");
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("([");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(string.Join(",", Array.ConvertAll(candidates, (MethodInfo m) => m.Name)));
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("]); using ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(candidates[0].Name);
			}
			logger.LogWarning(bepInExWarningLogInterpolatedStringHandler);
		}
		return candidates[0];
	}

	private static PropertyInfo[] PropsOfType(Type declaring, Type propType)
	{
		System.Collections.Generic.List<PropertyInfo> list = new System.Collections.Generic.List<PropertyInfo>();
		PropertyInfo[] properties = declaring.GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		foreach (PropertyInfo propertyInfo in properties)
		{
			if (propertyInfo.PropertyType == propType)
			{
				list.Add(propertyInfo);
			}
		}
		return list.ToArray();
	}

	private static PropertyInfo FirstPropNamed(Type declaring, string typeName)
	{
		PropertyInfo propertyInfo = null;
		System.Collections.Generic.List<string> list = new System.Collections.Generic.List<string>();
		PropertyInfo[] properties = declaring.GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		foreach (PropertyInfo propertyInfo2 in properties)
		{
			if (!(propertyInfo2.PropertyType.Name != typeName))
			{
				if (propertyInfo == null)
				{
					propertyInfo = propertyInfo2;
				}
				else
				{
					list.Add(propertyInfo2.Name);
				}
			}
		}
		if (propertyInfo != null && list.Count > 0)
		{
			ManualLogSource logger = AutoSynthPlugin.Logger;
			bool isEnabled;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(47, 5, out isEnabled);
			if (isEnabled)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("interop resolve: ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(declaring.Name);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(" has >1 ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(typeName);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(" property ");
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("(");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(propertyInfo.Name);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(", ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(string.Join(", ", list));
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("); using ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(propertyInfo.Name);
			}
			logger.LogWarning(bepInExWarningLogInterpolatedStringHandler);
		}
		return propertyInfo;
	}

	private static PropertyInfo IntPropAt(Type declaring, int index)
	{
		System.Collections.Generic.List<PropertyInfo> list = new System.Collections.Generic.List<PropertyInfo>();
		PropertyInfo[] properties = declaring.GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		foreach (PropertyInfo propertyInfo in properties)
		{
			if (propertyInfo.PropertyType == typeof(int))
			{
				list.Add(propertyInfo);
			}
		}
		if (index < 0 || index >= list.Count)
		{
			ManualLogSource logger = AutoSynthPlugin.Logger;
			bool isEnabled;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(43, 4, out isEnabled);
			if (isEnabled)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("interop resolve: ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(declaring.Name);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(" int[");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(index);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("] missing ");
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("(have ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(list.Count);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(": [");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(string.Join(",", list.ConvertAll((PropertyInfo p) => p.Name)));
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("])");
			}
			logger.LogWarning(bepInExWarningLogInterpolatedStringHandler);
			return null;
		}
		return list[index];
	}

	private static MethodInfo[] SubRecipeActions()
	{
		System.Collections.Generic.List<MethodInfo> list = new System.Collections.Generic.List<MethodInfo>();
		Type[] array = new Type[2]
		{
			typeof(SubRecipeComboBoxButton),
			typeof(ComboBoxButton)
		};
		for (int i = 0; i < array.Length; i++)
		{
			MethodInfo[] methods = array[i].GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			foreach (MethodInfo methodInfo in methods)
			{
				if (methodInfo.IsSpecialName || methodInfo.ReturnType != typeof(void) || methodInfo.GetParameters().Length != 0)
				{
					continue;
				}
				if (methodInfo.Name == "OnDestroy" || methodInfo.Name == "OnEnable" || methodInfo.Name == "OnDisable" || methodInfo.Name == "Awake" || methodInfo.Name == "Start" || methodInfo.Name == "Update" || methodInfo.Name == "LateUpdate" || methodInfo.Name == "FixedUpdate")
				{
					continue;
				}
				bool flag = false;
				foreach (MethodInfo item in list)
				{
					if (item.Name == methodInfo.Name && item.DeclaringType == methodInfo.DeclaringType)
					{
						flag = true;
						break;
					}
				}
				if (!flag)
				{
					list.Add(methodInfo);
				}
			}
		}
		return list.ToArray();
	}

	private static Type[] AssemblyTypes()
	{
		try
		{
			return typeof(UI_Cube).Assembly.GetTypes();
		}
		catch (ReflectionTypeLoadException ex)
		{
			return ex.Types;
		}
	}

	private static Type FindDbType()
	{
		Type[] array = AssemblyTypes();
		foreach (Type type in array)
		{
			if (!(type == null) && type.GetProperty("itemInfoData", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) != null && type.GetProperty("heroInfoData", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) != null && type.GetProperty("stageInfoData", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) != null)
			{
				return type;
			}
		}
		return null;
	}

	private static void ResolveBoxInventory()
	{
		_boxInvType = null;
		_pBoxInvSingleton = null;
		_pAccountStatus = null;
		_mAccountStatusValue = null;
		_mBoxCount = Array.Empty<MethodInfo>();
		_mBoxCountLearned = null;
		Type type = typeof(UI_Cube).Assembly.GetType("TaskbarHero.UI.OpenBoxStats");
		Type[] array = AssemblyTypes();
		foreach (Type type2 in array)
		{
			if (type2 == null || !typeof(MonoBehaviour).IsAssignableFrom(type2))
			{
				continue;
			}
			PropertyInfo propertyInfo = null;
			PropertyInfo[] properties = type2.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
			foreach (PropertyInfo propertyInfo2 in properties)
			{
				if (propertyInfo2.PropertyType == type2 && propertyInfo2.CanRead)
				{
					propertyInfo = propertyInfo2;
					break;
				}
			}
			if (propertyInfo == null)
			{
				continue;
			}
			MethodInfo[] array2 = Methods(type2, typeof(int), typeof(EBoxType), typeof(EContentType));
			if (array2.Length == 0)
			{
				continue;
			}
			bool flag = false;
			if (type != null)
			{
				MethodInfo[] array3 = Methods(type2, type, typeof(EBoxType), typeof(EContentType));
				int j = 0;
				if (j < array3.Length)
				{
					_ = array3[j];
					flag = true;
				}
			}
			if (flag || array2.Length >= 2)
			{
				_boxInvType = type2;
				_pBoxInvSingleton = propertyInfo;
				_mBoxCount = array2;
				_pAccountStatus = OnlyProp(type2, typeof(AccountStatus), readOnly: false);
				_mAccountStatusValue = PreferMethod("AccountStatus.value(EAccountStatus)", Methods(typeof(AccountStatus), typeof(int), typeof(EAccountStatus)));
				break;
			}
		}
	}

	private static object BoxInventoryInstance()
	{
		Resolve();
		if (_boxInvType == null || _pBoxInvSingleton == null)
		{
			return null;
		}
		try
		{
			return _pBoxInvSingleton.GetValue(null);
		}
		catch
		{
			return null;
		}
	}

	internal static int BoxCount(EBoxType type)
	{
		return BoxCount(type, EContentType.NONE);
	}

	internal static int BoxCount(StageBox box)
	{
		if (box == null)
		{
			return -1;
		}
		try
		{
			return BoxCount(box.m_boxType, box.m_contentType);
		}
		catch
		{
			return BoxCount(box.m_boxType, EContentType.NONE);
		}
	}

	internal static int BoxCount(EBoxType type, EContentType content)
	{
		try
		{
			Resolve();
			object obj = BoxInventoryInstance();
			if (obj == null || _mBoxCount == null || _mBoxCount.Length == 0)
			{
				return -1;
			}
			if (_mBoxCountLearned == null)
			{
				_mBoxCountLearned = LearnBoxCountMethod(obj);
			}
			if (_mBoxCountLearned == null)
			{
				return -1;
			}
			int num;
			try
			{
				num = (int)_mBoxCountLearned.Invoke(obj, new object[2] { type, content });
			}
			catch
			{
				_mBoxCountLearned = null;
				return -1;
			}
			if (num < 0 || num > 500)
			{
				return -1;
			}
			if (num == 0)
			{
				int num2 = ProbePositiveCount(obj, type, content);
				if (num2 > 0)
				{
					_mBoxCountLearned = null;
					return num2;
				}
			}
			return num;
		}
		catch
		{
			return -1;
		}
	}

	private static int ProbePositiveCount(object inv, EBoxType type, EContentType content)
	{
		int num = 0;
		MethodInfo[] mBoxCount = _mBoxCount;
		foreach (MethodInfo methodInfo in mBoxCount)
		{
			try
			{
				int num2 = (int)methodInfo.Invoke(inv, new object[2] { type, content });
				if (num2 > num && num2 <= 500)
				{
					num = num2;
				}
			}
			catch
			{
			}
		}
		return num;
	}

	private static MethodInfo LearnBoxCountMethod(object inv)
	{
		MethodInfo methodInfo = null;
		int num = int.MaxValue;
		int num2 = -1;
		MethodInfo[] mBoxCount = _mBoxCount;
		foreach (MethodInfo methodInfo2 in mBoxCount)
		{
			int num3 = 0;
			int num4 = int.MaxValue;
			int num5 = int.MinValue;
			bool flag = true;
			bool flag2 = false;
			(EBoxType, EContentType)[] boxCountProbes = BoxCountProbes;
			for (int j = 0; j < boxCountProbes.Length; j++)
			{
				(EBoxType, EContentType) tuple = boxCountProbes[j];
				try
				{
					int num6 = (int)methodInfo2.Invoke(inv, new object[2] { tuple.Item1, tuple.Item2 });
					if (num6 < 0 || num6 > 500)
					{
						flag = false;
						break;
					}
					num3 += num6;
					if (num6 > 0)
					{
						flag2 = true;
					}
					if (num6 < num4)
					{
						num4 = num6;
					}
					if (num6 > num5)
					{
						num5 = num6;
					}
				}
				catch
				{
					flag = false;
					break;
				}
			}
			if (flag && flag2)
			{
				int num7 = num5 - num4;
				if (num3 < num || (num3 == num && num7 > num2))
				{
					num = num3;
					num2 = num7;
					methodInfo = methodInfo2;
				}
			}
		}
		if (methodInfo != null)
		{
			ManualLogSource logger = AutoSynthPlugin.Logger;
			bool isEnabled;
			BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(34, 1, out isEnabled);
			if (isEnabled)
			{
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral("interop: learned box-count method ");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(methodInfo.Name);
			}
			logger.LogInfo(bepInExInfoLogInterpolatedStringHandler);
		}
		return methodInfo;
	}

	internal static int AccountStatusValue(EAccountStatus status)
	{
		try
		{
			Resolve();
			if (_pAccountStatus == null || _mAccountStatusValue == null)
			{
				return -1;
			}
			object obj = BoxInventoryInstance();
			if (obj == null)
			{
				return -1;
			}
			if (!(_pAccountStatus.GetValue(obj) is AccountStatus obj2))
			{
				return -1;
			}
			return (int)_mAccountStatusValue.Invoke(obj2, new object[1] { status });
		}
		catch
		{
			return -1;
		}
	}

	internal static bool HasAccountStatus(EAccountStatus status)
	{
		return AccountStatusValue(status) > 0;
	}

	internal static bool TryInvokeOpenAllBoxes()
	{
		try
		{
			InputManager inputManager = UnityEngine.Object.FindObjectOfType<InputManager>(includeInactive: true);
			if (inputManager == null || inputManager.OnOpenAllBoxKeyPressed == null)
			{
				return false;
			}
			inputManager.OnOpenAllBoxKeyPressed.Invoke();
			return true;
		}
		catch (Exception ex)
		{
			AutoSynthPlugin.Logger.LogWarning("open-all boxes invoke failed: " + ex.Message);
			return false;
		}
	}

	private static void Resolve()
	{
		if (_obfResolved)
		{
			if (_resolveError != null)
			{
				throw _resolveError;
			}
			return;
		}
		_obfResolved = true;
		_pRecipeType = OnlyProp(typeof(SubRecipeComboBoxButton), typeof(ERecipeType), readOnly: false);
		_pInnerButton = OnlyProp(typeof(ButtonBase), typeof(Button), readOnly: true);
		_pIsOn = OnlyProp(typeof(ToggleButton), typeof(bool), readOnly: true);
		_pCubeItemData = OnlyProp(typeof(CubeInData), typeof(CubeItemData), readOnly: false);
		_pRuneNodeLevelInfos = PropsOfType(typeof(RuneNode), typeof(RuneLevelInfoData));
		_pRuneNodeSave = FirstPropNamed(typeof(RuneNode), "RuneSaveData");
		_pRuneLevelCost = IntPropAt(typeof(RuneLevelInfoData), 3);
		_pRuneSaveLevel = ((_pRuneNodeSave != null) ? _pRuneNodeSave.PropertyType.GetProperty("Level", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null);
		_mRuneTooltipBind = PreferMethod("RuneTooltip.bind(RuneNode)", Methods(typeof(RuneTooltip), typeof(void), typeof(RuneNode)));
		_pRecipeSlotType = OnlyProp(typeof(MainRecipeSlotButton), typeof(ERecipeType), readOnly: true);
		_pCubeSourceType = OnlyProp(typeof(CubeInData), typeof(ECubeDataType), readOnly: true);
		_pCubeUniqueId = OnlyProp(typeof(CubeInData), typeof(ulong), readOnly: true);
		ResolveInventoryItem();
		ResolveSlotInteraction();
		_mSubRecipeActions = SubRecipeActions();
		_mSubRecipeOpen = PreferMethod("ComboBoxButton.open(bool)", Methods(typeof(ComboBoxButton), typeof(void), typeof(bool)));
		_mSubRecipeLearned = null;
		_dbType = FindDbType();
		_pItemInfoData = ((_dbType != null) ? _dbType.GetProperty("itemInfoData", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null);
		_pStageInfoData = ((_dbType != null) ? _dbType.GetProperty("stageInfoData", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null);
		_mRuneLevelInfo = Methods(_dbType, typeof(RuneLevelInfoData), typeof(int), typeof(int));
		_mMaterialInfo = Methods(_dbType, typeof(MaterialInfoData), typeof(int));
		_pMaterialType = OnlyProp(typeof(MaterialInfoData), typeof(EMaterialType), readOnly: false);
		_pIsMaterialStashSlot = OnlyProp(typeof(MaterialInfoData), typeof(bool), readOnly: false);
		_pAutoFillCategory = typeof(AutoFillCategoryChangerButton).GetProperty("_autoFillCategory", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (_pAutoFillCategory == null)
		{
			foreach (PropertyInfo pi in typeof(AutoFillCategoryChangerButton).GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
			{
				if (pi.PropertyType != null && pi.PropertyType.IsEnum)
				{
					_pAutoFillCategory = pi;
					break;
				}
			}
		}
		ResolveBoxInventory();
		ResolveCubeRecipeCache();
		ResolveSaveHolder();
		ResolveStageCache();
		_mItemCount = PreferMethod("LocalInventoryManager.count(itemKey)", Methods(typeof(LocalInventoryManager), typeof(int), typeof(int)));
		string value = ((_pRuneNodeLevelInfos.Length == 0) ? "null" : string.Join(",", Array.ConvertAll(_pRuneNodeLevelInfos, (PropertyInfo p) => p.Name)));
		AutoSynthPlugin.Logger.LogInfo("interop resolved: " + $"ERecipeType={PName(_pRecipeType)}, innerButton={PName(_pInnerButton)}, " + $"isOn={PName(_pIsOn)}, cubeItemData={PName(_pCubeItemData)}, " + $"runeNodeInfo=[{value}], runeNodeSave={PName(_pRuneNodeSave)}, " + $"runeCost={PName(_pRuneLevelCost)}, runeTooltipBind={MName(_mRuneTooltipBind)}, " + "subRecipeOpen=" + MName(_mSubRecipeOpen) + ", subRecipeActions=[" + string.Join(",", Array.ConvertAll(_mSubRecipeActions, (MethodInfo m) => m.Name)) + "], itemDb=" + ((_dbType != null) ? _dbType.Name : "null") + ", runeLevelInfo=[" + string.Join(",", Array.ConvertAll(_mRuneLevelInfo, (MethodInfo m) => m.Name)) + "], materialInfo=[" + string.Join(",", Array.ConvertAll(_mMaterialInfo, (MethodInfo m) => m.Name)) + "], materialType=" + PName(_pMaterialType) + ", boxInv=" + ((_boxInvType != null) ? _boxInvType.Name : "null") + ", boxCount=[" + string.Join(",", Array.ConvertAll(_mBoxCount ?? Array.Empty<MethodInfo>(), (MethodInfo m) => m.Name)) + "], " + $"accountStatus={PName(_pAccountStatus)}, accountValue={MName(_mAccountStatusValue)}, " + $"recipeSlotType={PName(_pRecipeSlotType)}, invSlotItem={PName(_pInvSlotItem)}, " + "invItemInfo=" + PName(_pInvItemInfo) + ", " + $"cubeSourceType={PName(_pCubeSourceType)}, cubeUniqueId={PName(_pCubeUniqueId)}, " + "stageDb=" + PName(_pStageInfoData) + ", saveHolder=" + ((_saveHolderType != null) ? _saveHolderType.Name : "null") + ", playerSave=[" + string.Join(",", Array.ConvertAll(_playerSaveCandidates, PName)) + "], stageCache=" + ((_stageCacheType != null) ? _stageCacheType.Name : "null") + ", " + $"nodeStageCache={PName(_pNodeStageCache)}, cacheStageInfo={PName(_pCacheStageInfo)}, " + "itemCount=" + MName(_mItemCount) + ", slotRef=" + ((_tSlotRef != null) ? _tSlotRef.Name : "null") + ", " + $"execSlotAction={MName(_mExecuteSlotAction)}, buildSlotCtx={MName(_mBuildSlotContext)}, " + "actionDest=" + MName(_mDestinationOfAction));
		if (!(_pRecipeType == null) && !(_pInnerButton == null) && !(_pIsOn == null) && !(_pCubeItemData == null))
		{
			return;
		}
		_resolveError = new InvalidOperationException("required interop property missing: " + $"ERecipeType={PName(_pRecipeType)}, innerButton={PName(_pInnerButton)}, " + "isOn=" + PName(_pIsOn) + ", cubeItemData=" + PName(_pCubeItemData));
		throw _resolveError;
	}

	private static string PName(PropertyInfo p)
	{
		if (!(p != null))
		{
			return "null";
		}
		return p.Name;
	}

	private static string MName(MethodInfo m)
	{
		if (!(m != null))
		{
			return "null";
		}
		return m.Name;
	}

	private static object WrapFirstLoaded(Type type, ref object cache)
	{
		if (type == null)
		{
			return null;
		}
		if (cache != null)
		{
			return cache;
		}
		Il2CppReferenceArray<UnityEngine.Object> il2CppReferenceArray = Resources.FindObjectsOfTypeAll(Il2CppType.From(type));
		if (il2CppReferenceArray == null || il2CppReferenceArray.Length == 0)
		{
			return null;
		}
		cache = Activator.CreateInstance(type, il2CppReferenceArray[0].Pointer);
		return cache;
	}

	private static object DbInstance()
	{
		Resolve();
		return WrapFirstLoaded(_dbType, ref _dbInstance);
	}

	internal static ERecipeType RecipeTypeOf(SubRecipeComboBoxButton c)
	{
		Resolve();
		return (ERecipeType)_pRecipeType.GetValue(c);
	}

	internal static Button InnerButton(ButtonBase b)
	{
		Resolve();
		return (Button)_pInnerButton.GetValue(b);
	}

	internal static bool IsOn(ToggleButton b)
	{
		Resolve();
		return (bool)_pIsOn.GetValue(b);
	}

	internal static int CubeItemKey(CubeInData data)
	{
		Resolve();
		return ((CubeItemData)_pCubeItemData.GetValue(data)).ItemKey;
	}

	internal static int RuneLevel(RuneNode node)
	{
		Resolve();
		if (node == null || _pRuneNodeSave == null || _pRuneSaveLevel == null)
		{
			return -1;
		}
		try
		{
			object value = _pRuneNodeSave.GetValue(node);
			return (value != null) ? ((int)_pRuneSaveLevel.GetValue(value)) : (-1);
		}
		catch
		{
			return -1;
		}
	}

	internal static RuneLevelInfoData RuneLevelInfoOf(RuneNode node)
	{
		Resolve();
		if (node == null || _pRuneNodeLevelInfos == null)
		{
			return null;
		}
		PropertyInfo[] pRuneNodeLevelInfos = _pRuneNodeLevelInfos;
		foreach (PropertyInfo propertyInfo in pRuneNodeLevelInfos)
		{
			try
			{
				if (propertyInfo.GetValue(node) is RuneLevelInfoData result)
				{
					return result;
				}
			}
			catch
			{
			}
		}
		return null;
	}

	internal static int RuneLevelCost(RuneLevelInfoData info)
	{
		Resolve();
		try
		{
			return (info != null && _pRuneLevelCost != null) ? ((int)_pRuneLevelCost.GetValue(info)) : (-1);
		}
		catch
		{
			return -1;
		}
	}

	internal static void ShowRuneTooltip(RuneTooltip tooltip, RuneNode node)
	{
		Resolve();
		if (!(tooltip == null) && !(node == null) && !(_mRuneTooltipBind == null))
		{
			_mRuneTooltipBind.Invoke(tooltip, new object[1] { node });
		}
	}

	internal static bool TryPopulateSubRecipes(SubRecipeComboBoxButton combo, int attempt, out string methodName, out string error)
	{
		Resolve();
		methodName = null;
		error = null;
		if (combo == null || attempt < 0)
		{
			return false;
		}
		if (_mSubRecipeLearned != null)
		{
			methodName = _mSubRecipeLearned.Name;
			try
			{
				if (_mSubRecipeLearned.GetParameters().Length == 1)
				{
					_mSubRecipeLearned.Invoke(combo, new object[1] { true });
				}
				else
				{
					_mSubRecipeLearned.Invoke(combo, null);
				}
				return true;
			}
			catch (Exception ex)
			{
				error = ex.GetBaseException().Message;
				return false;
			}
		}
		if (_mSubRecipeOpen != null && attempt == 0)
		{
			methodName = _mSubRecipeOpen.Name + "(true)";
			try
			{
				_mSubRecipeOpen.Invoke(combo, new object[1] { true });
				return true;
			}
			catch (Exception ex2)
			{
				error = ex2.GetBaseException().Message;
				return false;
			}
		}
		int num = attempt - ((_mSubRecipeOpen != null) ? 1 : 0);
		if (_mSubRecipeActions == null || num >= _mSubRecipeActions.Length)
		{
			return false;
		}
		MethodInfo methodInfo = _mSubRecipeActions[num];
		methodName = methodInfo.Name;
		try
		{
			methodInfo.Invoke(combo, null);
			return true;
		}
		catch (Exception ex3)
		{
			error = ex3.GetBaseException().Message;
			return false;
		}
	}

	internal static void RememberSubRecipePopulate(string methodName)
	{
		if (string.IsNullOrEmpty(methodName) || _mSubRecipeLearned != null)
		{
			return;
		}
		string text = (methodName.EndsWith("(true)", StringComparison.Ordinal) ? methodName.Substring(0, methodName.Length - 6) : methodName);
		bool isEnabled;
		if (_mSubRecipeOpen != null && _mSubRecipeOpen.Name == text)
		{
			_mSubRecipeLearned = _mSubRecipeOpen;
			ManualLogSource logger = AutoSynthPlugin.Logger;
			BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(31, 1, out isEnabled);
			if (isEnabled)
			{
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral("recipe populate: learned ");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(_mSubRecipeLearned.Name);
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral("(true)");
			}
			logger.LogInfo(bepInExInfoLogInterpolatedStringHandler);
		}
		else
		{
			if (_mSubRecipeActions == null)
			{
				return;
			}
			MethodInfo[] mSubRecipeActions = _mSubRecipeActions;
			foreach (MethodInfo methodInfo in mSubRecipeActions)
			{
				if (!(methodInfo.Name != text))
				{
					_mSubRecipeLearned = methodInfo;
					ManualLogSource logger2 = AutoSynthPlugin.Logger;
					BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(27, 1, out isEnabled);
					if (isEnabled)
					{
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral("recipe populate: learned ");
						bepInExInfoLogInterpolatedStringHandler.AppendFormatted(_mSubRecipeLearned.Name);
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral("()");
					}
					logger2.LogInfo(bepInExInfoLogInterpolatedStringHandler);
					break;
				}
			}
		}
	}

	private static ToggleButton FromMainUi(string label)
	{
		try
		{
			UI_Main uI_Main = UnityEngine.Object.FindObjectOfType<UI_Main>(includeInactive: true);
			if (uI_Main == null)
			{
				return null;
			}
			string text = null;
			if (string.Equals(label, "Cube", StringComparison.OrdinalIgnoreCase))
			{
				text = "button_Cube";
			}
			else if (string.Equals(label, "Rune", StringComparison.OrdinalIgnoreCase))
			{
				text = "button_Rune";
			}
			else if (string.Equals(label, "Stash", StringComparison.OrdinalIgnoreCase))
			{
				text = "button_Stash";
			}
			else if (string.Equals(label, "Stat", StringComparison.OrdinalIgnoreCase))
			{
				text = "button_Stat";
			}
			else if (string.Equals(label, "Portal", StringComparison.OrdinalIgnoreCase))
			{
				text = "button_Portal";
			}
			if (text == null)
			{
				return null;
			}
			PropertyInfo property = typeof(UI_Main).GetProperty(text, BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (property == null)
			{
				return null;
			}
			object value = property.GetValue(uI_Main);
			if (value == null)
			{
				return null;
			}
			PropertyInfo property2 = value.GetType().GetProperty("toggleButton", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			return (property2 != null) ? (property2.GetValue(value) as ToggleButton) : null;
		}
		catch (Exception ex)
		{
			ManualLogSource logger = AutoSynthPlugin.Logger;
			bool isEnabled;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(33, 1, out isEnabled);
			if (isEnabled)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("menu resolve via UI_Main failed: ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(ex.Message);
			}
			logger.LogWarning(bepInExWarningLogInterpolatedStringHandler);
			return null;
		}
	}

	private static bool MatchesMenuLabel(ToggleButton button, string label)
	{
		Transform transform = button.transform;
		while (transform != null)
		{
			if (transform.name.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return true;
			}
			transform = transform.parent;
		}
		foreach (TextMeshProUGUI componentsInChild in button.GetComponentsInChildren<TextMeshProUGUI>(includeInactive: true))
		{
			string text = ((componentsInChild != null) ? componentsInChild.text : null);
			if (!string.IsNullOrEmpty(text) && text.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return true;
			}
		}
		return false;
	}

	private static ToggleButton RuneAfterCube(ToggleButton[] buttons)
	{
		ToggleButton toggleButton = null;
		foreach (ToggleButton toggleButton2 in buttons)
		{
			if (toggleButton2 != null && toggleButton2.gameObject.activeInHierarchy && MatchesMenuLabel(toggleButton2, "Cube"))
			{
				toggleButton = toggleButton2;
				break;
			}
		}
		if (toggleButton == null)
		{
			return null;
		}
		Transform parent = toggleButton.transform.parent;
		while (parent != null)
		{
			System.Collections.Generic.List<ToggleButton> list = new System.Collections.Generic.List<ToggleButton>();
			for (int j = 0; j < parent.childCount; j++)
			{
				Transform child = parent.GetChild(j);
				ToggleButton toggleButton3 = child.GetComponent<ToggleButton>();
				if (toggleButton3 == null)
				{
					toggleButton3 = child.GetComponentInChildren<ToggleButton>(includeInactive: true);
				}
				if (toggleButton3 != null && toggleButton3.gameObject.activeInHierarchy)
				{
					list.Add(toggleButton3);
				}
			}
			int num = list.IndexOf(toggleButton);
			if (num >= 0 && num + 1 < list.Count && list.Count >= 5)
			{
				return list[num + 1];
			}
			parent = parent.parent;
		}
		return null;
	}

	internal static ToggleButton FindMenuToggle(string label)
	{
		ToggleButton toggleButton = FromMainUi(label);
		if (toggleButton != null)
		{
			return toggleButton;
		}
		Il2CppArrayBase<ToggleButton> il2CppArrayBase = UnityEngine.Object.FindObjectsOfType<ToggleButton>(includeInactive: true);
		ToggleButton toggleButton2 = null;
		foreach (ToggleButton item in il2CppArrayBase)
		{
			if (!(item == null) && MatchesMenuLabel(item, label))
			{
				if (item.gameObject.activeInHierarchy)
				{
					return item;
				}
				if (toggleButton2 == null)
				{
					toggleButton2 = item;
				}
			}
		}
		if (string.Equals(label, "Rune", StringComparison.OrdinalIgnoreCase))
		{
			ToggleButton toggleButton3 = RuneAfterCube(il2CppArrayBase);
			if (toggleButton3 != null)
			{
				if (!_runeMenuFallbackLogged)
				{
					_runeMenuFallbackLogged = true;
					AutoSynthPlugin.Logger.LogInfo("menu resolve: selected the active tab right of Cube as Rune");
				}
				return toggleButton3;
			}
		}
		return toggleButton2;
	}

	internal static bool IsMainMenuOpen()
	{
		try
		{
			ToggleButton toggleButton = FindMenuToggle("Cube");
			return toggleButton != null && toggleButton.gameObject.activeInHierarchy;
		}
		catch
		{
			return false;
		}
	}

	internal static void Click(ButtonBase button, string name, bool loud)
	{
		bool isEnabled;
		if (button == null)
		{
			ManualLogSource logger = AutoSynthPlugin.Logger;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(6, 1, out isEnabled);
			if (isEnabled)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(name);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(": null");
			}
			logger.LogWarning(bepInExWarningLogInterpolatedStringHandler);
			return;
		}
		if (!button.gameObject.activeInHierarchy)
		{
			if (loud)
			{
				ManualLogSource logger2 = AutoSynthPlugin.Logger;
				BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(19, 1, out isEnabled);
				if (isEnabled)
				{
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(name);
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral(": inactive, skipped");
				}
				logger2.LogInfo(bepInExInfoLogInterpolatedStringHandler);
			}
			return;
		}
		try
		{
			PointerEventData eventData = new PointerEventData(EventSystem.current);
			button.OnPointerClick(eventData);
			Button button2 = InnerButton(button);
			if (button2 != null && button2.onClick != null)
			{
				button2.onClick.Invoke();
				if (loud)
				{
					ManualLogSource logger3 = AutoSynthPlugin.Logger;
					BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(25, 1, out isEnabled);
					if (isEnabled)
					{
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral("clicked ");
						bepInExInfoLogInterpolatedStringHandler.AppendFormatted(name);
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" (+inner onClick)");
					}
					logger3.LogInfo(bepInExInfoLogInterpolatedStringHandler);
				}
			}
			else if (loud)
			{
				ManualLogSource logger4 = AutoSynthPlugin.Logger;
				BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(27, 1, out isEnabled);
				if (isEnabled)
				{
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral("clicked ");
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(name);
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" (no inner button!)");
				}
				logger4.LogInfo(bepInExInfoLogInterpolatedStringHandler);
			}
		}
		catch (Exception ex)
		{
			ManualLogSource logger5 = AutoSynthPlugin.Logger;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(23, 3, out isEnabled);
			if (isEnabled)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(name);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(": game click threw (");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(ex.GetType().Name);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(": ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(ex.Message);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(")");
			}
			logger5.LogWarning(bepInExWarningLogInterpolatedStringHandler);
		}
	}

	private static void ResolveInventoryItem()
	{
		_pInvSlotItem = null;
		_pInvItemInfo = null;
		_mSlotUniqueId = PreferMethod("InventorySlot.uniqueId()", Methods(typeof(InventorySlot), typeof(ulong)));
		if (_mSlotUniqueId == null)
		{
			_mSlotUniqueId = PreferMethod("ItemSlot.uniqueId()", Methods(typeof(ItemSlot), typeof(ulong)));
		}
		PropertyInfo[] properties = typeof(InventorySlot).GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		foreach (PropertyInfo propertyInfo in properties)
		{
			Type propertyType = propertyInfo.PropertyType;
			if (propertyType == null || propertyType.IsValueType || propertyType == typeof(string))
			{
				continue;
			}
			PropertyInfo propertyInfo2 = null;
			PropertyInfo[] properties2 = propertyType.GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			foreach (PropertyInfo propertyInfo3 in properties2)
			{
				if (!(propertyInfo3.PropertyType != typeof(ItemInfoData)) && !propertyInfo3.CanWrite)
				{
					if (propertyInfo2 != null)
					{
						propertyInfo2 = null;
						break;
					}
					propertyInfo2 = propertyInfo3;
				}
			}
			if (!(propertyInfo2 == null))
			{
				_pInvSlotItem = propertyInfo;
				_pInvItemInfo = propertyInfo2;
				return;
			}
		}
		AutoSynthPlugin.Logger.LogWarning("interop resolve: no InventorySlot property leading to ItemInfoData; alchemy is disabled");
	}

	internal static ItemInfoData InventoryItemInfo(InventorySlot slot)
	{
		Resolve();
		if (slot == null || _pInvSlotItem == null || _pInvItemInfo == null)
		{
			return null;
		}
		try
		{
			if (_mSlotUniqueId != null)
			{
				ulong uid = (ulong)_mSlotUniqueId.Invoke(slot, null);
				if (uid == 0uL)
				{
					return null;
				}
			}
			Image icon = slot._itemIconImage;
			if (icon != null && (!icon.gameObject.activeInHierarchy || !icon.enabled || icon.sprite == null))
			{
				return null;
			}
			object value = _pInvSlotItem.GetValue(slot);
			return (value != null) ? (_pInvItemInfo.GetValue(value) as ItemInfoData) : null;
		}
		catch
		{
			return null;
		}
	}

	internal static bool TryGetMaterialInfo(int itemKey, out EMaterialType materialType, out bool isMaterialStashSlot)
	{
		materialType = EMaterialType.NONE;
		isMaterialStashSlot = false;
		try
		{
			Resolve();
			if (itemKey <= 0 || _mMaterialInfo == null || _mMaterialInfo.Length == 0 || _pMaterialType == null)
			{
				return false;
			}
			if (_materialTypeCache.TryGetValue(itemKey, out materialType))
			{
				_materialStashSlotCache.TryGetValue(itemKey, out isMaterialStashSlot);
				return true;
			}
			object obj = DbInstance();
			if (obj == null)
			{
				return false;
			}
			MethodInfo[] mMaterialInfo = _mMaterialInfo;
			foreach (MethodInfo methodInfo in mMaterialInfo)
			{
				MaterialInfoData materialInfoData;
				try
				{
					materialInfoData = methodInfo.Invoke(obj, new object[1] { itemKey }) as MaterialInfoData;
				}
				catch
				{
					continue;
				}
				if (materialInfoData == null)
				{
					continue;
				}
				try
				{
					materialType = (EMaterialType)_pMaterialType.GetValue(materialInfoData);
					if (_pIsMaterialStashSlot != null)
					{
						try
						{
							isMaterialStashSlot = (bool)_pIsMaterialStashSlot.GetValue(materialInfoData);
						}
						catch
						{
							isMaterialStashSlot = false;
						}
					}
					_materialTypeCache[itemKey] = materialType;
					_materialStashSlotCache[itemKey] = isMaterialStashSlot;
					return true;
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
		return false;
	}

	internal static bool TryGetMaterialType(int itemKey, out EMaterialType materialType)
	{
		return TryGetMaterialInfo(itemKey, out materialType, out _);
	}

	internal static bool IsOfferingMaterial(int itemKey)
	{
		if (TryGetMaterialType(itemKey, out var materialType))
		{
			return materialType == EMaterialType.OFFERING;
		}
		return false;
	}

	internal static bool IsSavedAnniversaryCoin(int itemKey)
	{
		// Xu kỷ niệm 10 năm & 50 năm (Vương quốc / Đế chế): giữ lại cất vào Kho Nguyên Liệu -> Nguyên Liệu Hiến
		return (itemKey >= 160003 && itemKey <= 160006) || (itemKey >= 160103 && itemKey <= 160106);
	}

	internal static bool IsCorrodibleMaterial(ItemInfoData info)
	{
		if (info == null)
		{
			return false;
		}
		int grade = (int)info.GRADE;
		if (grade < 0)
		{
			return false;
		}
		if (info.ITEMTYPE == EItemType.GEAR)
		{
			// Chỉ ăn mòn Trang bị thường (loại trừ tuyệt đối Thánh Tích & Hộp Thánh Tích)
			if (IsOfferingStashItem(info) || info.ItemSynthesisType != EItemSynthesisType.Gear)
			{
				return false;
			}
			int maxGear = AutoSynthPlugin.CorrosionMaxGradeGear;
			return maxGear >= 0 && grade <= maxGear;
		}
		if (info.ITEMTYPE != EItemType.MATERIAL)
		{
			return false;
		}
		if (!TryGetMaterialType(info.ItemKey, out var materialType))
		{
			return false;
		}
		// Tuyệt đối giữ lại Cuộn giấy Khắc ấn (INSCRIPTION), Nguyên liệu Hiến (OFFERING), Đá Linh Hồn (SOULSTONE), Vé sự kiện (EVENTTICKET)
		if (materialType == EMaterialType.DECORATION)
		{
			int maxDeco = AutoSynthPlugin.CorrosionMaxGradeDecoration;
			return maxDeco >= 0 && grade <= maxDeco;
		}
		if (materialType == EMaterialType.ENGRAVING)
		{
			int maxEng = AutoSynthPlugin.CorrosionMaxGradeEngraving;
			return maxEng >= 0 && grade <= maxEng;
		}
		if (materialType == EMaterialType.CRAFTING)
		{
			int maxCraft = AutoSynthPlugin.CorrosionMaxGradeCrafting;
			return maxCraft >= 0 && grade <= maxCraft;
		}
		if (materialType == EMaterialType.ETC && info.ContaminOverride > 0)
		{
			return grade <= (int)EGradeType.LEGENDARY;
		}
		return false;
	}

	internal static bool IsOfferingStashItem(ItemInfoData info)
	{
		if (info == null)
		{
			return false;
		}
		if (info.PARTS == EItemParts.RELIQUARY || info.PARTS == EItemParts.RELIC)
		{
			return true;
		}
		if (info.ItemSynthesisType == EItemSynthesisType.RELIQUARY || info.ItemSynthesisType == EItemSynthesisType.RELIC)
		{
			return true;
		}
		return false;
	}

	internal static ERecipeType MainRecipeTypeOf(MainRecipeSlotButton slot)
	{
		Resolve();
		if (slot == null || _pRecipeSlotType == null)
		{
			return ERecipeType.NONE;
		}
		try
		{
			return (ERecipeType)_pRecipeSlotType.GetValue(slot);
		}
		catch
		{
			return ERecipeType.NONE;
		}
	}

	internal static bool IsSlotLockedOrReserved(InventorySlot slot)
	{
		if (slot == null)
		{
			return true;
		}
		try
		{
			GameObject manualLock = slot._manualLockRoot;
			if (manualLock != null && manualLock.activeInHierarchy)
			{
				return true;
			}
			GameObject reserved = slot.m_reservedIcon;
			if (reserved != null && reserved.activeInHierarchy)
			{
				return true;
			}
		}
		catch
		{
			return true;
		}
		return false;
	}

	internal static bool IsAutoFillCategory(AutoFillCategoryChangerButton btn, string categoryName)
	{
		Resolve();
		if (btn == null || _pAutoFillCategory == null || string.IsNullOrEmpty(categoryName))
		{
			return false;
		}
		try
		{
			object val = _pAutoFillCategory.GetValue(btn);
			return val != null && string.Equals(val.ToString(), categoryName, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	internal static string CurrentAutoFillCategoryName(UI_Cube cube)
	{
		if (cube == null)
		{
			return null;
		}
		try
		{
			CubeCategoryAutoFillButton catBtn = cube._categoryAutoFillButton;
			AutoFillCategoryImageChanger mainIcon = ((catBtn != null) ? catBtn._mainCategoryIcon : null);
			if (mainIcon != null)
			{
				PropertyInfo prop = typeof(AutoFillCategoryImageChanger).GetProperty("_autoFillCategory", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
				if (prop != null)
				{
					object val = prop.GetValue(mainIcon);
					if (val != null)
					{
						return val.ToString();
					}
				}
			}
		}
		catch
		{
		}
		return null;
	}

	private static void ResolveCubeRecipeCache()
	{
		_pCubeCurrentCache = null;
		_pCacheRecipeInfo = null;
		_pCacheRecipeType = null;
		_pSubSlotCaches = Array.Empty<PropertyInfo>();
		foreach (PropertyInfo prop in typeof(UI_Cube).GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
		{
			Type pt = prop.PropertyType;
			if (pt == null || pt.IsValueType || pt == typeof(string))
			{
				continue;
			}
			PropertyInfo infoProp = null;
			foreach (PropertyInfo sub in pt.GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
			{
				if (sub.PropertyType == typeof(CubeRecipeInfoData))
				{
					infoProp = sub;
					break;
				}
			}
			if (infoProp != null)
			{
				_pCubeCurrentCache = prop;
				_pCacheRecipeInfo = infoProp;
				_pCacheRecipeType = OnlyProp(pt, typeof(ERecipeType), readOnly: true);
				_pSubSlotCaches = PropsOfType(typeof(SubRecipeSlotButton), pt);
				break;
			}
		}
	}

	private static ERecipeType ExtractRecipeTypeFromCache(object cacheObj)
	{
		if (cacheObj == null)
		{
			return ERecipeType.NONE;
		}
		try
		{
			if (_pCacheRecipeInfo != null && _pCacheRecipeInfo.GetValue(cacheObj) is CubeRecipeInfoData info)
			{
				return info.RecipeType;
			}
		}
		catch
		{
		}
		try
		{
			if (_pCacheRecipeType != null)
			{
				return (ERecipeType)_pCacheRecipeType.GetValue(cacheObj);
			}
		}
		catch
		{
		}
		return ERecipeType.NONE;
	}

	internal static ERecipeType CurrentCubeRecipeType(UI_Cube cube = null)
	{
		try
		{
			Resolve();
			if (cube == null)
			{
				cube = UnityEngine.Object.FindObjectOfType<UI_Cube>(includeInactive: true);
			}
			if (cube == null || _pCubeCurrentCache == null)
			{
				return ERecipeType.NONE;
			}
			object cacheObj = _pCubeCurrentCache.GetValue(cube);
			return ExtractRecipeTypeFromCache(cacheObj);
		}
		catch
		{
			return ERecipeType.NONE;
		}
	}

	internal static ERecipeType SubRecipeSlotType(SubRecipeSlotButton slot)
	{
		try
		{
			Resolve();
			if (slot == null || _pSubSlotCaches == null || _pSubSlotCaches.Length == 0)
			{
				return ERecipeType.NONE;
			}
			foreach (PropertyInfo prop in _pSubSlotCaches)
			{
				if (prop == null)
				{
					continue;
				}
				object cacheObj = prop.GetValue(slot);
				ERecipeType rt = ExtractRecipeTypeFromCache(cacheObj);
				if (rt != ERecipeType.NONE)
				{
					return rt;
				}
			}
		}
		catch
		{
		}
		return ERecipeType.NONE;
	}

	internal static bool IsSynthesisRecipeActive(UI_Cube cube)
	{
		if (cube == null || !cube.gameObject.activeInHierarchy)
		{
			return false;
		}
		try
		{
			if (cube.m_craftingMainButton != null && cube.m_craftingMainButton.gameObject.activeInHierarchy)
			{
				return false;
			}
			if (cube.contaminationPanel != null && cube.contaminationPanel.activeInHierarchy)
			{
				return false;
			}
			Il2CppArrayBase<MainRecipeComboBoxButton> mainCombos = UnityEngine.Object.FindObjectsOfType<MainRecipeComboBoxButton>(includeInactive: true);
			foreach (MainRecipeComboBoxButton mc in mainCombos)
			{
				SubRecipeComboBoxButton sub = ((mc != null) ? mc.m_subRecipeComboBoxButton : null);
				if (sub != null && !sub.m_isDungeonDifficultyBox && sub.gameObject.activeInHierarchy)
				{
					return RecipeTypeOf(sub) == ERecipeType.SYNTHESIS;
				}
			}
			if (cube._fixedRecipeOptionButton != null && cube._fixedRecipeOptionButton.gameObject.activeInHierarchy)
			{
				return true;
			}
			if (cube.m_fixedRecipeCheckBoxParent != null && cube.m_fixedRecipeCheckBoxParent.activeInHierarchy)
			{
				return true;
			}
		}
		catch
		{
		}
		return false;
	}

	internal static void ClickSynthesisAutoFill(UI_Cube cube, string label, bool loud)
	{
		if (cube == null)
		{
			return;
		}
		if (cube._categoryAutoFillButton != null && cube._categoryAutoFillButton.gameObject.activeInHierarchy)
		{
			Click(cube._categoryAutoFillButton, label, loud);
			return;
		}
		Click(cube.toggleButton_AutoFill, label, loud);
	}

	private static MainRecipeSlotButton FindMainRecipeEntry(ERecipeType type, out int total)
	{
		Il2CppArrayBase<MainRecipeSlotButton> il2CppArrayBase = UnityEngine.Object.FindObjectsOfType<MainRecipeSlotButton>(includeInactive: true);
		total = il2CppArrayBase.Length;
		foreach (MainRecipeSlotButton item in il2CppArrayBase)
		{
			if (!(item == null) && MainRecipeTypeOf(item) == type)
			{
				return item;
			}
		}
		return null;
	}

	internal static bool TrySelectMainRecipe(ERecipeType type, out string detail)
	{
		detail = null;
		try
		{
			Resolve();
			UI_Cube cube = UnityEngine.Object.FindObjectOfType<UI_Cube>(includeInactive: true);
			if (type == ERecipeType.SYNTHESIS && IsSynthesisRecipeActive(cube))
			{
				detail = "the SYNTHESIS recipe is active";
				return true;
			}
			bool comboWasOpen = false;
			if (cube != null && cube.m_mainRecipeToggleBtn != null)
			{
				GameObject cbo = cube.m_mainRecipeToggleBtn.m_comboBoxObject;
				comboWasOpen = cbo != null && cbo.activeInHierarchy;
				if (!comboWasOpen)
				{
					OpenComboBox(cube.m_mainRecipeToggleBtn, "danh sách công thức Cube (mở)");
					comboWasOpen = cbo != null && cbo.activeInHierarchy;
				}
			}
			int total;
			MainRecipeSlotButton mainRecipeSlotButton = FindMainRecipeEntry(type, out total);
			if (mainRecipeSlotButton == null)
			{
				detail = $"no main recipe entry for {type} yet ({total} entr(ies) in scene)";
				return false;
			}
			if (mainRecipeSlotButton.m_isLocked)
			{
				detail = $"the {type} recipe is locked in-game";
				return false;
			}
			if (type != ERecipeType.SYNTHESIS && comboWasOpen && mainRecipeSlotButton.m_isSelected)
			{
				detail = $"the {type} recipe is selected";
				return true;
			}
			Button clickButton = mainRecipeSlotButton.m_clickButton;
			if (clickButton == null || clickButton.onClick == null)
			{
				detail = $"the {type} recipe entry has no click button";
				return false;
			}
			clickButton.onClick.Invoke();
			if (type == ERecipeType.SYNTHESIS && IsSynthesisRecipeActive(cube))
			{
				detail = "switched Cube recipe to SYNTHESIS";
				return true;
			}
			detail = $"clicked the {type} recipe entry, waiting for it to take";
			return false;
		}
		catch (Exception ex)
		{
			detail = "recipe select threw: " + ex.Message;
			return false;
		}
	}

	internal static void DumpMainRecipes()
	{
		try
		{
			Resolve();
			Il2CppArrayBase<MainRecipeSlotButton> il2CppArrayBase = UnityEngine.Object.FindObjectsOfType<MainRecipeSlotButton>(includeInactive: true);
			ManualLogSource logger = AutoSynthPlugin.Logger;
			BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(28, 1, out var isEnabled);
			if (isEnabled)
			{
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral("dump: ");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(il2CppArrayBase.Length);
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" main recipe entr(ies)");
			}
			logger.LogInfo(bepInExInfoLogInterpolatedStringHandler);
			foreach (MainRecipeSlotButton item in il2CppArrayBase)
			{
				if (!(item == null))
				{
					string t = ((item.m_text != null) ? item.m_text.text : "(no text)");
					ManualLogSource logger2 = AutoSynthPlugin.Logger;
					bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(42, 5, out isEnabled);
					if (isEnabled)
					{
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral("dump: recipe ");
						bepInExInfoLogInterpolatedStringHandler.AppendFormatted(MainRecipeTypeOf(item));
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" '");
						bepInExInfoLogInterpolatedStringHandler.AppendFormatted(t);
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral("' locked=");
						bepInExInfoLogInterpolatedStringHandler.AppendFormatted(item.m_isLocked);
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" ");
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral("selected=");
						bepInExInfoLogInterpolatedStringHandler.AppendFormatted(item.m_isSelected);
						bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" active=");
						bepInExInfoLogInterpolatedStringHandler.AppendFormatted(item.gameObject.activeInHierarchy);
					}
					logger2.LogInfo(bepInExInfoLogInterpolatedStringHandler);
				}
			}
		}
		catch (Exception ex)
		{
			AutoSynthPlugin.Logger.LogWarning("dump main recipes failed: " + ex.Message);
		}
	}

	internal static void CloseComboBox(ComboBoxButton combo, string name)
	{
		SetComboBox(combo, name, open: false);
	}

	internal static void OpenComboBox(ComboBoxButton combo, string name)
	{
		SetComboBox(combo, name, open: true);
	}

	private static void SetComboBox(ComboBoxButton combo, string name, bool open)
	{
		try
		{
			GameObject gameObject = ((combo != null) ? combo.m_comboBoxObject : null);
			if (!(gameObject == null) && gameObject.activeInHierarchy != open)
			{
				Click(combo, name, loud: false);
			}
		}
		catch
		{
		}
	}

	private static bool CubeSlotOccupied(CubeInData data)
	{
		if (data == null)
		{
			return false;
		}
		Resolve();
		if (_pCubeSourceType != null)
		{
			try
			{
				return (ECubeDataType)_pCubeSourceType.GetValue(data) != ECubeDataType.None;
			}
			catch
			{
			}
		}
		try
		{
			if (CubeItemKey(data) > 0)
			{
				return true;
			}
		}
		catch
		{
		}
		if (_pCubeUniqueId != null)
		{
			try
			{
				return (ulong)_pCubeUniqueId.GetValue(data) != 0;
			}
			catch
			{
			}
		}
		return false;
	}

	internal static int CubeFilledCount(UI_Cube cube, out int slotCount)
	{
		slotCount = 0;
		if (cube == null)
		{
			return 0;
		}
		CubeSlotSetter cubeSlotSetter = cube.m_cubeSlotSetter;
		Il2CppSystem.Collections.Generic.List<CubeInventorySlot> list = ((cubeSlotSetter != null) ? cubeSlotSetter.m_cubeInventorySlots : null);
		if (list == null)
		{
			return 0;
		}
		slotCount = list.Count;
		int num = 0;
		for (int i = 0; i < list.Count; i++)
		{
			if (CubeSlotOccupied((list[i] != null) ? list[i]._cubeData : null))
			{
				num++;
			}
		}
		return num;
	}

	private static void ResolveSlotInteraction()
	{
		_tSlotRef = null;
		_mExecuteSlotAction = null;
		_mBuildSlotContext = null;
		_mDestinationOfAction = null;
		MethodInfo[] methods = typeof(SlotInteractionManager).GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		foreach (MethodInfo methodInfo in methods)
		{
			if (!methodInfo.IsSpecialName)
			{
				ParameterInfo[] parameters = methodInfo.GetParameters();
				if (methodInfo.ReturnType == typeof(void) && parameters.Length == 3 && parameters[0].ParameterType == typeof(SlotActionResult) && parameters[2].ParameterType == typeof(SlotActionContext))
				{
					_mExecuteSlotAction = methodInfo;
					_tSlotRef = parameters[1].ParameterType;
				}
				else if (methodInfo.ReturnType == typeof(SlotActionContext) && parameters.Length == 3 && parameters[1].ParameterType == typeof(bool) && parameters[2].ParameterType == typeof(ulong))
				{
					_mBuildSlotContext = methodInfo;
				}
				else if (methodInfo.ReturnType == typeof(ESlotType) && parameters.Length == 1 && parameters[0].ParameterType == typeof(ESlotAction))
				{
					_mDestinationOfAction = methodInfo;
				}
			}
		}
	}

	private static object SlotRef(Component slot)
	{
		if (_tSlotRef == null || slot == null)
		{
			return null;
		}
		return Activator.CreateInstance(_tSlotRef, slot.Pointer);
	}

	internal static bool TryMoveItemToCube(InventorySlot slot, out string detail)
	{
		detail = null;
		try
		{
			Resolve();
			if (!CanMoveItemsToCube)
			{
				detail = "the slot action API is missing on this game build";
				return false;
			}
			if (slot == null || !slot.gameObject.activeInHierarchy)
			{
				detail = "slot is null or inactive";
				return false;
			}
			SlotInteractionManager slotInteractionManager = UnityEngine.Object.FindObjectOfType<SlotInteractionManager>(includeInactive: true);
			if (slotInteractionManager == null)
			{
				detail = "SlotInteractionManager is not in the scene";
				return false;
			}
			object obj = SlotRef(slot);
			if (obj == null)
			{
				detail = "could not wrap the slot";
				return false;
			}
			SlotActionContext slotActionContext;
			if (_mBuildSlotContext != null)
			{
				slotActionContext = (SlotActionContext)_mBuildSlotContext.Invoke(slotInteractionManager, new object[3] { obj, false, 0uL });
			}
			else
			{
				slotActionContext = new SlotActionContext();
				slotActionContext.SlotType = ESlotType.INVENTORY;
				slotActionContext.SlotIndex = slot.index;
			}
			slotActionContext.IsRightClick = true;
			slotActionContext.IsJustHover = false;
			ESlotType eSlotType = ((_mDestinationOfAction != null) ? ((ESlotType)_mDestinationOfAction.Invoke(slotInteractionManager, new object[1] { ESlotAction.MoveToCube })) : ESlotType.CUBEINVENTORY);
			SlotActionResult slotActionResult = new SlotActionResult
			{
				Action = ESlotAction.MoveToCube,
				DestinationSlotType = eSlotType,
				AllowTabSwitch = false
			};
			_mExecuteSlotAction.Invoke(slotInteractionManager, new object[3] { slotActionResult, obj, slotActionContext });
			detail = $"MoveToCube -> {eSlotType}";
			return true;
		}
		catch (Exception ex)
		{
			Exception baseException = ex.GetBaseException();
			detail = $"MoveToCube threw ({baseException.GetType().Name}: {baseException.Message})";
			return false;
		}
	}

	internal static bool TryMoveItemToStash(InventorySlot slot, out string detail)
	{
		detail = null;
		try
		{
			Resolve();
			if (!CanMoveItemsToCube)
			{
				detail = "API chuyển vật phẩm không khả dụng";
				return false;
			}
			if (slot == null || !slot.gameObject.activeInHierarchy)
			{
				detail = "ô túi đồ trống hoặc đang ẩn";
				return false;
			}
			SlotInteractionManager slotInteractionManager = UnityEngine.Object.FindObjectOfType<SlotInteractionManager>(includeInactive: true);
			if (slotInteractionManager == null)
			{
				detail = "không tìm thấy SlotInteractionManager";
				return false;
			}
			object obj = SlotRef(slot);
			if (obj == null)
			{
				detail = "không bọc được ô túi đồ";
				return false;
			}
			SlotActionContext slotActionContext;
			if (_mBuildSlotContext != null)
			{
				slotActionContext = (SlotActionContext)_mBuildSlotContext.Invoke(slotInteractionManager, new object[3] { obj, false, 0uL });
			}
			else
			{
				slotActionContext = new SlotActionContext();
				slotActionContext.SlotType = ESlotType.INVENTORY;
				slotActionContext.SlotIndex = slot.index;
			}
			slotActionContext.IsRightClick = true;
			slotActionContext.IsJustHover = false;
			SlotActionResult slotActionResult = new SlotActionResult
			{
				Action = ESlotAction.MoveToStash,
				DestinationSlotType = ESlotType.STASH,
				AllowTabSwitch = false
			};
			_mExecuteSlotAction.Invoke(slotInteractionManager, new object[3] { slotActionResult, obj, slotActionContext });
			detail = "MoveToStash -> STASH";
			return true;
		}
		catch (Exception ex)
		{
			Exception baseException = ex.GetBaseException();
			detail = $"MoveToStash lỗi ({baseException.GetType().Name}: {baseException.Message})";
			return false;
		}
	}

	internal static UI_RemakeStash FindRemakeStash()
	{
		try
		{
			return UnityEngine.Object.FindObjectOfType<UI_RemakeStash>(includeInactive: true);
		}
		catch
		{
			return null;
		}
	}

	internal static bool TrySelectStashTab(UI_RemakeStash stash, int tabNumber, out bool alreadySelected, out string detail)
	{
		alreadySelected = false;
		detail = null;
		try
		{
			if (stash == null || !stash.gameObject.activeInHierarchy)
			{
				detail = "Kho đồ chưa mở";
				return false;
			}
			Il2CppSystem.Collections.Generic.List<StashTabButton> list = stash.m_stashTabButtonList;
			if (list == null || list.Count == 0)
			{
				detail = "không tìm thấy danh sách tab Kho đồ";
				return false;
			}
			string targetLabel = tabNumber.ToString();
			StashTabButton target = null;
			for (int i = 0; i < list.Count; i++)
			{
				StashTabButton btn = list[i];
				if (btn == null || btn._isMaterialStashTab)
				{
					continue;
				}
				string txt = ((btn.m_stashTabText != null) ? btn.m_stashTabText.text : null);
				if (!string.IsNullOrEmpty(txt) && txt.Trim() == targetLabel)
				{
					target = btn;
					break;
				}
			}
			if (target == null && tabNumber >= 1 && tabNumber - 1 < list.Count)
			{
				StashTabButton fallback = list[tabNumber - 1];
				if (fallback != null && !fallback._isMaterialStashTab)
				{
					target = fallback;
				}
			}
			if (target == null)
			{
				detail = $"không tìm thấy tab Kho đồ {tabNumber}";
				return false;
			}
			if (target.m_isLockedDlcTab)
			{
				detail = $"tab Kho đồ {tabNumber} đang bị khóa";
				return false;
			}
			bool normalPanelActive = stash._stashSlotPanel == null || stash._stashSlotPanel.activeInHierarchy;
			bool spriteSelected = target.m_buttonImage != null && target.m_selectedTabSprite != null && target.m_buttonImage.sprite == target.m_selectedTabSprite;
			if (normalPanelActive && spriteSelected)
			{
				alreadySelected = true;
				detail = $"đang ở tab Kho đồ {tabNumber}";
				return true;
			}
			Button innerBtn = target.m_button;
			if (innerBtn == null || innerBtn.onClick == null)
			{
				detail = $"tab Kho đồ {tabNumber} không có nút bấm";
				return false;
			}
			innerBtn.onClick.Invoke();
			detail = $"đã chuyển sang tab Kho đồ {tabNumber}";
			return true;
		}
		catch (Exception ex)
		{
			detail = "lỗi chọn tab Kho đồ: " + ex.Message;
			return false;
		}
	}

	internal static bool EnsureHeroInventoryTab(UI_Hero hero, bool loud)
	{
		try
		{
			if (hero == null || !hero.gameObject.activeInHierarchy)
			{
				return false;
			}
			if (hero.ui_Inventory != null && hero.ui_Inventory.activeInHierarchy)
			{
				return true;
			}
			if (hero.button_Bag != null)
			{
				Click(hero.button_Bag, "chuyển về tab Túi đồ", loud);
			}
			return false;
		}
		catch
		{
			return true;
		}
	}

	internal static bool TrySelectMaterialStash(UI_RemakeStash stash, EMaterialType targetType, out bool alreadySelected, out string detail)
	{
		alreadySelected = false;
		detail = null;
		try
		{
			if (stash == null || !stash.gameObject.activeInHierarchy)
			{
				detail = "Kho đồ chưa mở";
				return false;
			}
			UI_MaterialStash matStash = stash._materialStash;
			bool matPanelOpen = matStash != null && matStash.gameObject.activeInHierarchy;
			if (!matPanelOpen)
			{
				StashTabButton matBtn = stash._materialStashTabButton;
				if (matBtn == null || matBtn.m_button == null || matBtn.m_button.onClick == null)
				{
					detail = "không tìm thấy nút Kho Nguyên Liệu";
					return false;
				}
				matBtn.m_button.onClick.Invoke();
				detail = "đã bấm mở Kho Nguyên Liệu";
				return true;
			}
			if (matStash._purchaseDimObject != null && matStash._purchaseDimObject.activeInHierarchy)
			{
				detail = "Kho Nguyên Liệu chưa mở khóa DLC";
				return false;
			}
			Il2CppReferenceArray<MaterialStashTypeTab> tabs = matStash._typeTabs;
			if (tabs == null || tabs.Length == 0)
			{
				alreadySelected = true;
				detail = "Kho Nguyên Liệu đã mở";
				return true;
			}
			MaterialStashTypeTab targetTab = null;
			for (int i = 0; i < tabs.Length; i++)
			{
				MaterialStashTypeTab t = tabs[i];
				if (t != null && t._materialType == targetType)
				{
					targetTab = t;
					break;
				}
			}
			if (targetTab == null)
			{
				alreadySelected = true;
				detail = $"Kho Nguyên Liệu đã mở (không cần chuyển tab {targetType})";
				return true;
			}
			bool isSelected = targetTab._backGroundImage != null && targetTab._selectedSprite != null && targetTab._backGroundImage.sprite == targetTab._selectedSprite;
			if (isSelected)
			{
				alreadySelected = true;
				detail = $"đang ở Kho Nguyên Liệu ({targetType})";
				return true;
			}
			if (targetTab._button != null && targetTab._button.onClick != null)
			{
				targetTab._button.onClick.Invoke();
				detail = $"đã chuyển Kho Nguyên Liệu sang mục {targetType}";
				return true;
			}
			alreadySelected = true;
			return true;
		}
		catch (Exception ex)
		{
			detail = "lỗi mở Kho Nguyên Liệu: " + ex.Message;
			return false;
		}
	}

	internal static bool TryMoveItemToMaterialStash(InventorySlot slot, out string detail)
	{
		detail = null;
		try
		{
			Resolve();
			if (!CanMoveItemsToCube)
			{
				detail = "API chuyển vật phẩm không khả dụng";
				return false;
			}
			if (slot == null || !slot.gameObject.activeInHierarchy)
			{
				detail = "ô túi đồ trống hoặc đang ẩn";
				return false;
			}
			SlotInteractionManager slotInteractionManager = UnityEngine.Object.FindObjectOfType<SlotInteractionManager>(includeInactive: true);
			if (slotInteractionManager == null)
			{
				detail = "không tìm thấy SlotInteractionManager";
				return false;
			}
			object obj = SlotRef(slot);
			if (obj == null)
			{
				detail = "không bọc được ô túi đồ";
				return false;
			}
			SlotActionContext slotActionContext;
			if (_mBuildSlotContext != null)
			{
				slotActionContext = (SlotActionContext)_mBuildSlotContext.Invoke(slotInteractionManager, new object[3] { obj, false, 0uL });
			}
			else
			{
				slotActionContext = new SlotActionContext();
				slotActionContext.SlotType = ESlotType.INVENTORY;
				slotActionContext.SlotIndex = slot.index;
			}
			slotActionContext.IsRightClick = true;
			slotActionContext.IsJustHover = false;
			SlotActionResult slotActionResult = new SlotActionResult
			{
				Action = ESlotAction.MoveToMaterialStash,
				DestinationSlotType = ESlotType.MATERIALSTASH,
				AllowTabSwitch = true
			};
			_mExecuteSlotAction.Invoke(slotInteractionManager, new object[3] { slotActionResult, obj, slotActionContext });
			detail = "MoveToMaterialStash -> MATERIALSTASH";
			return true;
		}
		catch (Exception ex)
		{
			Exception baseException = ex.GetBaseException();
			detail = $"MoveToMaterialStash lỗi ({baseException.GetType().Name}: {baseException.Message})";
			return false;
		}
	}

	private static void ResolveSaveHolder()
	{
		_saveHolderType = null;
		_pPlayerSave = null;
		_playerSaveCandidates = Array.Empty<PropertyInfo>();
		Type[] array = AssemblyTypes();
		foreach (Type type in array)
		{
			if (type == null || !typeof(MonoBehaviour).IsAssignableFrom(type))
			{
				continue;
			}
			bool flag = false;
			PropertyInfo[] properties = type.GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			for (int j = 0; j < properties.Length; j++)
			{
				if (properties[j].PropertyType == typeof(PlayerSaveData))
				{
					flag = true;
					break;
				}
			}
			if (flag)
			{
				_saveHolderType = type;
				_playerSaveCandidates = Array.FindAll(type.GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic), (PropertyInfo p) => p.PropertyType == typeof(PlayerSaveData));
				_pPlayerSave = ((_playerSaveCandidates.Length != 0) ? _playerSaveCandidates[0] : null);
				break;
			}
		}
	}

	private static void ResolveStageCache()
	{
		_stageCacheType = null;
		_pNodeStageCache = null;
		_pCacheStageInfo = null;
		PropertyInfo property = typeof(TryStageEnterTryResult).GetProperty("NextStageCache", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		_stageCacheType = ((property != null) ? property.PropertyType : null);
		if (!(_stageCacheType == null))
		{
			_pNodeStageCache = FirstPropNamed(typeof(StageNode), _stageCacheType.Name);
			_pCacheStageInfo = OnlyProp(_stageCacheType, typeof(StageInfoData), readOnly: false);
		}
	}

	private static CommonSaveData CommonSave()
	{
		try
		{
			if (_commonSave != null)
			{
				return _commonSave;
			}
			Resolve();
			object obj = WrapFirstLoaded(_saveHolderType, ref _saveHolderInstance);
			if (obj == null || _pPlayerSave == null)
			{
				return null;
			}
			PropertyInfo[] array = ((_playerSaveCandidates.Length != 0) ? _playerSaveCandidates : new PropertyInfo[1] { _pPlayerSave });
			CommonSaveData commonSaveData = null;
			PropertyInfo propertyInfo = null;
			PropertyInfo[] array2 = array;
			foreach (PropertyInfo propertyInfo2 in array2)
			{
				if (propertyInfo2 == null)
				{
					continue;
				}
				try
				{
					CommonSaveData commonSaveData2 = ((propertyInfo2.GetValue(obj) is PlayerSaveData playerSaveData) ? playerSaveData.commonSaveData : null);
					if (commonSaveData2 != null)
					{
						if (commonSaveData == null)
						{
							commonSaveData = commonSaveData2;
							propertyInfo = propertyInfo2;
						}
						if (commonSaveData2.maxCompletedStage > 0)
						{
							_pPlayerSave = propertyInfo2;
							_commonSave = commonSaveData2;
							return _commonSave;
						}
					}
				}
				catch
				{
				}
			}
			if (propertyInfo != null)
			{
				_pPlayerSave = propertyInfo;
			}
			if (array.Length <= 1)
			{
				_commonSave = commonSaveData;
			}
			return commonSaveData;
		}
		catch
		{
			_saveHolderInstance = null;
			_commonSave = null;
			return null;
		}
	}

	internal static int MaxCompletedStage()
	{
		return ReadSave((CommonSaveData save) => save.maxCompletedStage);
	}

	internal static int CurrentStageKey()
	{
		return ReadSave((CommonSaveData save) => save.currentStageKey);
	}

	private static int ReadSave(Func<CommonSaveData, int> read)
	{
		CommonSaveData commonSaveData = CommonSave();
		if (commonSaveData == null)
		{
			return -1;
		}
		try
		{
			return read(commonSaveData);
		}
		catch
		{
			_saveHolderInstance = null;
			_commonSave = null;
			return -1;
		}
	}

	internal static int ItemCount(int itemKey)
	{
		try
		{
			Resolve();
			if (_mItemCount == null || itemKey <= 0)
			{
				return -1;
			}
			if (_inventory == null)
			{
				_inventory = UnityEngine.Object.FindObjectOfType<LocalInventoryManager>(includeInactive: true);
			}
			if (_inventory == null)
			{
				return -1;
			}
			return (int)_mItemCount.Invoke(_inventory, new object[1] { itemKey });
		}
		catch
		{
			_inventory = null;
			return -1;
		}
	}

	internal static StageInfoData StageInfoOfNode(StageNode node)
	{
		try
		{
			Resolve();
			if (node == null || _pNodeStageCache == null || _pCacheStageInfo == null)
			{
				return null;
			}
			object value = _pNodeStageCache.GetValue(node);
			return (value != null) ? (_pCacheStageInfo.GetValue(value) as StageInfoData) : null;
		}
		catch
		{
			return null;
		}
	}

	internal static bool ClickButton(Button button, string name, bool loud)
	{
		bool isEnabled;
		if (button == null)
		{
			ManualLogSource logger = AutoSynthPlugin.Logger;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(6, 1, out isEnabled);
			if (isEnabled)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(name);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(": null");
			}
			logger.LogWarning(bepInExWarningLogInterpolatedStringHandler);
			return false;
		}
		if (!button.gameObject.activeInHierarchy)
		{
			if (loud)
			{
				ManualLogSource logger2 = AutoSynthPlugin.Logger;
				BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(19, 1, out isEnabled);
				if (isEnabled)
				{
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(name);
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral(": inactive, skipped");
				}
				logger2.LogInfo(bepInExInfoLogInterpolatedStringHandler);
			}
			return false;
		}
		if (!button.interactable)
		{
			if (loud)
			{
				ManualLogSource logger3 = AutoSynthPlugin.Logger;
				BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(27, 1, out isEnabled);
				if (isEnabled)
				{
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(name);
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral(": not interactable, skipped");
				}
				logger3.LogInfo(bepInExInfoLogInterpolatedStringHandler);
			}
			return false;
		}
		bool isEnabled2;
		try
		{
			if (button.onClick == null)
			{
				ManualLogSource logger4 = AutoSynthPlugin.Logger;
				BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(12, 1, out isEnabled);
				if (isEnabled)
				{
					bepInExWarningLogInterpolatedStringHandler.AppendFormatted(name);
					bepInExWarningLogInterpolatedStringHandler.AppendLiteral(": no onClick");
				}
				logger4.LogWarning(bepInExWarningLogInterpolatedStringHandler);
				return false;
			}
			button.onClick.Invoke();
			if (loud)
			{
				ManualLogSource logger5 = AutoSynthPlugin.Logger;
				BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(8, 1, out isEnabled2);
				if (isEnabled2)
				{
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral("clicked ");
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(name);
				}
				logger5.LogInfo(bepInExInfoLogInterpolatedStringHandler);
			}
			return true;
		}
		catch (Exception ex)
		{
			ManualLogSource logger6 = AutoSynthPlugin.Logger;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(23, 3, out isEnabled2);
			if (isEnabled2)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(name);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(": game click threw (");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(ex.GetType().Name);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(": ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(ex.Message);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(")");
			}
			logger6.LogWarning(bepInExWarningLogInterpolatedStringHandler);
			return false;
		}
	}

	internal static Il2CppSystem.Collections.Generic.List<StageInfoData> StageInfoList()
	{
		Resolve();
		if (_dbType == null || _pStageInfoData == null)
		{
			return null;
		}
		object obj = DbInstance();
		if (obj == null)
		{
			return null;
		}
		return _pStageInfoData.GetValue(obj) as Il2CppSystem.Collections.Generic.List<StageInfoData>;
	}

	internal static Il2CppSystem.Collections.Generic.List<ItemInfoData> ItemInfoList()
	{
		Resolve();
		if (_dbType == null || _pItemInfoData == null)
		{
			return null;
		}
		object obj = DbInstance();
		if (obj == null)
		{
			return null;
		}
		return _pItemInfoData.GetValue(obj) as Il2CppSystem.Collections.Generic.List<ItemInfoData>;
	}

	internal static RuneLevelInfoData LookupRuneLevelInfo(int runeKey, int level)
	{
		try
		{
			Resolve();
			if (_mRuneLevelInfo == null || _mRuneLevelInfo.Length == 0)
			{
				return null;
			}
			object obj = DbInstance();
			if (obj == null)
			{
				return null;
			}
			object[] parameters = new object[2] { runeKey, level };
			MethodInfo mRuneLevelInfoLearned = _mRuneLevelInfoLearned;
			if (mRuneLevelInfoLearned != null)
			{
				try
				{
					if (mRuneLevelInfoLearned.Invoke(obj, parameters) is RuneLevelInfoData result)
					{
						return result;
					}
				}
				catch
				{
					_mRuneLevelInfoLearned = null;
					_dbInstance = null;
					obj = DbInstance();
					if (obj == null)
					{
						return null;
					}
				}
			}
			MethodInfo[] mRuneLevelInfo = _mRuneLevelInfo;
			foreach (MethodInfo methodInfo in mRuneLevelInfo)
			{
				try
				{
					if (methodInfo.Invoke(obj, parameters) is RuneLevelInfoData result2)
					{
						_mRuneLevelInfoLearned = methodInfo;
						return result2;
					}
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
		return null;
	}

	internal static int RuneCostAt(int runeKey, int level)
	{
		if (level < 0)
		{
			return -1;
		}
		long key = ((long)runeKey << 20) | (uint)(level & 0xFFFFF);
		if (_runeCostCache.TryGetValue(key, out var value))
		{
			return value;
		}
		int num = RuneLevelCost(LookupRuneLevelInfo(runeKey, level));
		if (num <= 0)
		{
			num = -1;
		}
		_runeCostCache[key] = num;
		return num;
	}

	internal static string HeroGoldText()
	{
		try
		{
			if (_uiHero == null)
			{
				UIManager uIManager = UnityEngine.Object.FindObjectOfType<UIManager>(includeInactive: true);
				_uiHero = ((uIManager != null) ? uIManager.Ui_Hero : null);
			}
			TextMeshProUGUI textMeshProUGUI = ((_uiHero != null) ? _uiHero.text_gold : null);
			return (textMeshProUGUI != null) ? textMeshProUGUI.text : null;
		}
		catch
		{
			return null;
		}
	}
}

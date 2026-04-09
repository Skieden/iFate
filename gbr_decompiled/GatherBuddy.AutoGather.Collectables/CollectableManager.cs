using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Game;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Inventory;
using Dalamud.Plugin.Services;
using ElliLib.Log;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GatherBuddy.AutoGather.Collectables.Data;
using GatherBuddy.Automation;
using GatherBuddy.Config;
using GatherBuddy.Helpers;
using GatherBuddy.Plugin;
using GatherBuddy.SeFunctions;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace GatherBuddy.AutoGather.Collectables;

public class CollectableManager : IDisposable
{
	private readonly Configuration _config;

	private readonly IFramework _framework;

	private readonly ICondition _condition;

	private readonly CollectableWindowHandler _windowHandler;

	private readonly ScripShopWindowHandler _scripShopWindowHandler;

	private readonly TaskManager _taskManager;

	private CollectableState _state;

	private Queue<(uint itemId, string name, int count, int jobId)> _turnInQueue = new Queue<(uint, string, int, int)>();

	private uint _currentItemId;

	private string? _currentItemName;

	private int _currentJobId = -1;

	private DateTime _lastAction = DateTime.MinValue;

	private TimeSpan _actionDelay = TimeSpan.FromMilliseconds(500L);

	private int _phaseCounter;

	private DateTime _movementStartTime = DateTime.MinValue;

	private bool _teleportAttempted;

	private bool _lifestreamAttempted;

	private Queue<(uint itemId, string name, int remaining, int cost, int page, int subPage)> _purchaseQueue = new Queue<(uint, string, int, int, int, int)>();

	private int _currentPurchaseAmount;

	private bool _overcapInterrupted;

	private DateTime _overcapCheckStartTime = DateTime.MinValue;

	public bool IsRunning { get; private set; }

	public event Action? OnFinishCollecting;

	public event Action<string>? OnError;

	public CollectableManager(IFramework framework, ICondition condition, Configuration config)
	{
		_config = config;
		_framework = framework;
		_condition = condition;
		_windowHandler = new CollectableWindowHandler();
		_scripShopWindowHandler = new ScripShopWindowHandler();
		_taskManager = new TaskManager(framework);
		_taskManager.ShowDebug = false;
	}

	public void Start()
	{
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0064: Expected O, but got Unknown
		if (IsRunning)
		{
			GatherBuddy.Log.Debug("[CollectableManager] Already running");
			return;
		}
		if (!HasCollectables())
		{
			GatherBuddy.Log.Debug("[CollectableManager] No collectables found in inventory");
			return;
		}
		GatherBuddy.Log.Information("[CollectableManager] Starting collectable turn-in");
		IsRunning = true;
		_state = CollectableState.CheckingInventory;
		_framework.Update += new OnUpdateDelegate(OnUpdate);
	}

	public void Stop()
	{
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Expected O, but got Unknown
		if (IsRunning)
		{
			GatherBuddy.Log.Information("[CollectableManager] Stopping collectable turn-in");
			_framework.Update -= new OnUpdateDelegate(OnUpdate);
			_taskManager.Abort();
			IsRunning = false;
			_state = CollectableState.Idle;
			_turnInQueue.Clear();
			_purchaseQueue.Clear();
			_windowHandler.CloseWindow();
			_scripShopWindowHandler.CloseShop();
		}
	}

	private void OnUpdate(IFramework framework)
	{
		try
		{
			if (IsRunning)
			{
				switch (_state)
				{
				case CollectableState.CheckingInventory:
					CheckInventory();
					break;
				case CollectableState.MovingToShop:
					MoveToShop();
					break;
				case CollectableState.WaitingForArrival:
					WaitForArrival();
					break;
				case CollectableState.WaitingForShopWindow:
					WaitForShopWindow();
					break;
				case CollectableState.SelectingJob:
					SelectJob();
					break;
				case CollectableState.SelectingItem:
					SelectItem();
					break;
				case CollectableState.SubmittingItem:
					SubmitItem();
					break;
				case CollectableState.CheckingOvercapDialog:
					CheckOvercapDialog();
					break;
				case CollectableState.WaitingForSubmit:
					WaitForSubmit();
					break;
				case CollectableState.CheckingForMore:
					CheckForMore();
					break;
				case CollectableState.MovingToScripShop:
					MoveToScripShop();
					break;
				case CollectableState.WaitingForScripShopArrival:
					WaitForScripShopArrival();
					break;
				case CollectableState.WaitingForScripShopWindow:
					WaitForScripShopWindow();
					break;
				case CollectableState.SelectingScripShopPage:
					SelectScripShopPage();
					break;
				case CollectableState.SelectingScripShopSubPage:
					SelectScripShopSubPage();
					break;
				case CollectableState.SelectingScripShopItem:
					SelectScripShopItem();
					break;
				case CollectableState.PurchasingScripShopItem:
					PurchaseScripShopItem();
					break;
				case CollectableState.WaitingForPurchaseComplete:
					WaitForPurchaseComplete();
					break;
				case CollectableState.CheckingForMorePurchases:
					CheckForMorePurchases();
					break;
				case CollectableState.Completed:
					Complete();
					break;
				case CollectableState.Error:
					HandleError();
					break;
				}
			}
		}
		catch (Exception t)
		{
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(45, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[CollectableManager] Error in state machine: ");
				builder.AppendFormatted(t);
			}
			log.Error(builder);
			_state = CollectableState.Error;
		}
	}

	private void CheckInventory()
	{
		//IL_0148: Unknown result type (might be due to invalid IL or missing references)
		//IL_014d: Unknown result type (might be due to invalid IL or missing references)
		//IL_016e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0173: Unknown result type (might be due to invalid IL or missing references)
		SubrowExcelSheet<CollectablesShopItem> subrowExcelSheet = Dalamud.GameData.GetSubrowExcelSheet<CollectablesShopItem>((ClientLanguage?)null, (string)null);
		HashSet<uint> shopItemIds = ((subrowExcelSheet == null) ? new HashSet<uint>() : (from r in ((IEnumerable<SubrowCollection<CollectablesShopItem>>)subrowExcelSheet).SelectMany((SubrowCollection<CollectablesShopItem> s) => (IEnumerable<CollectablesShopItem>)(object)s)
			select ((CollectablesShopItem)(ref r)).Item.RowId).ToHashSet());
		ExcelSheet<FishParameter> excelSheet = Dalamud.GameData.GetExcelSheet<FishParameter>((ClientLanguage?)null, (string)null);
		HashSet<uint> hashSet = ((excelSheet == null) ? new HashSet<uint>() : ((IEnumerable<FishParameter>)excelSheet).Select(delegate(FishParameter f)
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			RowRef item2 = ((FishParameter)(ref f)).Item;
			return ((RowRef)(ref item2)).RowId;
		}).ToHashSet());
		List<IGrouping<uint, GameInventoryItem>> list = (from i in ItemHelper.GetCurrentInventoryItems()
			where ((GameInventoryItem)(ref i)).IsCollectable && shopItemIds.Contains(((GameInventoryItem)(ref i)).BaseItemId)
			group i by ((GameInventoryItem)(ref i)).BaseItemId).ToList();
		_turnInQueue.Clear();
		foreach (IGrouping<uint, GameInventoryItem> item3 in list)
		{
			uint key = item3.Key;
			int item = item3.Count();
			Item row = Dalamud.GameData.GetExcelSheet<Item>((ClientLanguage?)null, (string)null).GetRow(key);
			if (((Item)(ref row)).RowId != 0 && (!hashSet.Contains(key) || ((Item)(ref row)).AetherialReduce <= 0))
			{
				string text = ((object)((Item)(ref row)).Name/*cast due to .constrained prefix*/).ToString();
				int jobIdForItem = ItemJobResolver.GetJobIdForItem(text, Dalamud.GameData);
				if (jobIdForItem != -1)
				{
					_turnInQueue.Enqueue((key, text, item, jobIdForItem));
				}
			}
		}
		if (_turnInQueue.Count == 0)
		{
			GatherBuddy.Log.Information("[CollectableManager] No valid collectables to turn in");
			_state = CollectableState.Completed;
			return;
		}
		Logger log = GatherBuddy.Log;
		bool isEnabled;
		Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(63, 1, log, out isEnabled);
		if (isEnabled)
		{
			builder.AppendLiteral("[CollectableManager] Found ");
			builder.AppendFormatted(_turnInQueue.Count);
			builder.AppendLiteral(" unique collectable types to turn in");
		}
		log.Information(builder);
		_teleportAttempted = false;
		_lifestreamAttempted = false;
		_state = CollectableState.MovingToShop;
	}

	private void MoveToShop()
	{
		if (Dalamud.Conditions[(ConditionFlag)45] || Dalamud.Conditions[(ConditionFlag)51])
		{
			return;
		}
		CollectableShop preferredCollectableShop = _config.CollectableConfig.PreferredCollectableShop;
		Vector3 position = Player.Position;
		if (position == Vector3.Zero || preferredCollectableShop.Location == Vector3.Zero)
		{
			return;
		}
		float num = Vector3.Distance(position, preferredCollectableShop.Location);
		bool isEnabled;
		if (num <= 2f && Dalamud.ClientState.TerritoryType == preferredCollectableShop.TerritoryId)
		{
			_state = CollectableState.WaitingForShopWindow;
		}
		else if (Dalamud.ClientState.TerritoryType != preferredCollectableShop.TerritoryId && !_teleportAttempted)
		{
			Logger log = GatherBuddy.Log;
			Logger logger = log;
			Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(49, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[CollectableManager] Teleporting to ");
				builder.AppendFormatted(preferredCollectableShop.Name);
				builder.AppendLiteral(" (Aetheryte ");
				builder.AppendFormatted(preferredCollectableShop.AetheryteId);
				builder.AppendLiteral(")");
			}
			logger.Information(builder);
			if (Teleporter.Teleport(preferredCollectableShop.AetheryteId))
			{
				_teleportAttempted = true;
				_lastAction = DateTime.UtcNow;
				return;
			}
			log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(43, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[CollectableManager] Failed to teleport to ");
				builder2.AppendFormatted(preferredCollectableShop.Name);
			}
			logger2.Error(builder2);
			_state = CollectableState.Error;
		}
		else
		{
			if ((_teleportAttempted && Lifestream.Enabled && Lifestream.IsBusy()) || (_teleportAttempted && DateTime.UtcNow - _lastAction < TimeSpan.FromSeconds(3L)))
			{
				return;
			}
			if (preferredCollectableShop.IsLifestreamRequired && !_lifestreamAttempted && Lifestream.Enabled && num > 40f)
			{
				Logger log = GatherBuddy.Log;
				Logger logger3 = log;
				Logger.InformationInterpolatedStringHandler builder3 = new Logger.InformationInterpolatedStringHandler(39, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder3.AppendLiteral("[CollectableManager] Using Lifestream: ");
					builder3.AppendFormatted(preferredCollectableShop.LifestreamCommand);
				}
				logger3.Information(builder3);
				Lifestream.ExecuteCommand(preferredCollectableShop.LifestreamCommand);
				_lifestreamAttempted = true;
				_lastAction = DateTime.UtcNow;
			}
			else
			{
				if ((_lifestreamAttempted && Lifestream.IsBusy()) || Dalamud.Conditions[(ConditionFlag)45] || Dalamud.Conditions[(ConditionFlag)51] || position == Vector3.Zero)
				{
					return;
				}
				if (Lifestream.Enabled && Lifestream.IsBusy())
				{
					GatherBuddy.Log.Debug("[CollectableManager] Lifestream is busy, waiting...");
				}
				else
				{
					if (Dalamud.ClientState.TerritoryType != preferredCollectableShop.TerritoryId)
					{
						return;
					}
					double totalSeconds = (DateTime.UtcNow - _lastAction).TotalSeconds;
					Logger log;
					if (!(totalSeconds <= 5.0))
					{
						log = GatherBuddy.Log;
						Logger logger4 = log;
						Logger.InformationInterpolatedStringHandler builder4 = new Logger.InformationInterpolatedStringHandler(44, 1, log, out isEnabled);
						if (isEnabled)
						{
							builder4.AppendLiteral("[CollectableManager] Starting navigation to ");
							builder4.AppendFormatted(preferredCollectableShop.Name);
						}
						logger4.Information(builder4);
						try
						{
							VNavmesh.SimpleMove.PathfindAndMoveTo(preferredCollectableShop.Location, arg2: false);
							_movementStartTime = DateTime.UtcNow;
							_state = CollectableState.WaitingForArrival;
							return;
						}
						catch (Exception ex)
						{
							log = GatherBuddy.Log;
							Logger logger5 = log;
							Logger.ErrorInterpolatedStringHandler builder5 = new Logger.ErrorInterpolatedStringHandler(39, 1, log, out isEnabled);
							if (isEnabled)
							{
								builder5.AppendLiteral("[CollectableManager] Navigation error: ");
								builder5.AppendFormatted(ex.Message);
							}
							logger5.Error(builder5);
							return;
						}
					}
					log = GatherBuddy.Log;
					Logger logger6 = log;
					Logger.DebugInterpolatedStringHandler builder6 = new Logger.DebugInterpolatedStringHandler(48, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder6.AppendLiteral("[CollectableManager] Waiting ");
						builder6.AppendFormatted(5.0 - totalSeconds, "F1");
						builder6.AppendLiteral("s before pathing...");
					}
					logger6.Debug(builder6);
				}
			}
		}
	}

	private void WaitForArrival()
	{
		CollectableShop preferredCollectableShop = _config.CollectableConfig.PreferredCollectableShop;
		Vector3 position = Player.Position;
		if (Dalamud.ClientState.TerritoryType != preferredCollectableShop.TerritoryId)
		{
			_state = CollectableState.MovingToShop;
		}
		else
		{
			if (position == Vector3.Zero)
			{
				return;
			}
			float num = Vector3.Distance(position, preferredCollectableShop.Location);
			bool isEnabled;
			if (num <= 2f)
			{
				VNavmesh.Path.Stop();
				_state = CollectableState.WaitingForShopWindow;
			}
			else if (DateTime.UtcNow - _movementStartTime > TimeSpan.FromSeconds(60L))
			{
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(53, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[CollectableManager] Navigation timeout, still ");
					builder.AppendFormatted(num, "F1");
					builder.AppendLiteral("m away");
				}
				logger.Error(builder);
				VNavmesh.Path.Stop();
				_state = CollectableState.Error;
			}
			else
			{
				if (!(DateTime.UtcNow - _lastAction > TimeSpan.FromMilliseconds(500L)))
				{
					return;
				}
				try
				{
					if (!VNavmesh.Path.IsRunning())
					{
						VNavmesh.SimpleMove.PathfindAndMoveTo(preferredCollectableShop.Location, arg2: false);
					}
				}
				catch (Exception ex)
				{
					Logger log = GatherBuddy.Log;
					Logger logger2 = log;
					Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(39, 1, log, out isEnabled);
					if (isEnabled)
					{
						builder2.AppendLiteral("[CollectableManager] Navigation error: ");
						builder2.AppendFormatted(ex.Message);
					}
					logger2.Error(builder2);
				}
				_lastAction = DateTime.UtcNow;
			}
		}
	}

	private void WaitForShopWindow()
	{
		if (!_windowHandler.IsReady)
		{
			if (!_taskManager.IsBusy)
			{
				CollectableShop shop = _config.CollectableConfig.PreferredCollectableShop;
				IGameObject val = ((IEnumerable<IGameObject>)Dalamud.Objects).FirstOrDefault((Func<IGameObject, bool>)((IGameObject a) => a.BaseId == shop.NpcId));
				if (val != null)
				{
					EnqueueNpcInteraction(val);
				}
			}
		}
		else
		{
			_state = CollectableState.SelectingJob;
			_lastAction = DateTime.MinValue;
		}
	}

	private unsafe void EnqueueNpcInteraction(IGameObject gameObject)
	{
		TargetSystem* targetSystem = TargetSystem.Instance();
		if (targetSystem == null)
		{
			return;
		}
		_taskManager.Enqueue(delegate
		{
			((TargetSystem)targetSystem).OpenObjectInteraction((GameObject*)gameObject.Address);
		});
		_taskManager.Enqueue(() => _condition[(ConditionFlag)32] || _windowHandler.IsReady, 500);
		_taskManager.Enqueue(delegate
		{
			if (!_condition[(ConditionFlag)32] && !_windowHandler.IsReady)
			{
				((TargetSystem)targetSystem).OpenObjectInteraction((GameObject*)gameObject.Address);
			}
		});
		_taskManager.Enqueue(() => _condition[(ConditionFlag)32] || _windowHandler.IsReady, 500);
	}

	private void SelectJob()
	{
		if (DateTime.UtcNow - _lastAction < _actionDelay)
		{
			return;
		}
		if (_turnInQueue.Count == 0)
		{
			_state = CollectableState.Completed;
			return;
		}
		(uint, string, int, int) tuple = _turnInQueue.Peek();
		if (_currentJobId != tuple.Item4)
		{
			_windowHandler.SelectJob((uint)tuple.Item4);
			_currentJobId = tuple.Item4;
			_lastAction = DateTime.UtcNow;
			_phaseCounter = 0;
		}
		_state = CollectableState.SelectingItem;
	}

	private void SelectItem()
	{
		if (!(DateTime.UtcNow - _lastAction < _actionDelay))
		{
			(uint, string, int, int) tuple = _turnInQueue.Peek();
			if (_currentItemId != tuple.Item1)
			{
				_windowHandler.SelectItemById(tuple.Item1);
				_currentItemId = tuple.Item1;
				_currentItemName = tuple.Item2;
				_lastAction = DateTime.UtcNow;
			}
			else
			{
				_state = CollectableState.SubmittingItem;
			}
		}
	}

	private void SubmitItem()
	{
		if (!(DateTime.UtcNow - _lastAction < _actionDelay))
		{
			_windowHandler.SubmitItem();
			_lastAction = DateTime.UtcNow;
			_overcapCheckStartTime = DateTime.UtcNow;
			_state = CollectableState.CheckingOvercapDialog;
		}
	}

	private unsafe void CheckOvercapDialog()
	{
		if (GenericHelpers.TryGetAddonByName<AddonSelectYesno>("SelectYesno", out AddonSelectYesno* addon) && GenericHelpers.IsAddonReady((AtkUnitBase*)addon))
		{
			GatherBuddy.Log.Information("[CollectableManager] Scrip overcap detected, declining turn-in and moving to scrip shop");
			Callback.Fire((AtkUnitBase*)addon, true, 1);
			_lastAction = DateTime.UtcNow;
			_overcapInterrupted = true;
			_windowHandler.CloseWindow();
			if (_config.CollectableConfig.BuyAfterEachCollect && _config.CollectableConfig.ScripShopItems.Count > 0)
			{
				GatherBuddy.Log.Information("[CollectableManager] Moving to scrip shop to spend scrips");
				PreparePurchaseQueue();
				if (_purchaseQueue.Count == 0)
				{
					GatherBuddy.Log.Error("[CollectableManager] Scrip overcap detected but no items to purchase. Disabling auto-turnin.");
					_config.CollectableConfig.AutoTurnInCollectables = false;
					Communicator.PrintError("Scrip overcap detected but no scrip shop items need purchasing. Auto-turnin has been disabled. Please configure scrip shop items or spend scrips manually.");
					_state = CollectableState.Completed;
				}
				else
				{
					_state = CollectableState.MovingToScripShop;
				}
			}
			else
			{
				GatherBuddy.Log.Error("[CollectableManager] Scrip overcap but no scrip shop configuration. Disabling auto-turnin.");
				_config.CollectableConfig.AutoTurnInCollectables = false;
				Communicator.PrintError("Scrip overcap detected but scrip shopping is not configured. Auto-turnin has been disabled. Please enable scrip shopping and configure items to purchase.");
				_state = CollectableState.Completed;
			}
		}
		else if (DateTime.UtcNow - _overcapCheckStartTime > TimeSpan.FromMilliseconds(500L))
		{
			_state = CollectableState.WaitingForSubmit;
		}
	}

	private void WaitForSubmit()
	{
		if (!(DateTime.UtcNow - _lastAction < _actionDelay))
		{
			(uint, string, int, int) tuple = _turnInQueue.Peek();
			int num = tuple.Item3 - 1;
			_turnInQueue.Dequeue();
			if (num > 0)
			{
				_turnInQueue = new Queue<(uint, string, int, int)>(new(uint, string, int, int)[1] { (tuple.Item1, tuple.Item2, num, tuple.Item4) }.Concat(_turnInQueue));
			}
			else
			{
				_currentItemId = 0u;
				_currentItemName = null;
			}
			_state = CollectableState.CheckingForMore;
			_lastAction = DateTime.UtcNow;
		}
	}

	private void CheckForMore()
	{
		if (!(DateTime.UtcNow - _lastAction < _actionDelay))
		{
			if (_turnInQueue.Count > 0)
			{
				_state = CollectableState.SelectingJob;
			}
			else if (_config.CollectableConfig.BuyAfterEachCollect && _config.CollectableConfig.ScripShopItems.Count > 0)
			{
				GatherBuddy.Log.Information("[CollectableManager] Turn-ins complete, moving to scrip shop purchases");
				_windowHandler.CloseWindow();
				PreparePurchaseQueue();
				_state = CollectableState.MovingToScripShop;
			}
			else
			{
				_state = CollectableState.Completed;
			}
		}
	}

	private void Complete()
	{
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Expected O, but got Unknown
		GatherBuddy.Log.Information("[CollectableManager] Completed all turn-ins");
		_windowHandler.CloseWindow();
		_framework.Update -= new OnUpdateDelegate(OnUpdate);
		IsRunning = false;
		_state = CollectableState.Idle;
		this.OnFinishCollecting?.Invoke();
	}

	private void HandleError()
	{
		GatherBuddy.Log.Error("[CollectableManager] Error state reached");
		this.OnError?.Invoke("An error occurred during collectable turn-in");
		Stop();
	}

	private bool HasCollectables()
	{
		return ItemHelper.GetCurrentInventoryItems().Any((GameInventoryItem i) => ((GameInventoryItem)(ref i)).IsCollectable);
	}

	private void PreparePurchaseQueue()
	{
		_purchaseQueue.Clear();
		List<GameInventoryItem> currentInventoryItems = ItemHelper.GetCurrentInventoryItems();
		foreach (ItemToPurchase item in _config.CollectableConfig.ScripShopItems)
		{
			if (item.Item == null)
			{
				continue;
			}
			bool isEnabled;
			if (item.Item.Page < 3)
			{
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.WarningInterpolatedStringHandler builder = new Logger.WarningInterpolatedStringHandler(58, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[CollectableManager] Skipping crafter scrip item: ");
					builder.AppendFormatted(item.Name);
					builder.AppendLiteral(" (Page=");
					builder.AppendFormatted(item.Item.Page);
					builder.AppendLiteral(")");
				}
				logger.Warning(builder);
				continue;
			}
			int num = currentInventoryItems.Where((GameInventoryItem x) => ((GameInventoryItem)(ref x)).BaseItemId == item.Item.ItemId).Sum((GameInventoryItem x) => ((GameInventoryItem)(ref x)).Quantity);
			int num2 = item.Quantity - num;
			if (num2 > 0)
			{
				Logger log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(52, 4, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("[CollectableManager] ");
					builder2.AppendFormatted(item.Name);
					builder2.AppendLiteral(": Target=");
					builder2.AppendFormatted(item.Quantity);
					builder2.AppendLiteral(", Current=");
					builder2.AppendFormatted(num);
					builder2.AppendLiteral(", Remaining=");
					builder2.AppendFormatted(num2);
				}
				logger2.Debug(builder2);
				_purchaseQueue.Enqueue((item.Item.ItemId, item.Name, num2, (int)item.Item.ItemCost, item.Item.Page, item.Item.SubPage));
			}
		}
	}

	private void MoveToScripShop()
	{
		if (_purchaseQueue.Count == 0)
		{
			_state = CollectableState.Completed;
			return;
		}
		CollectableShop preferredCollectableShop = _config.CollectableConfig.PreferredCollectableShop;
		Vector3 position = Player.Position;
		if (position == Vector3.Zero || preferredCollectableShop.ScripShopLocation == Vector3.Zero)
		{
			return;
		}
		if (Vector3.Distance(position, preferredCollectableShop.ScripShopLocation) <= 0.4f)
		{
			VNavmesh.Path.Stop();
			_state = CollectableState.WaitingForScripShopWindow;
		}
		else
		{
			if (!(DateTime.UtcNow - _lastAction > TimeSpan.FromMilliseconds(200L)))
			{
				return;
			}
			try
			{
				if (!VNavmesh.Path.IsRunning())
				{
					VNavmesh.SimpleMove.PathfindAndMoveTo(preferredCollectableShop.ScripShopLocation, arg2: false);
					_movementStartTime = DateTime.UtcNow;
				}
			}
			catch (Exception ex)
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(39, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[CollectableManager] Navigation error: ");
					builder.AppendFormatted(ex.Message);
				}
				log.Error(builder);
			}
			_lastAction = DateTime.UtcNow;
			_state = CollectableState.WaitingForScripShopArrival;
		}
	}

	private void WaitForScripShopArrival()
	{
		CollectableShop preferredCollectableShop = _config.CollectableConfig.PreferredCollectableShop;
		Vector3 position = Player.Position;
		if (position == Vector3.Zero)
		{
			return;
		}
		if (Vector3.Distance(position, preferredCollectableShop.ScripShopLocation) <= 0.4f)
		{
			VNavmesh.Path.Stop();
			_state = CollectableState.WaitingForScripShopWindow;
		}
		else if (DateTime.UtcNow - _movementStartTime > TimeSpan.FromSeconds(30L))
		{
			GatherBuddy.Log.Error("[CollectableManager] Scrip shop navigation timeout");
			_state = CollectableState.Error;
		}
		else
		{
			if (!(DateTime.UtcNow - _lastAction > TimeSpan.FromMilliseconds(200L)))
			{
				return;
			}
			try
			{
				if (!VNavmesh.Path.IsRunning())
				{
					VNavmesh.SimpleMove.PathfindAndMoveTo(preferredCollectableShop.ScripShopLocation, arg2: false);
				}
			}
			catch (Exception ex)
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(39, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[CollectableManager] Navigation error: ");
					builder.AppendFormatted(ex.Message);
				}
				log.Error(builder);
			}
			_lastAction = DateTime.UtcNow;
		}
	}

	private void WaitForScripShopWindow()
	{
		if (!_scripShopWindowHandler.IsReady)
		{
			if (_taskManager.IsBusy)
			{
				return;
			}
			CollectableShop shop = _config.CollectableConfig.PreferredCollectableShop;
			IGameObject val = ((IEnumerable<IGameObject>)Dalamud.Objects).FirstOrDefault((Func<IGameObject, bool>)((IGameObject a) => a.BaseId == shop.ScripShopNpcId));
			bool isEnabled;
			Logger log;
			if (val == null)
			{
				log = GatherBuddy.Log;
				Logger logger = log;
				Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(57, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[CollectableManager] Scrip NPC ");
					builder.AppendFormatted(shop.ScripShopNpcId);
					builder.AppendLiteral(" not found in object table");
				}
				logger.Debug(builder);
				return;
			}
			log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(42, 2, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[CollectableManager] Found scrip NPC: ");
				builder2.AppendFormatted(val.Name.TextValue);
				builder2.AppendLiteral(" at ");
				builder2.AppendFormatted(val.Position);
			}
			logger2.Debug(builder2);
			EnqueueScripShopNpcInteraction(val);
		}
		else
		{
			_state = CollectableState.SelectingScripShopPage;
			_lastAction = DateTime.MinValue;
		}
	}

	private unsafe void EnqueueScripShopNpcInteraction(IGameObject gameObject)
	{
		TargetSystem* targetSystem = TargetSystem.Instance();
		if (targetSystem != null)
		{
			_taskManager.Enqueue(delegate
			{
				VNavmesh.Path.Stop();
				((TargetSystem)targetSystem).Target = (GameObject*)gameObject.Address;
				((TargetSystem)targetSystem).OpenObjectInteraction((GameObject*)gameObject.Address);
			});
			_taskManager.DelayNext(1000);
			_taskManager.Enqueue(delegate
			{
				_scripShopWindowHandler.OpenShop();
			});
			_taskManager.DelayNext(2000);
			_taskManager.Enqueue(() => _scripShopWindowHandler.IsReady, 10000);
		}
	}

	private void SelectScripShopPage()
	{
		if (!(DateTime.UtcNow - _lastAction < _actionDelay))
		{
			if (_purchaseQueue.Count == 0)
			{
				_state = CollectableState.Completed;
				return;
			}
			(uint, string, int, int, int, int) tuple = _purchaseQueue.Peek();
			_scripShopWindowHandler.SelectPage(tuple.Item5);
			_lastAction = DateTime.UtcNow;
			_state = CollectableState.SelectingScripShopSubPage;
		}
	}

	private void SelectScripShopSubPage()
	{
		if (!(DateTime.UtcNow - _lastAction < _actionDelay))
		{
			(uint, string, int, int, int, int) tuple = _purchaseQueue.Peek();
			_scripShopWindowHandler.SelectSubPage(tuple.Item6);
			_lastAction = DateTime.UtcNow;
			_state = CollectableState.SelectingScripShopItem;
		}
	}

	private void SelectScripShopItem()
	{
		if (DateTime.UtcNow - _lastAction < _actionDelay)
		{
			return;
		}
		(uint, string, int, int, int, int) tuple = _purchaseQueue.Peek();
		int scripCount = _scripShopWindowHandler.GetScripCount();
		int reserveScripAmount = _config.CollectableConfig.ReserveScripAmount;
		int num = Math.Max(0, scripCount - reserveScripAmount);
		int val = ((tuple.Item4 > 0) ? (num / tuple.Item4) : tuple.Item3);
		int num2 = Math.Min(tuple.Item3, Math.Min(val, 99));
		bool isEnabled;
		if (num2 <= 0)
		{
			if (reserveScripAmount > 0 && scripCount < reserveScripAmount + tuple.Item4)
			{
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.InformationInterpolatedStringHandler builder = new Logger.InformationInterpolatedStringHandler(102, 4, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[CollectableManager] Skipping purchase of ");
					builder.AppendFormatted(tuple.Item2);
					builder.AppendLiteral(" - would exceed scrip reserve (Current: ");
					builder.AppendFormatted(scripCount);
					builder.AppendLiteral(", Reserve: ");
					builder.AppendFormatted(reserveScripAmount);
					builder.AppendLiteral(", Cost: ");
					builder.AppendFormatted(tuple.Item4);
					builder.AppendLiteral(")");
				}
				logger.Information(builder);
			}
			_purchaseQueue.Dequeue();
			_state = CollectableState.CheckingForMorePurchases;
		}
		else if (!_scripShopWindowHandler.SelectItem(tuple.Item1, num2))
		{
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(43, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[CollectableManager] Failed to select item ");
				builder2.AppendFormatted(tuple.Item2);
			}
			logger2.Error(builder2);
			_purchaseQueue.Dequeue();
			_state = CollectableState.CheckingForMorePurchases;
		}
		else
		{
			_currentPurchaseAmount = num2;
			_lastAction = DateTime.UtcNow;
			_state = CollectableState.PurchasingScripShopItem;
		}
	}

	private void PurchaseScripShopItem()
	{
		if (!(DateTime.UtcNow - _lastAction < _actionDelay))
		{
			_scripShopWindowHandler.PurchaseItem();
			_lastAction = DateTime.UtcNow;
			_state = CollectableState.WaitingForPurchaseComplete;
		}
	}

	private void WaitForPurchaseComplete()
	{
		if (!(DateTime.UtcNow - _lastAction < _actionDelay))
		{
			(uint, string, int, int, int, int) tuple = _purchaseQueue.Dequeue();
			int num = tuple.Item3 - _currentPurchaseAmount;
			Logger log = GatherBuddy.Log;
			bool isEnabled;
			Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(46, 3, log, out isEnabled);
			if (isEnabled)
			{
				builder.AppendLiteral("[CollectableManager] Purchased ");
				builder.AppendFormatted(_currentPurchaseAmount);
				builder.AppendLiteral("x ");
				builder.AppendFormatted(tuple.Item2);
				builder.AppendLiteral(", remaining: ");
				builder.AppendFormatted(num);
			}
			log.Debug(builder);
			if (num > 0)
			{
				_purchaseQueue.Enqueue((tuple.Item1, tuple.Item2, num, tuple.Item4, tuple.Item5, tuple.Item6));
			}
			_currentPurchaseAmount = 0;
			_lastAction = DateTime.UtcNow;
			_state = CollectableState.CheckingForMorePurchases;
		}
	}

	private void CheckForMorePurchases()
	{
		if (DateTime.UtcNow - _lastAction < _actionDelay)
		{
			return;
		}
		if (_purchaseQueue.Count > 0)
		{
			_state = CollectableState.SelectingScripShopPage;
			return;
		}
		GatherBuddy.Log.Information("[CollectableManager] Completed all purchases");
		_scripShopWindowHandler.CloseShop();
		if (_overcapInterrupted && HasCollectables())
		{
			GatherBuddy.Log.Information("[CollectableManager] Collectables still exist after scrip purchases, resuming turn-ins");
			_overcapInterrupted = false;
			_teleportAttempted = false;
			_lifestreamAttempted = false;
			_lastAction = DateTime.UtcNow + TimeSpan.FromSeconds(1L);
			_state = CollectableState.CheckingInventory;
		}
		else
		{
			_state = CollectableState.Completed;
		}
	}

	public void Dispose()
	{
		Stop();
	}
}

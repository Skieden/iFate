using System.Collections.Generic;
using System.Numerics;
using ElliLib.Log;
using GatherBuddy.AutoGather.Collectables;
using GatherBuddy.AutoGather.Collectables.Data;

namespace GatherBuddy.Config;

public class CollectableConfig
{
	private CollectableShop? _preferredCollectableShop;

	public bool AutoTurnInCollectables { get; set; }

	public bool BuyAfterEachCollect { get; set; }

	public bool UseInventoryFullThreshold { get; set; }

	public int CollectableInventoryThreshold { get; set; } = 100;

	public int InventoryFullThreshold { get; set; } = 140;

	public int ReserveScripAmount { get; set; }

	public CollectableShop PreferredCollectableShop
	{
		get
		{
			if (_preferredCollectableShop == null || string.IsNullOrEmpty(_preferredCollectableShop.Name) || _preferredCollectableShop.Location == Vector3.Zero)
			{
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				bool isEnabled;
				Logger.DebugInterpolatedStringHandler builder = new Logger.DebugInterpolatedStringHandler(81, 3, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[CollectableConfig] Initializing shop - was null: ");
					builder.AppendFormatted(_preferredCollectableShop == null);
					builder.AppendLiteral(", name empty: ");
					builder.AppendFormatted(string.IsNullOrEmpty(_preferredCollectableShop?.Name));
					builder.AppendLiteral(", location zero: ");
					builder.AppendFormatted(_preferredCollectableShop?.Location == Vector3.Zero);
				}
				logger.Debug(builder);
				_preferredCollectableShop = CollectableNpcLocations.GetDefaultShop();
				log = GatherBuddy.Log;
				Logger logger2 = log;
				Logger.DebugInterpolatedStringHandler builder2 = new Logger.DebugInterpolatedStringHandler(32, 2, log, out isEnabled);
				if (isEnabled)
				{
					builder2.AppendLiteral("[CollectableConfig] Set to: ");
					builder2.AppendFormatted(_preferredCollectableShop.Name);
					builder2.AppendLiteral(" at ");
					builder2.AppendFormatted(_preferredCollectableShop.Location);
				}
				logger2.Debug(builder2);
			}
			return _preferredCollectableShop;
		}
		set
		{
			_preferredCollectableShop = value;
		}
	}

	public List<ItemToPurchase> ScripShopItems { get; set; } = new List<ItemToPurchase>();
}

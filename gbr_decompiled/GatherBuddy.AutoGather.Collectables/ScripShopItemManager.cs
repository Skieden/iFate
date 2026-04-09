using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using ElliLib.Log;
using GatherBuddy.AutoGather.Collectables.Data;

namespace GatherBuddy.AutoGather.Collectables;

public class ScripShopItemManager
{
	public static List<ScripShopItem> ShopItems = new List<ScripShopItem>();

	public static bool IsLoading { get; private set; }

	public ScripShopItemManager()
	{
		LoadScripItemsAsync();
	}

	public async Task LoadScripItemsAsync()
	{
		IsLoading = true;
		bool isEnabled;
		try
		{
			GatherBuddy.Log.Debug("[ScripShopItemManager] Loading scrip shop items from embedded resource");
			Assembly executingAssembly = Assembly.GetExecutingAssembly();
			string text = "GatherBuddy.CustomInfo.ScripShopItems.json";
			using Stream stream = executingAssembly.GetManifestResourceStream(text);
			if (stream == null)
			{
				string path = Path.Combine(Dalamud.PluginInterface.ConfigDirectory.FullName, "ScripShopItems.json");
				if (File.Exists(path))
				{
					ShopItems = JsonSerializer.Deserialize<List<ScripShopItem>>(await File.ReadAllTextAsync(path)) ?? new List<ScripShopItem>();
					return;
				}
				Logger log = GatherBuddy.Log;
				Logger logger = log;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(65, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("[ScripShopItemManager] Could not find embedded resource or file: ");
					builder.AppendFormatted(text);
				}
				logger.Error(builder);
				ShopItems = new List<ScripShopItem>();
			}
			else
			{
				using StreamReader reader = new StreamReader(stream);
				ShopItems = JsonSerializer.Deserialize<List<ScripShopItem>>(await reader.ReadToEndAsync()) ?? new List<ScripShopItem>();
			}
		}
		catch (Exception t)
		{
			ShopItems = new List<ScripShopItem>();
			Logger log = GatherBuddy.Log;
			Logger logger2 = log;
			Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(56, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder2.AppendLiteral("[ScripShopItemManager] Failed to load scrip shop items: ");
				builder2.AppendFormatted(t);
			}
			logger2.Error(builder2);
		}
		finally
		{
			IsLoading = false;
			Logger log = GatherBuddy.Log;
			Logger logger3 = log;
			Logger.DebugInterpolatedStringHandler builder3 = new Logger.DebugInterpolatedStringHandler(36, 1, log, out isEnabled);
			if (isEnabled)
			{
				builder3.AppendLiteral("[ScripShopItemManager] Loaded ");
				builder3.AppendFormatted(ShopItems.Count);
				builder3.AppendLiteral(" items");
			}
			logger3.Debug(builder3);
		}
	}
}

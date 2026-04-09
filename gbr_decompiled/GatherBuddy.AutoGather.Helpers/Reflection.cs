using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Dalamud.Plugin;
using ElliLib.Log;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Classes;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.Utility;

namespace GatherBuddy.AutoGather.Helpers;

public static class Reflection
{
	public class ArtisanExporter
	{
		private readonly AutoGatherListsManager _listsManager;

		public IDalamudPlugin? ArtisanAssemblyInstance;

		public bool ArtisanAssemblyEnabled
		{
			get
			{
				IDalamudPlugin instance;
				return ReflectionHelpers.TryGetDalamudPlugin("Artisan", out instance);
			}
		}

		public bool TouchArtisanAssembly => ReflectionHelpers.TryGetDalamudPlugin("Artisan", out ArtisanAssemblyInstance);

		public ArtisanExporter(AutoGatherListsManager listsManager)
		{
			_listsManager = listsManager;
		}

		public Dictionary<int, string> GetArtisanListNames()
		{
			Dictionary<int, string> dictionary = new Dictionary<int, string>();
			try
			{
				if (TouchArtisanAssembly)
				{
					foreach (object item in (IList)ArtisanAssemblyInstance.GetFoP("Config").GetFoP("NewCraftingLists"))
					{
						string text = item.GetFoP("Name").ToString();
						int key = (int)item.GetFoP("ID");
						if (text != null)
						{
							dictionary.Add(key, text);
						}
					}
				}
				return dictionary;
			}
			catch (Exception t)
			{
				Logger log = GatherBuddy.Log;
				bool isEnabled;
				Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(40, 1, log, out isEnabled);
				if (isEnabled)
				{
					builder.AppendLiteral("Error while getting Artisan List names: ");
					builder.AppendFormatted(t);
				}
				log.Error(builder);
				return dictionary;
			}
		}

		public void StartArtisanImport(KeyValuePair<int, string> listKvp)
		{
			Task.Run(() => ImportArtisanList(listKvp));
		}

		private bool ImportArtisanList(KeyValuePair<int, string> listKvp)
		{
			try
			{
				bool isEnabled;
				if (TouchArtisanAssembly)
				{
					IList source = (IList)ArtisanAssemblyInstance.GetFoP("Config").GetFoP("NewCraftingLists");
					MethodInfo method = Assembly.GetAssembly(((object)ArtisanAssemblyInstance).GetType()).GetType("Artisan.CraftingLists.CraftingListFunctions").GetMethod("ListMaterials", BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
					object obj = source.Cast<object>().SingleOrDefault((object l) => (int)l.GetFoP("ID") == listKvp.Key);
					if (obj == null)
					{
						Logger log = GatherBuddy.Log;
						Logger logger = log;
						Logger.ErrorInterpolatedStringHandler builder = new Logger.ErrorInterpolatedStringHandler(37, 2, log, out isEnabled);
						if (isEnabled)
						{
							builder.AppendLiteral("Artisan list '");
							builder.AppendFormatted(listKvp.Value);
							builder.AppendLiteral("' (");
							builder.AppendFormatted(listKvp.Key);
							builder.AppendLiteral(") could not be found");
						}
						logger.Error(builder);
						isEnabled = false;
						return isEnabled;
					}
					Dictionary<uint, int> obj2 = (Dictionary<uint, int>)method.Invoke(null, new object[1] { obj });
					AutoGatherList autoGatherList = new AutoGatherList
					{
						Name = listKvp.Value,
						Description = "Imported from Artisan"
					};
					foreach (var (num3, quantity) in obj2)
					{
						if (!Diadem.ApprovedToRawItemIds.TryGetValue(num3, out var value))
						{
							value = num3;
						}
						IGatherable gatherable = null;
						Fish value3;
						if (GatherBuddy.GameData.Gatherables.TryGetValue(value, out Gatherable value2))
						{
							gatherable = value2;
						}
						else if (GatherBuddy.GameData.Fishes.TryGetValue(value, out value3))
						{
							gatherable = value3;
						}
						if (gatherable != null && gatherable.Locations.Any())
						{
							autoGatherList.Add(gatherable, (uint)quantity);
						}
					}
					_listsManager.AddList(autoGatherList);
					Communicator.Print("List '" + listKvp.Value + "' imported successfully!");
					isEnabled = true;
					return isEnabled;
				}
				isEnabled = false;
				return isEnabled;
			}
			catch (Exception t)
			{
				Logger log = GatherBuddy.Log;
				Logger logger2 = log;
				bool isEnabled2;
				Logger.ErrorInterpolatedStringHandler builder2 = new Logger.ErrorInterpolatedStringHandler(36, 1, log, out isEnabled2);
				if (isEnabled2)
				{
					builder2.AppendLiteral("Error while importing Artisan List: ");
					builder2.AppendFormatted(t);
				}
				logger2.Error(builder2);
				throw;
			}
		}
	}

	private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
}

using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace GatherBuddy.AutoGather.Collectables;

public static class ItemJobResolver
{
	public static int GetJobIdForItem(string itemName, IDataManager data)
	{
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		//IL_0082: Unknown result type (might be due to invalid IL or missing references)
		//IL_0087: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_00be: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d3: Unknown result type (might be due to invalid IL or missing references)
		//IL_0174: Unknown result type (might be due to invalid IL or missing references)
		//IL_0179: Unknown result type (might be due to invalid IL or missing references)
		//IL_0186: Unknown result type (might be due to invalid IL or missing references)
		//IL_018b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0191: Unknown result type (might be due to invalid IL or missing references)
		//IL_0196: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d4: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d9: Unknown result type (might be due to invalid IL or missing references)
		//IL_019f: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_01aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_01af: Unknown result type (might be due to invalid IL or missing references)
		//IL_01bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0248: Unknown result type (might be due to invalid IL or missing references)
		//IL_024d: Unknown result type (might be due to invalid IL or missing references)
		//IL_025c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0261: Unknown result type (might be due to invalid IL or missing references)
		//IL_0277: Unknown result type (might be due to invalid IL or missing references)
		//IL_027c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0280: Unknown result type (might be due to invalid IL or missing references)
		//IL_0285: Unknown result type (might be due to invalid IL or missing references)
		//IL_029b: Unknown result type (might be due to invalid IL or missing references)
		if (string.IsNullOrWhiteSpace(itemName))
		{
			return -1;
		}
		itemName = itemName.Replace(" \ue03d", "").ToLowerInvariant();
		Item? val = ((IEnumerable<Item>)data.GetExcelSheet<Item>((ClientLanguage?)null, (string)null))?.FirstOrDefault((Func<Item, bool>)((Item i) => ((object)((Item)(ref i)).Name/*cast due to .constrained prefix*/).ToString().ToLowerInvariant() == itemName));
		if (!val.HasValue)
		{
			return -1;
		}
		Item value = val.Value;
		uint itemId = ((Item)(ref value)).RowId;
		ExcelSheet<Recipe> excelSheet = data.GetExcelSheet<Recipe>((ClientLanguage?)null, (string)null);
		if (excelSheet != null)
		{
			Recipe val2 = ((IEnumerable<Recipe>)excelSheet).FirstOrDefault((Func<Recipe, bool>)((Recipe r) => ((Recipe)(ref r)).ItemResult.RowId == itemId));
			if (((IExcelRow<Recipe>)val2).RowId != 0)
			{
				return (int)((Recipe)(ref val2)).CraftType.RowId;
			}
		}
		ExcelSheet<FishParameter> excelSheet2 = data.GetExcelSheet<FishParameter>((ClientLanguage?)null, (string)null);
		if (excelSheet2 != null && ((IEnumerable<FishParameter>)excelSheet2).Any(delegate(FishParameter f)
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			RowRef item = ((FishParameter)(ref f)).Item;
			return ((RowRef)(ref item)).RowId == itemId;
		}))
		{
			return 10;
		}
		ExcelSheet<SpearfishingItem> excelSheet3 = data.GetExcelSheet<SpearfishingItem>((ClientLanguage?)null, (string)null);
		if (excelSheet3 != null && ((IEnumerable<SpearfishingItem>)excelSheet3).Any((SpearfishingItem f) => ((SpearfishingItem)(ref f)).Item.RowId == itemId))
		{
			return 10;
		}
		ExcelSheet<GatheringItem> excelSheet4 = data.GetExcelSheet<GatheringItem>((ClientLanguage?)null, (string)null);
		ExcelSheet<GatheringPointBase> excelSheet5 = data.GetExcelSheet<GatheringPointBase>((ClientLanguage?)null, (string)null);
		if (excelSheet4 == null || excelSheet5 == null)
		{
			return -1;
		}
		GatheringItem val3 = ((IEnumerable<GatheringItem>)excelSheet4).FirstOrDefault((Func<GatheringItem, bool>)delegate(GatheringItem g)
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			RowRef item = ((GatheringItem)(ref g)).Item;
			return ((RowRef)(ref item)).RowId == itemId;
		});
		uint rowId = ((GatheringItem)(ref val3)).RowId;
		Enumerator<GatheringPointBase> enumerator = excelSheet5.GetEnumerator();
		try
		{
			while (enumerator.MoveNext())
			{
				GatheringPointBase current = enumerator.Current;
				for (int num = 0; num < ((GatheringPointBase)(ref current)).Item.Count; num++)
				{
					RowRef val4 = ((GatheringPointBase)(ref current)).Item[num];
					if (((RowRef)(ref val4)).RowId == rowId)
					{
						return MapTypeToJob(current);
					}
				}
			}
		}
		finally
		{
			((IDisposable)enumerator/*cast due to .constrained prefix*/).Dispose();
		}
		SubrowExcelSheet<GatheringItemPoint> subrowExcelSheet = data.GetSubrowExcelSheet<GatheringItemPoint>((ClientLanguage?)null, (string)null);
		if (subrowExcelSheet != null)
		{
			foreach (GatheringItemPoint item2 in ((IEnumerable<SubrowCollection<GatheringItemPoint>>)subrowExcelSheet).SelectMany((SubrowCollection<GatheringItemPoint> s) => (IEnumerable<GatheringItemPoint>)(object)s))
			{
				GatheringItemPoint current2 = item2;
				if (((GatheringItemPoint)(ref current2)).RowId != rowId)
				{
					continue;
				}
				GatheringPoint? valueNullable = ((GatheringItemPoint)(ref current2)).GatheringPoint.ValueNullable;
				if (valueNullable.HasValue)
				{
					GatheringPoint value2 = valueNullable.Value;
					GatheringPointBase? valueNullable2 = ((GatheringPoint)(ref value2)).GatheringPointBase.ValueNullable;
					if (valueNullable2.HasValue)
					{
						return MapTypeToJob(valueNullable2.Value);
					}
				}
			}
		}
		return -1;
	}

	private static int MapTypeToJob(GatheringPointBase b)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		GatheringType? valueNullable = ((GatheringPointBase)(ref b)).GatheringType.ValueNullable;
		if (!valueNullable.HasValue)
		{
			return -1;
		}
		GatheringType value = valueNullable.Value;
		switch (((GatheringType)(ref value)).RowId)
		{
		case 0u:
		case 1u:
		case 6u:
			return 8;
		case 2u:
		case 3u:
		case 5u:
			return 9;
		case 4u:
		case 7u:
			return 10;
		default:
			return -1;
		}
	}
}

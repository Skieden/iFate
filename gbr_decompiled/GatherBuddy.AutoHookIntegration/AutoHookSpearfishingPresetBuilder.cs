using System.Collections.Generic;
using System.Linq;
using GatherBuddy.AutoHookIntegration.Models;
using GatherBuddy.Classes;

namespace GatherBuddy.AutoHookIntegration;

public class AutoHookSpearfishingPresetBuilder
{
	public static AHAutoGigConfig BuildSpearfishingPreset(string presetName, IEnumerable<Fish> fishList)
	{
		AHAutoGigConfig aHAutoGigConfig = new AHAutoGigConfig(presetName);
		HashSet<uint> hashSet = new HashSet<uint>();
		foreach (Fish item2 in fishList.Where((Fish f) => f.IsSpearFish))
		{
			if (hashSet.Add(item2.ItemId))
			{
				AHBaseGig item = new AHBaseGig((int)item2.ItemId)
				{
					Enabled = true,
					UseNaturesBounty = false,
					LeftOffset = 0f,
					RightOffset = 0f
				};
				aHAutoGigConfig.Gigs.Add(item);
			}
		}
		return aHAutoGigConfig;
	}
}

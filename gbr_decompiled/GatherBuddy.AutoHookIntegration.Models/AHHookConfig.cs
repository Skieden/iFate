using System;
using Newtonsoft.Json;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHHookConfig
{
	[JsonProperty("UniqueId")]
	public Guid UniqueId { get; set; } = Guid.NewGuid();

	[JsonProperty("Enabled")]
	public bool Enabled { get; set; } = true;

	[JsonProperty("BaitFish")]
	public AHBaitFishClass BaitFish { get; set; } = new AHBaitFishClass();

	[JsonProperty("NormalHook")]
	public AHBaseHookset NormalHook { get; set; } = new AHBaseHookset();

	[JsonProperty("IntuitionHook")]
	public AHBaseHookset IntuitionHook { get; set; } = new AHBaseHookset(762u);

	public AHHookConfig()
	{
	}

	public AHHookConfig(AHBaitFishClass baitFish)
	{
		BaitFish = baitFish;
	}

	public AHHookConfig(int baitFishId)
	{
		BaitFish = new AHBaitFishClass(baitFishId);
	}
}

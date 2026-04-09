using System;
using System.Collections.Generic;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHAutoGigConfig
{
	public Guid UniqueId { get; set; } = Guid.NewGuid();

	public string PresetName { get; set; }

	public List<AHBaseGig> Gigs { get; set; } = new List<AHBaseGig>();

	public int HitboxSize { get; set; } = 25;

	public AHAutoGigConfig(string presetName)
	{
		PresetName = presetName;
	}
}

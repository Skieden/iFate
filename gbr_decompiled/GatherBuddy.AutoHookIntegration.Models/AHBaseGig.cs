using System;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHBaseGig
{
	public Guid UniqueId { get; set; } = Guid.NewGuid();

	public bool Enabled { get; set; } = true;

	public int ItemId { get; set; }

	public bool UseNaturesBounty { get; set; }

	public float LeftOffset { get; set; }

	public float RightOffset { get; set; }

	public AHBaseGig(int itemId)
	{
		ItemId = itemId;
	}
}

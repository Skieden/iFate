using Newtonsoft.Json;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHAutoMooch
{
	[JsonProperty("Enabled")]
	public bool Enabled { get; set; }

	[JsonProperty("Id")]
	public uint Id { get; set; }

	public AHAutoMooch()
	{
		Enabled = false;
		Id = 0u;
	}

	public AHAutoMooch(uint moochFishId)
	{
		Enabled = true;
		Id = moochFishId;
	}
}

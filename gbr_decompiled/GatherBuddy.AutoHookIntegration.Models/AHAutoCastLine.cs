using Newtonsoft.Json;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHAutoCastLine
{
	[JsonProperty("Enabled")]
	public bool Enabled { get; set; }
}

using Newtonsoft.Json;

namespace GatherBuddy.AutoHookIntegration.Models;

public class AHAutoCastsConfig
{
	[JsonProperty("EnableAll")]
	public bool EnableAll { get; set; } = true;

	[JsonProperty("DontCancelMooch")]
	public bool DontCancelMooch { get; set; } = true;

	[JsonProperty("TurnCollectOffWithoutAnimCancel")]
	public bool TurnCollectOffWithoutAnimCancel { get; set; }

	[JsonProperty("CastLine")]
	public AHAutoCastLine? CastLine { get; set; }

	[JsonProperty("CastMooch")]
	public AHAutoMoochCast? CastMooch { get; set; }

	[JsonProperty("CastPatience")]
	public AHAutoPatience? CastPatience { get; set; }

	[JsonProperty("CastCollect")]
	public AHAutoCollect? CastCollect { get; set; }

	[JsonProperty("CastCordial")]
	public AHAutoCordial? CastCordial { get; set; }

	[JsonProperty("CastPrizeCatch")]
	public AHAutoPrizeCatch? CastPrizeCatch { get; set; }

	[JsonProperty("CastChum")]
	public AHAutoChum? CastChum { get; set; }

	[JsonProperty("CastThaliaksFavor")]
	public AHAutoThaliaksFavor? CastThaliaksFavor { get; set; }
}

using GatherBuddy.Models;

namespace GatherBuddy.FishTimer;

public static class EffectsExtensions
{
	public const Effects Lures = Effects.AmbitiousLure1 | Effects.AmbitiousLure2 | Effects.ModestLure1 | Effects.ModestLure2;

	public static byte AmbitiousLure(this Effects effects)
	{
		return (effects & (Effects.AmbitiousLure1 | Effects.AmbitiousLure2)) switch
		{
			Effects.None => 0, 
			Effects.AmbitiousLure1 => 1, 
			Effects.AmbitiousLure2 => 2, 
			_ => 3, 
		};
	}

	public static byte ModestLure(this Effects effects)
	{
		return (effects & (Effects.ModestLure1 | Effects.ModestLure2)) switch
		{
			Effects.None => 0, 
			Effects.ModestLure1 => 1, 
			Effects.ModestLure2 => 2, 
			_ => 3, 
		};
	}

	public static bool HasLure(this Effects effects)
	{
		return (effects & (Effects.AmbitiousLure1 | Effects.AmbitiousLure2 | Effects.ModestLure1 | Effects.ModestLure2)) != 0;
	}

	public static bool HasValidLure(this Effects effects)
	{
		return (effects & Effects.ValidLure) != 0;
	}
}

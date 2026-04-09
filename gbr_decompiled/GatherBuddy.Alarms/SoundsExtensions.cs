namespace GatherBuddy.Alarms;

public static class SoundsExtensions
{
	public static int ToIdx(this Sounds value)
	{
		return value switch
		{
			Sounds.None => 0, 
			Sounds.Sound01 => 1, 
			Sounds.Sound02 => 2, 
			Sounds.Sound03 => 3, 
			Sounds.Sound04 => 4, 
			Sounds.Sound05 => 5, 
			Sounds.Sound06 => 6, 
			Sounds.Sound07 => 7, 
			Sounds.Sound08 => 8, 
			Sounds.Sound09 => 9, 
			Sounds.Sound10 => 10, 
			Sounds.Sound11 => 11, 
			Sounds.Sound12 => 12, 
			Sounds.Sound13 => 13, 
			Sounds.Sound14 => 14, 
			Sounds.Sound15 => 15, 
			Sounds.Sound16 => 16, 
			_ => -1, 
		};
	}

	public static Sounds FromIdx(int idx)
	{
		return idx switch
		{
			0 => Sounds.None, 
			1 => Sounds.Sound01, 
			2 => Sounds.Sound02, 
			3 => Sounds.Sound03, 
			4 => Sounds.Sound04, 
			5 => Sounds.Sound05, 
			6 => Sounds.Sound06, 
			7 => Sounds.Sound07, 
			8 => Sounds.Sound08, 
			9 => Sounds.Sound09, 
			10 => Sounds.Sound10, 
			11 => Sounds.Sound11, 
			12 => Sounds.Sound12, 
			13 => Sounds.Sound13, 
			14 => Sounds.Sound14, 
			15 => Sounds.Sound15, 
			16 => Sounds.Sound16, 
			_ => Sounds.Unknown, 
		};
	}
}

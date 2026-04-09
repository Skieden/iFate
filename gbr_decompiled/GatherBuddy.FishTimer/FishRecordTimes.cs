using System.Collections.Generic;

namespace GatherBuddy.FishTimer;

public class FishRecordTimes
{
	public struct Times
	{
		public ushort Min;

		public ushort Max;

		public ushort MinChum;

		public ushort MaxChum;

		public Times()
		{
			Min = ushort.MaxValue;
			Max = 0;
			MinChum = ushort.MaxValue;
			MaxChum = 0;
		}

		public bool Apply(ushort duration, bool chum)
		{
			bool result = false;
			if (chum)
			{
				if (duration > MaxChum)
				{
					MaxChum = duration;
					result = true;
				}
			}
			else if (duration < Min)
			{
				Min = duration;
				result = true;
			}
			if (duration > Max)
			{
				Max = duration;
				result = true;
			}
			if (duration < MinChum)
			{
				MinChum = duration;
				result = true;
			}
			return result;
		}
	}

	public Times All = new Times();

	public SortedList<uint, Times> Data = new SortedList<uint, Times>();

	public bool Apply(uint baitId, ushort duration, bool chum)
	{
		bool flag = All.Apply(duration, chum);
		if (baitId == 0)
		{
			return flag;
		}
		Times value2;
		Times value = (Data.TryGetValue(baitId, out value2) ? value2 : new Times());
		flag |= value.Apply(duration, chum);
		Data[baitId] = value;
		return flag;
	}
}

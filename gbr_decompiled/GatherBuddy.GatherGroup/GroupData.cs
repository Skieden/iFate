using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using GatherBuddy.Interfaces;

namespace GatherBuddy.GatherGroup;

public static class GroupData
{
	internal static readonly List<TimedGroup.Config> DefaultGroups;

	private static TimedGroup.Config CreateDefaultGroup(string name, string description, params (uint, int)[] items)
	{
		return new TimedGroup.Config
		{
			Name = name,
			Description = description,
			Nodes = (from i in items.Concat(items.Select(((uint, int) i) => (i.Item1, i.Item2 + 12)))
				select new TimedGroupNode.Config
				{
					Type = ObjectType.Gatherable,
					ItemId = i.Item1,
					StartMinute = (short)(i.Item2 * 60),
					EndMinute = (short)((i.Item2 + 2) * 60 % 1440),
					Annotation = string.Empty
				}).ToArray()
		};
	}

	private static TimedGroup.Config CreateEphemeralGroup(string name, string description, params (uint, int)[] items)
	{
		return new TimedGroup.Config
		{
			Name = name,
			Description = description,
			Nodes = items.Select(((uint, int) i) => new TimedGroupNode.Config
			{
				Type = ObjectType.Gatherable,
				ItemId = i.Item1,
				StartMinute = (short)(i.Item2 * 60),
				EndMinute = (short)((i.Item2 + 4) * 60 % 1440),
				Annotation = string.Empty
			}).ToArray()
		};
	}

	private static TimedGroup.Config CreateDarkMatterGroup()
	{
		return new TimedGroup.Config
		{
			Name = "darkmatter",
			Description = "Collects all nodes that provide dark matter clusters.",
			Nodes = new(uint, short, short)[43]
			{
				(215u, 0, 80),
				(250u, 80, 103),
				(222u, 103, 126),
				(216u, 126, 149),
				(340u, 149, 172),
				(233u, 172, 195),
				(242u, 195, 218),
				(246u, 218, 241),
				(230u, 241, 264),
				(236u, 264, 287),
				(248u, 287, 310),
				(247u, 310, 333),
				(237u, 333, 356),
				(217u, 356, 379),
				(241u, 379, 402),
				(226u, 402, 425),
				(215u, 425, 448),
				(219u, 448, 471),
				(240u, 471, 494),
				(235u, 494, 517),
				(245u, 517, 540),
				(232u, 540, 565),
				(234u, 565, 590),
				(215u, 590, 616),
				(231u, 616, 642),
				(223u, 642, 668),
				(211u, 668, 694),
				(214u, 694, 720),
				(249u, 720, 780),
				(221u, 780, 816),
				(227u, 816, 852),
				(220u, 852, 888),
				(212u, 888, 924),
				(340u, 924, 960),
				(213u, 960, 1050),
				(252u, 1050, 1085),
				(227u, 1085, 1155),
				(224u, 1155, 1190),
				(238u, 1190, 1225),
				(239u, 1225, 1260),
				(218u, 1260, 1320),
				(225u, 1320, 1380),
				(227u, 1380, 0)
			}.Select(delegate((uint, short, short) n)
			{
				TimedGroupNode.Config result = new TimedGroupNode.Config
				{
					Type = ObjectType.Gatherable,
					ItemId = 10335u,
					StartMinute = n.Item2,
					EndMinute = n.Item3,
					Annotation = string.Empty
				};
				(result.PreferLocation, _, _) = n;
				return result;
			}).ToArray()
		};
	}

	static GroupData()
	{
		int num = 12;
		List<TimedGroup.Config> list = new List<TimedGroup.Config>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<TimedGroup.Config> span = CollectionsMarshal.AsSpan(list);
		int num2 = 0;
		span[num2] = CreateDefaultGroup("80***", "Contains exarchic crafting nodes.", (32954u, 0), (32952u, 2), (32955u, 4), (32950u, 6), (32951u, 8), (32953u, 10));
		num2++;
		span[num2] = CreateDefaultGroup("80**", "Contains neo-ishgardian / aesthete crafting nodes.", (30485u, 0), (30486u, 2), (29974u, 4), (29970u, 6), (29972u, 8), (29976u, 10));
		num2++;
		span[num2] = CreateDefaultGroup("90*", "Contains classical crafting nodes.", (36216u, 0), (36167u, 2), (36179u, 4), (36195u, 6), (36207u, 8), (36217u, 10));
		num2++;
		span[num2] = CreateDefaultGroup("90**", "Contains Rinascita crafting nodes.", (37819u, 0), (37818u, 2), (37821u, 4), (37817u, 6), (37820u, 8), (37822u, 10));
		num2++;
		span[num2] = CreateDefaultGroup("90***", "Contains Diadochos crafting nodes.", (39710u, 0), (39705u, 2), (39706u, 4), (39708u, 6), (39707u, 8), (39709u, 10));
		num2++;
		span[num2] = CreateDefaultGroup("100*", "Contains Archeo Kingdom crafting nodes.", (44137u, 0), (44140u, 2), (44138u, 4), (44135u, 6), (44139u, 8), (44136u, 10));
		num2++;
		span[num2] = CreateDefaultGroup("100**", "Contains Ceremonial crafting nodes.", (45968u, 0), (45973u, 2), (45971u, 4), (45972u, 6), (45970u, 8), (45969u, 10));
		num2++;
		span[num2] = CreateDefaultGroup("100***", "Contains Courtly crafting nodes.", (49209u, 0), (49212u, 2), (49210u, 4), (49211u, 6), (49207u, 8), (49208u, 10));
		num2++;
		span[num2] = CreateDefaultGroup("100purple", "Contains level 100 purple scrip nodes.", (43926u, 0), (43927u, 2), (44233u, 4), (44234u, 6), (43920u, 8), (43919u, 10));
		num2++;
		span[num2] = CreateDefaultGroup("100orange", "Contains level 100 orange scrip nodes.", (43923u, 0), (43928u, 2), (43922u, 4), (43929u, 6), (43921u, 8), (43930u, 10));
		num2++;
		span[num2] = CreateDarkMatterGroup();
		num2++;
		span[num2] = CreateEphemeralGroup("90sand", "Contains the nodes for the group of 90 aethersands.", (36285u, 0), (36287u, 8), (36288u, 12), (36286u, 20), (36287u, 4), (36286u, 16));
		DefaultGroups = list;
	}
}

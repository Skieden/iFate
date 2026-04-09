using System;
using System.Collections.Generic;
using System.Linq;
using ElliLib.Filesystem;

namespace GatherBuddy.AutoGather.Lists;

public class ManualOrderSortMode : ISortMode<AutoGatherList>
{
	public ReadOnlySpan<byte> Name => "Manual Order"u8;

	public ReadOnlySpan<byte> Description => "Sort by manually assigned order, with folders first."u8;

	public IEnumerable<FileSystem<AutoGatherList>.IPath> GetChildren(FileSystem<AutoGatherList>.Folder folder)
	{
		IEnumerable<FileSystem<AutoGatherList>.IPath> first = folder.GetSubFolders().Cast<FileSystem<AutoGatherList>.IPath>();
		IEnumerable<FileSystem<AutoGatherList>.IPath> second = (from l in folder.GetLeaves()
			orderby l.Value.Order
			select l).ThenBy<FileSystem<AutoGatherList>.Leaf, string>((FileSystem<AutoGatherList>.Leaf l) => l.Name, StringComparer.OrdinalIgnoreCase).Cast<FileSystem<AutoGatherList>.IPath>();
		return first.Concat(second);
	}
}

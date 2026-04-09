using System.Numerics;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using GatherBuddy.Structs;

namespace GatherBuddy.SeFunctions;

public class WaymarkManager
{
	private unsafe readonly MarkingController* _markingController;

	public readonly int Count;

	public unsafe nint Address => (nint)_markingController;

	public unsafe FieldMarker this[int idx]
	{
		get
		{
			//IL_0026: Unknown result type (might be due to invalid IL or missing references)
			//IL_002c: Unknown result type (might be due to invalid IL or missing references)
			//IL_001e: Unknown result type (might be due to invalid IL or missing references)
			if (_markingController != null)
			{
				return ((MarkingController)_markingController).FieldMarkers[idx];
			}
			return default(FieldMarker);
		}
	}

	public unsafe WaymarkManager()
	{
		_markingController = MarkingController.Instance();
		Count = ((MarkingController)_markingController).FieldMarkers.Length;
	}

	public unsafe WaymarkSet GetWaymarks()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		WaymarkSet buffer = new WaymarkSet();
		if (_markingController == null)
		{
			return buffer;
		}
		for (int i = 0; i < 8; i++)
		{
			FieldMarker val = this[i];
			if (val.Active)
			{
				global::_003CPrivateImplementationDetails_003E.InlineArrayAsSpan<WaymarkSet, Vector3>(ref buffer, 8)[i] = val.Position;
			}
		}
		return buffer;
	}

	public unsafe void ClearWaymark(int idx)
	{
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		if (idx >= 0 && idx <= 8 && _markingController != null)
		{
			((MarkingController)_markingController).FieldMarkers[idx] = default(FieldMarker);
		}
	}

	public unsafe void SetWaymark(int idx)
	{
		if (idx >= 0 && idx <= 8 && _markingController != null)
		{
			IPlayerCharacter localPlayer = Dalamud.Objects.LocalPlayer;
			if (localPlayer != null)
			{
				ref FieldMarker reference = ref ((MarkingController)_markingController).FieldMarkers[idx];
				Vector3 vector = (reference.Position = ((IGameObject)localPlayer).Position);
				reference.X = (int)(vector.X * 1000f + 0.9f);
				reference.Y = (int)(vector.Y * 1000f + 0.9f);
				reference.Z = (int)(vector.Z * 1000f + 0.9f);
				reference.Active = true;
			}
		}
	}

	public unsafe void SetWaymarks(in WaymarkSet waymarks)
	{
		//IL_004e: Unknown result type (might be due to invalid IL or missing references)
		if (_markingController == null)
		{
			return;
		}
		int num = 0;
		for (int i = 0; i < 8; i++)
		{
			ref FieldMarker reference = ref ((MarkingController)_markingController).FieldMarkers[num++];
			ref readonly Vector3 reference2 = ref global::_003CPrivateImplementationDetails_003E.InlineArrayAsReadOnlySpan<WaymarkSet, Vector3>(in waymarks, 8)[i];
			if (float.IsNaN(reference2.X))
			{
				reference = default(FieldMarker);
				continue;
			}
			reference.Position = reference2;
			reference.X = (int)(reference2.X * 1000f + 0.9f);
			reference.Y = (int)(reference2.Y * 1000f + 0.9f);
			reference.Z = (int)(reference2.Z * 1000f + 0.9f);
			reference.Active = true;
		}
	}
}

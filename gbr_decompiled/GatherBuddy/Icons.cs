using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using ElliLib.Classes;
using GatherBuddy.Enums;

namespace GatherBuddy;

public static class Icons
{
	public static TextureCache DefaultStorage;

	public static ISharedImmediateTexture HookSet;

	public static ISharedImmediateTexture PrecisionHookSet;

	public static ISharedImmediateTexture PowerfulHookSet;

	public static ISharedImmediateTexture Snagging;

	public static ISharedImmediateTexture SmallGig;

	public static ISharedImmediateTexture NormalGig;

	public static ISharedImmediateTexture LargeGig;

	public static ISharedImmediateTexture Gigs;

	public static ISharedImmediateTexture AmbitiousLure;

	public static ISharedImmediateTexture ModestLure;

	public static ISharedImmediateTexture SuperSlow;

	public static ISharedImmediateTexture ExtremelySlow;

	public static ISharedImmediateTexture VerySlow;

	public static ISharedImmediateTexture Slow;

	public static ISharedImmediateTexture Average;

	public static ISharedImmediateTexture Fast;

	public static ISharedImmediateTexture VeryFast;

	public static ISharedImmediateTexture ExtremelyFast;

	public static ISharedImmediateTexture SuperFast;

	public static ISharedImmediateTexture HyperFast;

	public static ISharedImmediateTexture LynFast;

	public static ISharedImmediateTexture UnknownSpeed;

	public static void Init(IDataManager dataManager, ITextureProvider textures)
	{
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0072: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		//IL_008a: Unknown result type (might be due to invalid IL or missing references)
		//IL_008f: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ea: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ef: Unknown result type (might be due to invalid IL or missing references)
		//IL_0102: Unknown result type (might be due to invalid IL or missing references)
		//IL_0107: Unknown result type (might be due to invalid IL or missing references)
		//IL_011a: Unknown result type (might be due to invalid IL or missing references)
		//IL_011f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0132: Unknown result type (might be due to invalid IL or missing references)
		//IL_0137: Unknown result type (might be due to invalid IL or missing references)
		//IL_014a: Unknown result type (might be due to invalid IL or missing references)
		//IL_014f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0162: Unknown result type (might be due to invalid IL or missing references)
		//IL_0167: Unknown result type (might be due to invalid IL or missing references)
		//IL_017a: Unknown result type (might be due to invalid IL or missing references)
		//IL_017f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0192: Unknown result type (might be due to invalid IL or missing references)
		//IL_0197: Unknown result type (might be due to invalid IL or missing references)
		//IL_01aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_01af: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c7: Unknown result type (might be due to invalid IL or missing references)
		//IL_01da: Unknown result type (might be due to invalid IL or missing references)
		//IL_01df: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f7: Unknown result type (might be due to invalid IL or missing references)
		//IL_020a: Unknown result type (might be due to invalid IL or missing references)
		//IL_020f: Unknown result type (might be due to invalid IL or missing references)
		DefaultStorage = new TextureCache(dataManager, textures);
		GameIconLookup val = GameIconLookup.op_Implicit(1103);
		HookSet = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(1116);
		PrecisionHookSet = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(1115);
		PowerfulHookSet = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(1109);
		Snagging = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(1146);
		AmbitiousLure = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(1147);
		ModestLure = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(60037);
		Gigs = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(60671);
		SmallGig = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(60672);
		NormalGig = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(60673);
		LargeGig = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(83101);
		SuperSlow = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(83102);
		ExtremelySlow = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(83103);
		VerySlow = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(83104);
		Slow = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(83105);
		Average = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(83106);
		Fast = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(83107);
		VeryFast = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(83108);
		ExtremelyFast = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(83109);
		SuperFast = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(83110);
		HyperFast = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(83111);
		LynFast = textures.GetFromGameIcon(ref val);
		val = GameIconLookup.op_Implicit(83121);
		UnknownSpeed = textures.GetFromGameIcon(ref val);
	}

	public static ISharedImmediateTexture FromHookSet(HookSet hook)
	{
		return (ISharedImmediateTexture)(hook switch
		{
			global::GatherBuddy.Enums.HookSet.Precise => PrecisionHookSet, 
			global::GatherBuddy.Enums.HookSet.Powerful => PowerfulHookSet, 
			_ => HookSet, 
		});
	}

	public static ISharedImmediateTexture FromSize(SpearfishSize size)
	{
		return (ISharedImmediateTexture)(size switch
		{
			SpearfishSize.Small => SmallGig, 
			SpearfishSize.Average => NormalGig, 
			SpearfishSize.Large => LargeGig, 
			_ => Gigs, 
		});
	}

	public static ISharedImmediateTexture FromSpeed(SpearfishSpeed speed)
	{
		return (ISharedImmediateTexture)(speed switch
		{
			SpearfishSpeed.SuperSlow => SuperSlow, 
			SpearfishSpeed.ExtremelySlow => ExtremelySlow, 
			SpearfishSpeed.VerySlow => VerySlow, 
			SpearfishSpeed.Slow => Slow, 
			SpearfishSpeed.Average => Average, 
			SpearfishSpeed.Fast => Fast, 
			SpearfishSpeed.VeryFast => VeryFast, 
			SpearfishSpeed.ExtremelyFast => ExtremelyFast, 
			SpearfishSpeed.SuperFast => SuperFast, 
			SpearfishSpeed.HyperFast => HyperFast, 
			SpearfishSpeed.LynFast => LynFast, 
			_ => UnknownSpeed, 
		});
	}
}

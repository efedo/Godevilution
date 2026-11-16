using Devilution.Domain;

namespace Devilution.Diablo;

/** Explicit family scope for shared native population phases. */
internal enum AuthoritativeNativeDungeonFamily
{
	Cathedral,
	Catacombs,
	Caves,
	Hell,
}

/**
 * Depth is validated together with an explicit family choice. Shared phases
 * never infer a dungeon family from a level number.
 */
internal readonly record struct AuthoritativeNativeDungeonFamilyContext
{
	private AuthoritativeNativeDungeonFamilyContext(AuthoritativeNativeDungeonFamily family, int depth)
	{
		Family = family;
		Depth = depth;
	}

	internal AuthoritativeNativeDungeonFamily Family { get; }
	internal int Depth { get; }

	internal static AuthoritativeNativeDungeonFamilyContext Cathedral(int depth)
	{
		if (!NativeDungeonFamilies.Cathedral.Contains(depth))
			throw new InvalidDataException("Cathedral population requires depth 1 through 4.");
		return new(AuthoritativeNativeDungeonFamily.Cathedral, depth);
	}

	internal static AuthoritativeNativeDungeonFamilyContext Catacombs(int depth)
	{
		if (!NativeDungeonFamilies.Catacombs.Contains(depth))
			throw new InvalidDataException("Catacombs population requires depth 5 through 8.");
		return new(AuthoritativeNativeDungeonFamily.Catacombs, depth);
	}

	internal NativeDungeonFamilyDescriptor Descriptor => NativeDungeonFamilies.For((NativeDungeonFamily)Family);
	internal static AuthoritativeNativeDungeonFamilyContext For(AuthoritativeNativeDungeonFamily family, int depth)
	{
		var descriptor = NativeDungeonFamilies.For((NativeDungeonFamily)family);
		if (!descriptor.Available || !descriptor.Contains(depth))
			throw new InvalidDataException("Native population requires an available family at its declared depth.");
		return new(family, depth);
	}

	internal bool IsExtended => Family != AuthoritativeNativeDungeonFamily.Cathedral;
	internal bool IsCatacombs => Family == AuthoritativeNativeDungeonFamily.Catacombs;

	internal void RequireMatch(int depth)
	{
		if (!Descriptor.Available || !Descriptor.Contains(Depth) || Depth != depth)
			throw new InvalidDataException("Native dungeon family context does not match its phase depth.");
	}
}

/** One generated L2 theme assigned to its original ordered coarse room. */
public sealed record AuthoritativeCatacombsSelectedTheme(
	int ThemeType,
	AuthoritativeCatacombsThemeRoom Room,
	int PlacementX,
	int PlacementY,
	int PlacementVariant);

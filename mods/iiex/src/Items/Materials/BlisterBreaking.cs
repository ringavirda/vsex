using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Items.Materials;

/// <summary>
/// The cold branch of the blister-steel fork: a vanilla <c>game:ingot-blistersteel</c> too cold for the
/// anvil is crushed under a helve hammer into crucible-furnace charge instead.
/// </summary>
public static class BlisterBreaking {
  /// <summary>The ingot this chain consumes, vanilla's <c>game:ingot-blistersteel</c>.</summary>
  public const string IngotCode = "game:ingot-blistersteel";

  /// <summary>Material units in one vanilla ingot.</summary>
  public const int IngotUnits = 100;

  /// <summary>Units in one crushed chunk.</summary>
  public const int ChunkUnits = 25;

  public const int BitUnits = 5;

  /// <summary>Metal voxels a cold ingot fills on the anvil.</summary>
  public const int IngotVoxels = 40;

  /// <summary>The cold-workable work item a placed ingot becomes (see <see cref="ItemBlisterWorkItem"/>).</summary>
  public const string WorkItemCode = "iiex:blisterworkitem-blistersteel";

  /// <summary>What the helve sheds.</summary>
  public const string ChunkCode = "iiex:blisterchunk";

  public const string BitCode = "game:metalbit-blistersteel";

  /// <summary>Stack-attribute flag marking a work item as an ingot being crushed; also carries the
  /// sub-chunk unit remainder between hits.</summary>
  public const string MarkerKey = "iiexblistercrush";

  /// <summary>The smithing recipe's stable identifier.</summary>
  public const string RecipeCode = "iiexblistercrush";

  /// <summary>The recipe's name. Must not be <c>blistersteel</c> or <c>plate</c>: vanilla's
  /// <c>ItemWorkItem</c> grants helve workability by matching a recipe name against those two.</summary>
  public const string RecipeName = "blistercrush";

  /// <summary>Anvil voxel the crushed block starts at.</summary>
  public const int OriginX = 5;

  public const int OriginZ = 6;
  public const int Width = 5;
  public const int Layers = 2;
  public const int Depth = 4;

  /// <summary>Voxels the finished shape keeps, worth <see cref="ChunkUnits"/>.</summary>
  public const int ShapeVoxels = 10;

  /// <summary>Voxels the helve sheds, worth three chunks.</summary>
  public const int ShedVoxels = IngotVoxels - ShapeVoxels;

  /// <summary>Units each removed voxel frees.</summary>
  public static float UnitsPerVoxel => IngotUnits / (float)IngotVoxels;

  /// <summary>Adds the units freed by <paramref name="voxelsRemoved"/> to <paramref name="remainder"/>
  /// and pays out whole chunks, leaving the remainder for the next hit.</summary>
  public static int Emit(int voxelsRemoved, ref float remainder) {
    if (voxelsRemoved > 0)
      remainder += voxelsRemoved * UnitsPerVoxel;

    int chunks = (int)(remainder / ChunkUnits);
    remainder -= chunks * ChunkUnits;
    return chunks;
  }

  /// <summary>Whether <paramref name="stack"/> is the vanilla blister-steel ingot this chain forks on.</summary>
  public static bool IsBlisterIngot(ItemStack? stack) =>
    stack?.Collectible?.Code?.ToString() == IngotCode;

  /// <summary>Whether a placement falls to the crushing route: vanilla's own <c>TryPlaceOn</c>
  /// declined the ingot as too cold for an anvil.</summary>
  public static bool Crushes(
    ItemStack? ingot,
    bool vanillaAccepted,
    bool anvilOccupied
  ) => !vanillaAccepted && !anvilOccupied && IsBlisterIngot(ingot);

  /// <summary>Voxels one helve hit shed, given the metal on the anvil before and after it. On the
  /// finishing hit, <paramref name="after"/> reads zero, and <paramref name="shapeVoxels"/> stands in
  /// for it.</summary>
  public static int Shed(
    int before,
    int after,
    int shapeVoxels,
    bool finished
  ) => before - (finished ? shapeVoxels : after);

  /// <summary>Whether a smithing recipe stays on offer for a blister ingot: exactly one of the crushing
  /// route and vanilla's own shear-steel route survives.</summary>
  public static bool Offers(bool crushingRecipe, bool vanillaWouldWork) =>
    crushingRecipe != vanillaWouldWork;

  /// <summary>Lays the crushed ingot out on the anvil: a solid <see cref="Width"/> x <see cref="Layers"/>
  /// x <see cref="Depth"/> block, positioned over the smithing recipe's own shape.</summary>
  public static void CreateVoxels(ref byte[,,] voxels) {
    voxels = new byte[16, 6, 16];
    for (int x = 0; x < Width; x++)
      for (int y = 0; y < Layers; y++)
        for (int z = 0; z < Depth; z++)
          voxels[OriginX + x, y, OriginZ + z] = (byte)EnumVoxelMaterial.Metal;
  }
}

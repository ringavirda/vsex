namespace IronIndustryExpanded.Items.Materials;

/// <summary>The mass-conserving arithmetic behind breaking a cast pig on the anvil under a helve
/// hammer. The anvil wiring lives in <see cref="IronIndustryExpanded.Patches.Anvil.AnvilPigBreakingPatches"/>.</summary>
public static class PigBreaking {
  /// <summary>Metal voxels a fresh pig fills on the anvil. Must change together with
  /// <see cref="ItemPig.PigUnits"/> to keep <see cref="UnitsPerVoxel"/> at 2.5 u/vx^3.</summary>
  public const int PigVoxels = 30;

  /// <summary>The cold-workable work item a placed pig becomes (see <see cref="ItemPigWorkItem"/>).</summary>
  public const string WorkItemCode = "iiex:pigworkitem-iron";

  /// <summary>Stack-attribute flag marking a work item as a pig being broken; also carries the sub-chunk
  /// unit remainder between hits.</summary>
  public const string MarkerKey = "iwexpigbreak";

  /// <summary>Units each removed voxel frees (75 / 30 = 2.5).</summary>
  public static float UnitsPerVoxel => ItemPig.PigUnits / (float)PigVoxels;

  /// <summary>Metal voxels the recipe's <c>iiex:metalchunk-pigiron</c> takes with it when a hit finishes the break.</summary>
  public static int ChunkVoxels => (int)(ItemPig.ChunkUnits / UnitsPerVoxel);

  /// <summary>Voxels one hit shed from the pig. A hit that finishes the recipe leaves the anvil empty, so
  /// it sheds what was above the chunk's voxels; a hit that fills a voxel sheds nothing.</summary>
  /// <param name="voxelsBefore">Metal voxels on the anvil before the hit.</param>
  /// <param name="voxelsAfter">Metal voxels on the anvil after the hit; ignored when finished.</param>
  /// <param name="finished">The hit completed the recipe and the anvil dropped its work item.</param>
  public static int VoxelsShed(
    int voxelsBefore,
    int voxelsAfter,
    bool finished
  ) =>
    System.Math.Max(
      0,
      finished ? voxelsBefore - ChunkVoxels : voxelsBefore - voxelsAfter
    );

  /// <summary>Adds the units freed by <paramref name="voxelsRemoved"/> to <paramref name="remainder"/>,
  /// and pays out whole chunks, leaving the remainder for the next hit.</summary>
  public static int Emit(int voxelsRemoved, ref float remainder) {
    if (voxelsRemoved > 0)
      remainder += voxelsRemoved * UnitsPerVoxel;

    int chunks = (int)(remainder / ItemPig.ChunkUnits);
    remainder -= chunks * ItemPig.ChunkUnits;
    return chunks;
  }
}

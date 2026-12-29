using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Registries;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork;

/// <summary>
/// A cell of the puddling furnace's stack foot: the brick it was laid in with the irons it has been fitted
/// with and its lining. Its kind comes from the furnace's foot rows. No block entity; broken, it gives back its
/// brick, 1 tier 1 refractory when lined and every iron it holds.
/// </summary>
[BlockRegister]
public class BlockStackFoot : Block {
  /// <summary>The kind of this block, a code of <see cref="StackFoot.Kinds"/>.</summary>
  public string Kind => Lined ? Type[..^StackFoot.LinedSuffix.Length] : Type;

  /// <summary>Whether this is the lined form of its kind.</summary>
  public bool Lined =>
    Type.EndsWith(StackFoot.LinedSuffix, System.StringComparison.Ordinal);

  private string Type => Code.Path.Split('-')[1];

  /// <summary>The wall this cell faces in the structure's north frame, an element of <see cref="BandedBrick.Sides"/>.</summary>
  public string Side => Code.Path.Split('-')[2];

  /// <summary>The last iron given, an element of <see cref="FurnaceCasing.Fits"/>.</summary>
  public string Fit => Code.Path.Split('-')[3];

  /// <summary>The brick this cell was laid in, an element of <see cref="StackFoot.Bricks"/>.</summary>
  public string Brick => Code.Path.Split('-')[4];

  private readonly ConcurrentDictionary<
    (MeshData Source, int Sides),
    MeshData
  > _closed = new();

  /// <summary>Closes the lining at a corner of the foot, see <see cref="LiningCornerMesh.Draw"/>.</summary>
  public override void OnJsonTesselation(
    ref MeshData sourceMesh,
    ref int[] lightRgbsByCorner,
    BlockPos pos,
    Block[] chunkExtBlocks,
    int extIndex3d
  ) {
    base.OnJsonTesselation(
      ref sourceMesh,
      ref lightRgbsByCorner,
      pos,
      chunkExtBlocks,
      extIndex3d
    );
    LiningCornerMesh.Draw(
      api,
      Brick,
      ref sourceMesh,
      pos,
      chunkExtBlocks,
      extIndex3d,
      _closed
    );
  }

  /// <summary>The foot's own name for a lined cell; otherwise the name of the brick it was laid in.</summary>
  public override string GetPlacedBlockName(
    IWorldAccessor world,
    BlockPos pos
  ) =>
    Lined ? new ItemStack(this).GetName() : base.GetPlacedBlockName(world, pos);

  /// <summary>The brick the cell was laid in and every iron it has been given: its plates, its buckstay length and their bolts.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    FurnaceCasing.Kind kind = StackFoot.KindOf(Kind);
    List<ItemStack> drops = [BaseStack(world)];
    if (Lined)
      drops.Add(BlockBandedBrick.LiningDrop(world, 1));
    if (kind.Plates > 0)
      drops.Add(Stack(world, "iiex:castplate-casing", kind.Plates));
    if (kind.HasStay(Fit))
      drops.Add(Stack(world, "iiex:castbuckstay", 1));
    string[] reach = kind.ReachableFits;
    int bolts = reach[..(System.Array.IndexOf(reach, Fit) + 1)]
      .Sum(kind.BoltsOf);
    if (bolts > 0)
      drops.Add(Stack(world, CasingFit.BoltCode, bolts));
    return [.. drops];
  }

  /// <summary>The brick the cell was laid in.</summary>
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
    BaseStack(world);

  private static ItemStack Stack(
    IWorldAccessor world,
    string code,
    int count
  ) => new(world.GetItem(new AssetLocation(code)), count);

  private ItemStack BaseStack(IWorldAccessor world) =>
    new(world.GetBlock(new AssetLocation(BandedBrick.PlacedCode(Brick))));
}

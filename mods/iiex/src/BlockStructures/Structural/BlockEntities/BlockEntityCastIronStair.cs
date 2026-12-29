using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Structural.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Structural.BlockEntities;

/// <summary>
/// The raking railings and newel posts a railed stair holds, saved as three masks, and the mesh composed from them. It
/// serves the iron-tread and grating stairs, which hold their railings here, and the railing that stands above a game
/// stair, whose railings are its <c>hand</c> and which holds only the newels here.
/// </summary>
[BlockEntityRegister]
public class BlockEntityCastIronStair
  : BlockEntity,
    IConditionalChiselable,
    IControlStates,
    ICellCollision {
  private StairRails _stored;

  /// <summary>The way the flight climbs.</summary>
  public string Facing => Block.Variant["horizontalorientation"];

  /// <summary>1 for a stair holding its parts in its own cell, 0 for a railing in the cell above a game stair.</summary>
  public int Lift => Block is BlockCastIronRakingRailing ? 0 : 1;

  /// <summary>The parts the stair holds.</summary>
  public StairRails Held =>
    Block is BlockCastIronRakingRailing
      ? _stored with {
        Rails = Block.Variant["hand"] switch {
          "left" => 1,
          "right" => 2,
          _ => 3,
        },
      }
      : _stored;

  /// <summary>Hidden for the control of a part the stair does not hold.</summary>
  public ControlState? StateOf(string controlId) =>
    Held.Parts().Exists(p => p.Id == controlId)
      ? ControlState.Shown
      : ControlState.Hidden;

  /// <summary>The block's own collision boxes, none for the railing above a game stair, then those of the parts it holds.</summary>
  public Cuboidf[]? CollisionAt(Vec3i northOffset, int angle) =>
    StairStore.Boxes(
      this,
      angle,
      Block is BlockCastIronRakingRailing ? null : Block.CollisionBoxes
    );

  /// <summary>The refusal code for a chisel used on a stair that holds a part, resolved through <c>Lang</c>.</summary>
  public const string ChiselRefusedCode = "iiex-stairrailedchisel";

  /// <inheritdoc/>
  public bool CanChisel(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer player,
    out string errorCode
  ) {
    errorCode = ChiselRefusedCode;
    return Held.IsEmpty;
  }

  /// <summary>Replaces the parts and redraws this cell and the cell of the flight above it.</summary>
  public void Set(StairRails held) {
    _stored = held;
    MarkDirty(true);
    RedrawNeighbours();
  }

  /// <inheritdoc/>
  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetInt("rails", _stored.Rails);
    tree.SetInt("front", _stored.Front);
    tree.SetInt("back", _stored.Back);
  }

  /// <inheritdoc/>
  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    _stored = new(
      tree.GetInt("rails"),
      tree.GetInt("front"),
      tree.GetInt("back")
    );
    if (Api?.Side == EnumAppSide.Client)
      RedrawNeighbours();
  }

  /// <inheritdoc/>
  public override void OnBlockRemoved() {
    base.OnBlockRemoved();
    _stored = default;
    RedrawNeighbours();
  }

  private void RedrawNeighbours() {
    if (Api is not ICoreClientAPI)
      return;
    (int x, int z) = StairRails.Climb(Facing);
    Api.World.BlockAccessor.MarkBlockDirty(Pos.AddCopy(x, 1, z));
  }

  /// <summary>The parts of the stair or railing standing at a position when it climbs <paramref name="facing"/>.</summary>
  /// <returns>Null when no such stair or railing stands there.</returns>
  public static StairRails? HeldAt(
    IBlockAccessor blocks,
    BlockPos pos,
    string facing
  ) =>
    blocks.GetBlock(pos) is BlockCastIronStairs or BlockCastIronRakingRailing
    && blocks.GetBlock(pos).Variant["horizontalorientation"] == facing
    && blocks.GetBlockEntity<BlockEntityCastIronStair>(pos) is { } be
      ? be.Held
      : null;

  // The parts of the stair below this one, on the sides where its railing ends at the cell face.
  private int LowerStub() {
    (int x, int z) = StairRails.Climb(Facing);
    StairRails? lower = HeldAt(
      Api.World.BlockAccessor,
      Pos.AddCopy(-x, -1, -z),
      Facing
    );
    return lower is { } held ? held.Rails & ~held.Back : 0;
  }

  /// <inheritdoc/>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    bool own = Block is BlockCastIronRakingRailing;
    if (Api is not ICoreClientAPI capi)
      return base.OnTesselation(mesher, tesselator);
    StairRails held = Held;
    if (held.IsEmpty)
      return own;
    int lowerStub = LowerStub();
    List<StairRails.Piece> pieces = PiecesOf(held);
    string key = string.Join(
      "|",
      held.Rails,
      held.Front,
      held.Back,
      lowerStub,
      string.Join(",", pieces.ConvertAll(p => $"{p.Name}{p.RotationY}"))
    );
    if (
      ExMeshCache.GetOrCreate(
        capi,
        Block,
        key,
        () => RailingPartMesh.Compose(capi, tesselator, Block, pieces)
      ) is { } mesh
    )
      mesher.AddMeshData(mesh);
    return own;
  }

  /// <summary>The pieces this stair draws holding <paramref name="held"/>, with the stubs its neighbours give it as they stand.</summary>
  internal List<StairRails.Piece> PiecesOf(StairRails held) {
    BlockPos level = Block is BlockCastIronRakingRailing ? Pos : Pos.UpCopy();
    (int Leave, int Arrive) Stubs(int corner) =>
      (
        RailingCell.StubMask((x, z) => LevelAt(level, x, z), true),
        RailingCell.StubMask((x, z) => LevelAt(level, x, z), false)
      );
    return held.Pieces(Facing, Lift, LowerStub(), Stubs);
  }

  private RailingCell? LevelAt(BlockPos level, int dx, int dz) =>
    Api
      .World.BlockAccessor.GetBlockEntity<BlockEntityCastIronRailing>(
        level.AddCopy(dx, 0, dz)
      )
      ?.Cell;
}

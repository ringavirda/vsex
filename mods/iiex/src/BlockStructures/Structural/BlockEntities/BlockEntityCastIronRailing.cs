using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Structural.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Structural.BlockEntities;

/// <summary>The parts a railing cell holds, saved as three masks, and the mesh composed from them and from the rails that end at this cell's newels from the next cells along.</summary>
[BlockEntityRegister]
public class BlockEntityCastIronRailing
  : BlockEntity,
    IControlStates,
    ICellCollision {
  /// <summary>The parts the cell holds.</summary>
  public RailingCell Cell { get; private set; }

  /// <summary>Hidden for the control of a part the cell does not hold.</summary>
  public ControlState? StateOf(string controlId) =>
    Cell.Parts().Exists(p => p.Id == controlId)
      ? ControlState.Shown
      : ControlState.Hidden;

  /// <summary>The boxes of the parts the cell holds, which stop a player as they are aimed at.</summary>
  /// <returns>None for an empty cell; null for a block with no layout.</returns>
  public Cuboidf[]? CollisionAt(Vec3i northOffset, int angle) =>
    BlockLayouts.PrincipalCell(Block) is { } cell
      ? ControlBoxes
        .Compose(cell, id => ControlBoxes.StateOf(this, id))
        .Selection
      : null;

  /// <summary>Replaces the parts and redraws this cell and the cells along its edges.</summary>
  public void Set(RailingCell cell) {
    Cell = cell;
    MarkDirty(true);
    RedrawNeighbours();
  }

  /// <inheritdoc/>
  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    tree.SetInt("straight", Cell.Straight);
    tree.SetInt("newels", Cell.Newels);
  }

  /// <summary>Reads the parts; a corner railing saved before they went is read as <see cref="RailingCell.FromSaved"/> gives it.</summary>
  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    Cell = RailingCell.FromSaved(
      tree.GetInt("straight"),
      tree.GetInt("corner"),
      tree.GetInt("newels")
    );
    if (Api?.Side == EnumAppSide.Client)
      RedrawNeighbours();
  }

  /// <inheritdoc/>
  public override void OnBlockRemoved() {
    base.OnBlockRemoved();
    Cell = default;
    RedrawNeighbours();
  }

  private void RedrawNeighbours() {
    if (Api is not ICoreClientAPI)
      return;
    for (int e = 0; e < 4; e++) {
      (int x, int z) = RailingCell.Along(e);
      Api.World.BlockAccessor.MarkBlockDirty(Pos.AddCopy(x, 0, z));
      Api.World.BlockAccessor.MarkBlockDirty(Pos.AddCopy(-x, 0, -z));
      Api.World.BlockAccessor.MarkBlockDirty(Pos.AddCopy(x, -1, z));
      Api.World.BlockAccessor.MarkBlockDirty(Pos.AddCopy(-x, -1, -z));
    }
  }

  /// <summary>The edges, as a mask, whose rail in the cell before (<paramref name="leave"/>) or after this one along the run ends at that cell's face, so that a newel here takes its last length.</summary>
  public int StubMask(bool leave) =>
    StubMask(Api.World.BlockAccessor, Pos, leave);

  private static int StubMask(
    IBlockAccessor blocks,
    BlockPos pos,
    bool leave
  ) =>
    RailingCell.StubMask(
      (x, z) =>
        blocks
          .GetBlockEntity<BlockEntityCastIronRailing>(pos.AddCopy(x, 0, z))
          ?.Cell,
      leave
    );

  /// <summary>The pieces a railing cell at <paramref name="pos"/> draws holding <paramref name="cell"/>, with the stubs its neighbours give it as they stand.</summary>
  internal static List<StairRails.Piece> PiecesAt(
    IBlockAccessor blocks,
    BlockPos pos,
    RailingCell cell
  ) =>
    cell.Pieces(StubMask(blocks, pos, true), StubMask(blocks, pos, false))
      .ConvertAll(p => new StairRails.Piece(p.Name, p.RotationY, 0));

  /// <inheritdoc/>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Api is not ICoreClientAPI capi)
      return base.OnTesselation(mesher, tesselator);
    int leave = StubMask(true);
    int arrive = StubMask(false);
    if (
      ExMeshCache.GetOrCreate(
        capi,
        Block,
        $"{Cell.Straight}|{Cell.Newels}|{leave}|{arrive}",
        () =>
          RailingPartMesh.Compose(
            capi,
            tesselator,
            Block,
            Cell.Pieces(leave, arrive)
              .ConvertAll(p => new StairRails.Piece(p.Name, p.RotationY, 0))
          )
      ) is { } mesh
    )
      mesher.AddMeshData(mesh);
    return true;
  }
}

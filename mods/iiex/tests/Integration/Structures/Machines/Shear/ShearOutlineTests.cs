using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shear's selection outline as a player meets it: a machine whose table names no part, so a body hit
/// outlines every box of the shear that carries no id and a control's hit outlines that control.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShearOutlineTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private readonly BlockPos _pos = shared.Cell(8).AddCopy(4, 0, 4);

  private void Built() {
    var block = (BlockShear)
      _world.World.GetBlock(new AssetLocation("iiex:forming-shear-n"));
    block.OnLoaded(_world.Api);
    var shear = new BlockEntityShear();
    _world.Place(_pos, block, shear);
    _world.Initialize(shear);
    var rcc = new ExRightClickConstructable(shear);
    ReflectionHelpers.SetField(
      rcc,
      "rcc",
      new ExRightClickConstruction {
        Stages =
        [
          .. Enumerable.Range(0, 3).Select(_ => new ExConstructionStage()),
        ],
        CurrentCompletedStage = 2,
      }
    );
    foreach (
      FillerCell cell in StructureFillers.FootprintCells(
        block,
        _pos,
        block.StructureAngle
      )
    )
      _world.PlaceFiller(cell.Pos, principal: _pos);
  }

  private static bool Same(Cuboidf a, Cuboidf b) =>
    a.X1 == b.X1
    && a.Y1 == b.Y1
    && a.Z1 == b.Z1
    && a.X2 == b.X2
    && a.Y2 == b.Y2
    && a.Z2 == b.Z2;

  private static Cuboidf[] OneBox(Cuboidf[]? boxes) =>
    boxes is not { Length: > 0 }
      ? []
      :
      [
        new Cuboidf(
          boxes.Min(b => b.X1),
          boxes.Min(b => b.Y1),
          boxes.Min(b => b.Z1),
          boxes.Max(b => b.X2),
          boxes.Max(b => b.Y2),
          boxes.Max(b => b.Z2)
        ),
      ];

  // Fails when a body hit on a machine with no parts outlines anything but the box hit: the machine's other id-less
  // boxes outlined with it, a control's box outlined, or the box hit left out.
  [Fact]
  public void A_body_hit_on_the_shear_outlines_only_the_box_hit() {
    Built();
    var hit = (-2, 0, 0);
    BlockPos hitPos = _pos.AddCopy(hit.Item1, hit.Item2, hit.Item3);
    Cuboidf[] own = _world
      .Accessor.GetBlock(hitPos)
      .GetSelectionBoxes(_world.Accessor, hitPos);
    Assert.NotEmpty(own);
    Assert.True(
      BlockLayouts.Of(_world.Accessor.GetBlock(_pos))!.Cells.Count > 2,
      "the shear has other cells whose boxes a whole-body outline would add"
    );

    Cuboidf[]? outline = ControlOutline.Boxes(_world.Accessor, hitPos, null, 0);

    Assert.NotNull(outline);
    Assert.Single(outline);
    Assert.True(Same(own[0], outline[0]));
  }

  // Fails when the blades are no longer a control of their own: a ray at them then lands on a body box.
  [Fact]
  public void A_look_at_the_shear_blades_still_selects_the_blades() {
    Built();
    Vec3d at = new(_pos.X - 2 + 0.6875, _pos.Y + 0.5, _pos.Z + 0.6);

    BlockSelection? sel = new AABBIntersectionTest(
      new BellyHelveAimTests.Sight(_world)
    ).GetSelectedBlock(at.Clone().Add(0, 0, 3), at);

    Assert.NotNull(sel);
    Assert.Equal("blades", sel.SelectionBoxId);
  }
}

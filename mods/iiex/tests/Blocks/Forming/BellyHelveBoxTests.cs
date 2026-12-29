using System;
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

/// <summary>The belly helve's prop as one box in each position: the table's box is the drawn prop snapped to the
/// voxel grid, a look at any part of the drawn prop selects and toggles it, and its outline is one box from either
/// cell.</summary>
[Collection(IiexWorldCollection.Name)]
public class BellyHelveBoxTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  // Set in from the corner so every facing stays at positive coordinates: the ray walk truncates its start to int.
  private readonly BlockPos _pos = shared.Cell(6).AddCopy(4, 0, 4);

  private BlockEntityBellyHelve Built(string side, bool propped) =>
    BellyHelveAimTests.Build(_world, _pos, side, propped, 6);

  private Vec3d PlacedAt(Vec3d north, float rotateY) =>
    BellyHelveAimTests.Placed(_pos, north, rotateY);

  // The cell a placed block at the given turn holds for a north-frame cell offset from the principal.
  private BlockPos PlacedCell((int X, int Y, int Z) cell, float rotateY) {
    Vec3d at = PlacedAt(
      new Vec3d(cell.X + 0.5, cell.Y + 0.5, cell.Z + 0.5),
      rotateY
    );
    return new BlockPos(
      (int)Math.Floor(at.X),
      (int)Math.Floor(at.Y),
      (int)Math.Floor(at.Z)
    );
  }

  // The bounds of every element under the group at path, in the north frame, the clip held at its last keyframe.
  private static (Vec3d Lo, Vec3d Hi) DrawnBounds(string path, string clip) {
    var lo = new double[] { double.MaxValue, double.MaxValue, double.MaxValue };
    var hi = new double[] { double.MinValue, double.MinValue, double.MinValue };
    ShapeElement root = path.Split('/')
      .Skip(1)
      .Aggregate(
        BellyHelveAimTests.Drawing.Value.Elements.Single(e => e.Name == "Prop"),
        (parent, name) => parent.Children!.Single(e => e.Name == name)
      );
    Collect(root, path, clip, lo, hi);
    return (new Vec3d(lo[0], lo[1], lo[2]), new Vec3d(hi[0], hi[1], hi[2]));

    static void Collect(
      ShapeElement parent,
      string path,
      string clip,
      double[] lo,
      double[] hi
    ) {
      foreach (ShapeElement child in parent.Children ?? []) {
        string at = $"{path}/{child.Name}";
        if (child.From.SequenceEqual(child.To)) {
          Collect(child, at, clip, lo, hi);
          continue;
        }
        float[] m = BellyHelveAimTests.Drawn(at, clip);
        for (int corner = 0; corner < 8; corner++) {
          float[] c = Mat4f.MulWithVec4(
            m,
            [
              (corner & 1) == 0
                ? 0f
                : (float)(child.To[0] - child.From[0]) / 16f,
              (corner & 2) == 0
                ? 0f
                : (float)(child.To[1] - child.From[1]) / 16f,
              (corner & 4) == 0
                ? 0f
                : (float)(child.To[2] - child.From[2]) / 16f,
              1f,
            ]
          );
          for (int axis = 0; axis < 3; axis++) {
            lo[axis] = Math.Min(lo[axis], c[axis]);
            hi[axis] = Math.Max(hi[axis], c[axis]);
          }
        }
        Collect(child, at, clip, lo, hi);
      }
    }
  }

  private static bool Same(Cuboidf a, Cuboidf b) =>
    Math.Abs(a.X1 - b.X1) < 1e-4
    && Math.Abs(a.Y1 - b.Y1) < 1e-4
    && Math.Abs(a.Z1 - b.Z1) < 1e-4
    && Math.Abs(a.X2 - b.X2) < 1e-4
    && Math.Abs(a.Y2 - b.Y2) < 1e-4
    && Math.Abs(a.Z2 - b.Z2) < 1e-4;

  // The ray from a player on the floor dx blocks off the target along x, through the target and half as far again.
  private BlockSelection? Aim(
    Vec3d north,
    float rotateY,
    double dx,
    out Vec3d eye
  ) {
    Vec3d target = PlacedAt(north, rotateY);
    eye = PlacedAt(
      new Vec3d(
        north.X + dx,
        BellyHelveAimTests.Floor + BellyHelveAimTests.EyeHeight,
        north.Z
      ),
      rotateY
    );
    Vec3d beyond = target.Clone().Add(target.SubCopy(eye).Mul(0.5));
    return new AABBIntersectionTest(
      new BellyHelveAimTests.Sight(_world)
    ).GetSelectedBlock(eye, beyond);
  }

  // Asserts the selection is the control id on the filler at the placed cell, shows its help and toggles it,
  // then sets the state back.
  private void AssertToggles(
    BlockEntityBellyHelve helve,
    BlockSelection? sel,
    BlockPos cell,
    string id,
    bool propped,
    string where
  ) {
    Assert.NotNull(sel);
    Assert.True(
      sel.Position.Equals(cell) && sel.SelectionBoxId == id,
      $"hit id {sel.SelectionBoxId ?? "none"} at {sel.Position}, wanted {id} at {cell}; {where}"
    );
    Block filler = _world.Accessor.GetBlock(sel.Position);
    Assert.True(filler is BlockStructureFiller, $"hit {filler.Code}; {where}");
    TestPlayer player = _world.Player();
    Assert.Equal(
      [
        propped
          ? "iiex:bellyhelve-help-knockprop"
          : "iiex:bellyhelve-help-setprop",
      ],
      filler
        .GetPlacedBlockInteractionHelp(_world.World, sel, player.Player)
        .Select(w => w.ActionLangCode)
    );
    player.Hold(null);
    Assert.True(filler.OnBlockInteractStart(_world.World, player.Player, sel));
    Assert.Equal(!propped, helve.IsPropped);
    helve.TogglePropped();
  }

  // Fails when the prop's one control box does not cover the drawn prop within its cell, reaches beyond it, or is doubled.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_prop_box_in_each_position_is_the_drawn_prop(bool propped) {
    (Vec3d lo, Vec3d hi) = DrawnBounds(
      "Prop",
      BellyHelveAimTests.ClipFor(propped)
    );
    double[] a = [lo.X, lo.Y, lo.Z];
    double[] b = [hi.X, hi.Y, hi.Z];
    for (int i = 0; i < 3; i++) {
      a[i] = Math.Floor(a[i] * 16 + 1e-4) / 16;
      b[i] = Math.Ceiling(b[i] * 16 - 1e-4) / 16;
    }

    string id = propped
      ? BlockBellyHelve.ProppedControl
      : BlockBellyHelve.PropOutControl;
    var table = BellyHelvePartTests.Table(id);
    (int X, int Y, int Z) home = Assert.Single(table).Cell;
    Cuboidf box = table[0].Box;
    Assert.Equal(
      ((int)Math.Floor(a[0]), (int)Math.Floor(a[1]), (int)Math.Floor(a[2])),
      home
    );
    var drawn = new Cuboidf(
      (float)(a[0] - home.X),
      (float)(a[1] - home.Y),
      (float)(a[2] - home.Z),
      (float)(b[0] - home.X),
      (float)(b[1] - home.Y),
      (float)(b[2] - home.Z)
    );
    var inCell = new Cuboidf(
      drawn.X1,
      drawn.Y1,
      drawn.Z1,
      Math.Min(drawn.X2, 1f),
      Math.Min(drawn.Y2, 1f),
      Math.Min(drawn.Z2, 1f)
    );
    Assert.True(
      box.X1 <= inCell.X1 + 1e-4
        && box.Y1 <= inCell.Y1 + 1e-4
        && box.Z1 <= inCell.Z1 + 1e-4
        && box.X2 >= inCell.X2 - 1e-4
        && box.Y2 >= inCell.Y2 - 1e-4
        && box.Z2 >= inCell.Z2 - 1e-4,
      $"table {box} does not cover the drawn prop {drawn} in its cell"
    );
    Assert.True(
      box.X1 >= drawn.X1 - 1e-4
        && box.Y1 >= drawn.Y1 - 1e-4
        && box.Z1 >= drawn.Z1 - 1e-4
        && box.X2 <= drawn.X2 + 1e-4
        && box.Y2 <= drawn.Y2 + 1e-4
        && box.Z2 <= drawn.Z2 + 1e-4,
      $"table {box} reaches beyond the drawn prop {drawn}"
    );
  }

  // Fails when the stand is not part of the prop's box in either position: a look at the stand's centre then
  // lands on the body, or on another control, with no toggle.
  [Theory]
  [InlineData("n", true)]
  [InlineData("n", false)]
  [InlineData("e", true)]
  [InlineData("e", false)]
  [InlineData("s", true)]
  [InlineData("s", false)]
  [InlineData("w", true)]
  [InlineData("w", false)]
  public void A_look_at_the_prop_stand_toggles_it(string side, bool propped) {
    BlockEntityBellyHelve helve = Built(side, propped);
    float rotateY = helve.Block.Shape.rotateY;
    (Vec3d lo, Vec3d hi) = DrawnBounds(
      "Prop/Stand",
      BellyHelveAimTests.ClipFor(propped)
    );
    Vec3d centre = lo.AddCopy(hi).Mul(0.5);
    BlockPos lower = PlacedCell((0, 1, -1), rotateY);

    foreach (double dx in new[] { 2.0, -2.0 }) {
      BlockSelection? sel = Aim(centre, rotateY, dx, out Vec3d eye);
      AssertToggles(
        helve,
        sel,
        lower,
        propped
          ? BlockBellyHelve.ProppedControl
          : BlockBellyHelve.PropOutControl,
        propped,
        $"stand {centre}, eye {eye}"
      );
    }
  }

  // Fails when the standing prop's outline is more than one box, or not the two cells' boxes joined: the
  // outline then shows a line where the prop crosses the cell face, from the cell the player is looking at.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_propped_prop_outlines_as_one_box_from_either_cell(string side) {
    BlockEntityBellyHelve helve = Built(side, true);
    float rotateY = helve.Block.Shape.rotateY;
    var table = BellyHelvePartTests.Table(BlockBellyHelve.ProppedControl);
    var corners = new List<Vec3d>();
    foreach (((int X, int Y, int Z) cell, Cuboidf box) in table)
      foreach (int corner in Enumerable.Range(0, 8))
        corners.Add(
          PlacedAt(
            new Vec3d(
              cell.X + ((corner & 1) == 0 ? box.X1 : box.X2),
              cell.Y + ((corner & 2) == 0 ? box.Y1 : box.Y2),
              cell.Z + ((corner & 4) == 0 ? box.Z1 : box.Z2)
            ),
            rotateY
          )
        );

    foreach ((int X, int Y, int Z) cell in table.Select(t => t.Cell)) {
      BlockPos hit = PlacedCell(cell, rotateY);
      Cuboidf[]? outline = ControlOutline.Boxes(
        _world.Accessor,
        hit,
        BlockBellyHelve.ProppedControl
      );

      Assert.NotNull(outline);
      Cuboidf only = Assert.Single(outline);
      var expected = new Cuboidf(
        (float)(corners.Min(c => c.X) - hit.X),
        (float)(corners.Min(c => c.Y) - hit.Y),
        (float)(corners.Min(c => c.Z) - hit.Z),
        (float)(corners.Max(c => c.X) - hit.X),
        (float)(corners.Max(c => c.Y) - hit.Y),
        (float)(corners.Max(c => c.Z) - hit.Z)
      );
      Assert.True(
        Same(only, expected),
        $"cell {cell}: {only}, wanted {expected}"
      );
    }
  }
}

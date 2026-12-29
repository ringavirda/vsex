using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The belly helve's selection as a player meets it: a ray from outside the footprint lands on one fixed
/// part, a control's outline being that control alone and the standards, cam ring and stock standing as id-less bodies,
/// the beam and head are never selected, and every construction stage has a part to click.</summary>
[Collection(IiexWorldCollection.Name)]
public class BellyHelvePartTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  // Set in from the corner so every ray stays at positive coordinates: the ray walk truncates its start to int.
  private readonly BlockPos _pos = shared.Cell(8).AddCopy(4, 0, 4);

  private BlockEntityBellyHelve Built(
    string side,
    bool propped,
    int completed = 6
  ) => BellyHelveAimTests.Build(_world, _pos, side, propped, completed);

  // The fixed parts as a player looks at them in the north frame, blocks from the principal's corner.
  private static readonly IReadOnlyDictionary<
    string,
    (string? Id, Vec3d From, Vec3d To, int Stage, (int X, int Y, int Z)[] Cells)
  > Parts = new Dictionary<
    string,
    (string?, Vec3d, Vec3d, int, (int X, int Y, int Z)[])
  > {
    ["standards"] = (
      null,
      new Vec3d(-3, 1.5, -2.5),
      new Vec3d(0.5, 1.5, -2.5),
      1,
      []
    ),
    ["camring"] = (
      null,
      new Vec3d(-3, 1.5, -1.5),
      new Vec3d(0.5, 1.5, -1.5),
      2,
      []
    ),
    ["propout"] = (
      "propout",
      new Vec3d(-3, 1 + 5 / 16.0, -1 + 13.5 / 16),
      new Vec3d(0.5, 1 + 5 / 16.0, -1 + 13.5 / 16),
      4,
      [(0, 1, -1)]
    ),
    ["anvil"] = (
      BlockBellyHelve.AnvilControl,
      new Vec3d(0.5, 1.25, 3),
      new Vec3d(0.5, 1.25, 0.5),
      5,
      [(0, 1, 0)]
    ),
    ["stock"] = (
      null,
      new Vec3d(0.5, 4, 0.5),
      new Vec3d(0.5, -0.5, 0.5),
      0,
      []
    ),
  };

  private BlockSelection? Look(Vec3d from, Vec3d to) =>
    new AABBIntersectionTest(
      new BellyHelveAimTests.Sight(_world)
    ).GetSelectedBlock(
      from.Clone().Add(_pos.X, _pos.Y, _pos.Z),
      to.Clone().Add(_pos.X, _pos.Y, _pos.Z)
    );

  private BlockSelection? Look(string part) =>
    Look(Parts[part].From, Parts[part].To);

  // The boxes the layout gives id, per cell offset from the principal.
  internal static List<((int X, int Y, int Z) Cell, Cuboidf Box)> Table(
    string id
  ) {
    JObject attributes = (JObject)
      DefinitionLayouts.Resolved(BlockBellyHelve.Definitions("iiex").Single())[
        "attributes"
      ]!;
    JObject principal = (JObject)attributes["principalCell"]!.DeepClone();
    principal["x"] = 0;
    principal["y"] = 0;
    principal["z"] = 0;
    return
    [
      .. attributes["fillerOffsets"]!
        .Cast<JObject>()
        .Append(principal)
        .SelectMany(r =>
          (CellBoxes.Read(new JsonObject(r))?.Controls ?? [])
            .Where(b => b.Id == id)
            .Select(b => (((int)r["x"]!, (int)r["y"]!, (int)r["z"]!), b.Box))
        ),
    ];
  }

  // Fails when a look at a fixed part misses that part's box, hits an id on an id-less body, or its outline is more
  // than the part's own boxes: a neighbour outlined with it, or a part that selects nothing.
  [Theory]
  [InlineData("standards")]
  [InlineData("camring")]
  [InlineData("propout")]
  [InlineData("anvil")]
  [InlineData("stock")]
  public void A_look_at_each_fixed_part_selects_that_part(string part) {
    Built("n", false, part == "stock" ? 0 : 6);

    BlockSelection? sel = Look(part);

    Assert.NotNull(sel);
    Assert.True(
      _world.Accessor.GetBlock(sel.Position) is BlockStructureFiller
        || sel.Position.Equals(_pos),
      $"hit {_world.Accessor.GetBlock(sel.Position).Code} at {sel.Position}"
    );
    Assert.Equal(Parts[part].Id, sel.SelectionBoxId);
    if (Parts[part].Id == null)
      return;

    Cuboidf[]? outline = ControlOutline.Boxes(
      _world.Accessor,
      sel.Position,
      part
    );
    Assert.NotNull(outline);
    List<((int X, int Y, int Z) Cell, Cuboidf Box)> table = Table(part);
    Assert.Equal(
      Parts[part].Cells.OrderBy(c => c),
      table.Select(t => t.Cell).Distinct().OrderBy(c => c)
    );
    var hit = (
      sel.Position.X - _pos.X,
      sel.Position.Y - _pos.Y,
      sel.Position.Z - _pos.Z
    );
    Cuboidf[] expected =
    [
      .. table.Select(t =>
        t.Box.Clone()
          .Translate(
            t.Cell.X - hit.Item1,
            t.Cell.Y - hit.Item2,
            t.Cell.Z - hit.Item3
          )
      ),
    ];
    Assert.Equal(expected.Length, outline.Length);
    foreach (Cuboidf box in expected)
      Assert.True(
        outline.Any(o => Same(o, box)),
        $"no outline box {box} among {string.Join(" ", outline.Select(o => o.ToString()))}"
      );
  }

  private static bool Same(Cuboidf a, Cuboidf b) =>
    Math.Abs(a.X1 - b.X1) < 1e-4
    && Math.Abs(a.Y1 - b.Y1) < 1e-4
    && Math.Abs(a.Z1 - b.Z1) < 1e-4
    && Math.Abs(a.X2 - b.X2) < 1e-4
    && Math.Abs(a.Y2 - b.Y2) < 1e-4
    && Math.Abs(a.Z2 - b.Z2) < 1e-4;

  // Fails when the beam, the head or the root carries a selection box in any pose: a ray along x through the
  // head, the beam in (0,2,0), (0,2,-2), (0,2,-1) or the root between the standard tops then lands on the cell.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_look_at_the_helve_beam_or_head_selects_nothing_of_the_helve(
    bool propped
  ) {
    Built("n", propped);

    foreach (
      (double y, double z) in new[]
      {
        (1.875, 0.5),
        (2.5, 0.5),
        (2.4, -1.5),
        (2.4, -0.5),
        (2.4, -2.2),
      }
    ) {
      BlockSelection? sel = Look(new Vec3d(-3, y, z), new Vec3d(3, y, z));

      Assert.True(
        sel == null,
        $"y {y} z {z} propped {propped}: box {sel?.SelectionBoxIndex} id {sel?.SelectionBoxId ?? "none"} at {sel?.Position}"
      );
    }
  }

  // Fails when a paid stage leaves no part to click, a part answers before its stage is paid, or the click on
  // the first hit is not the construction's.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  [InlineData(4)]
  [InlineData(5)]
  [InlineData(6)]
  public void Every_construction_stage_has_a_part_to_click(int completed) {
    BlockEntityBellyHelve helve = Built("n", false, completed);
    BlockSelection? first = null;

    foreach ((string part, var look) in Parts) {
      BlockSelection? sel = Look(part);
      string? hit = sel?.SelectionBoxId;
      if (look.Id != null && look.Stage > completed)
        Assert.NotEqual(look.Id, hit);
      else if (part == "stock" && completed >= 5)
        Assert.Equal(BlockBellyHelve.AnvilControl, hit);
      else if (look.Stage <= completed) {
        Assert.NotNull(sel);
        Assert.Equal(look.Id, hit);
      }
      if (sel != null)
        first ??= sel;
    }

    Assert.NotNull(first);
    var rcc = helve.GetBehavior<ExRightClickConstructable>();
    Assert.Equal(completed, rcc.CurrentCompletedStage);
    Assert.Equal(completed == 6, helve.IsConstructed);
    Block filler = _world.Accessor.GetBlock(first.Position);
    TestPlayer player = _world.Player();
    player.Hold(null);
    filler.OnBlockInteractStart(_world.World, player.Player, first);
    Assert.Equal(
      completed == 6 ? completed : completed + 1,
      rcc.CurrentCompletedStage
    );
  }
}

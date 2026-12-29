using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bulk and lump items of iiex drawn with their +Y up in the slot and on the ground, and the charging
/// box's and the shank ladle bowl's views dumped for extools' <c>item-views</c> when <c>EX_ITEM_VIEWS</c> names a
/// folder.</summary>
[Collection(SharedIiex.Name)]
public class BulkLumpUpViewsTests(SharedIiex shared) {
  private readonly TestWorld _world = shared.World;

  private bool DeclaresSlot(ViewGroup g) =>
    ItemViews.Compute(_world.Api, g.Representative) is not { } own
    || own.Gui.Rotation.X != g.Gui.Rotation.X
    || own.Gui.Rotation.Y != g.Gui.Rotation.Y
    || own.Gui.Rotation.Z != g.Gui.Rotation.Z;

  // Fails when a computed-view bulk or lump item with no tip, slot rotation or slot transform of its own leaves +Y down in the
  // slot (reads at or below 0) or on the ground (reads below -0.5); a declared view or a tool's working end fixes its up.
  [Fact]
  public void Every_bulk_and_lump_item_draws_its_up_face_up() {
    IReadOnlyList<ViewGroup> groups = ViewGates
      .Groups(_world, "iiex")
      .Where(g =>
        !g.IsBlock
        && g.Kind is ItemViewKind.Bulk or ItemViewKind.Lump
        && !DeclaresSlot(g)
        && g.Representative.Attributes?["itemViews"]?["tip"]?.Exists != true
        && g.Representative.Attributes?["itemViews"]?["guiRotation"]?.Exists
          != true
      )
      .ToList();
    Assert.NotEmpty(groups);
    string[] down = groups
      .Select(g => (Group: g, Up: ViewGates.UpFace(g)))
      .Where(g => g.Up.Gui <= 0 || g.Up.Ground < -0.5)
      .Select(g =>
        $"{g.Group.Codes[0]} [{g.Group.Kind}] slot {g.Up.Gui:0.00} ground {g.Up.Ground:0.00}"
      )
      .ToArray();
    Assert.True(down.Length == 0, string.Join("; ", down));
  }

  // Fails when the puddled ball's flat base, its -Y face, shows up in the slot or on the ground: its slot rotation
  // declares the view, so the bulk sweep above skips it. Reads the slot's up face above 0 and the ground's above -0.5.
  [Fact]
  public void The_puddled_ball_draws_its_up_face_up() {
    ViewGroup group = ViewGates
      .Groups(_world, "iiex")
      .Single(g => g.Codes.Contains("iiex:puddled-ironball"));
    (double Gui, double Ground) up = ViewGates.UpFace(group);
    Assert.True(
      up.Gui > 0 && up.Ground > -0.5,
      $"slot {up.Gui:0.00} ground {up.Ground:0.00}"
    );
  }

  // Fails when the charging box or the shank ladle bowl is undefined, computes no views, or is not written to the dump folder.
  [Theory]
  [InlineData("iiex:chargingbox")]
  [InlineData("iiex:shankladle-bowl")]
  public void The_charging_box_and_the_ladle_bowl_dump_their_views(string code) {
    Item item = _world.World.GetItem(new AssetLocation(code));
    Assert.True(item.Id != 0, $"{code} is not defined");
    ItemViewSet views = ItemViews.Compute(_world.Api, item)!;
    Assert.NotNull(views);
    string? path = ViewDump.Write(_world, "", code, item, views);
    Assert.True(
      path != null
        || Environment.GetEnvironmentVariable(ViewDump.DefaultVariable)
          is not { Length: > 0 },
      $"{code} was not written"
    );
  }
}

using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The rolling mill's castings worked at the bench top and the vice, and the ones used as cast.</summary>
[Collection(ItemViewsCollection.Name)]
public class RollingMillBenchTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private sealed record Placed(BlockEntityWorkbench Bench, TestPlayer Player);

  private ItemStack Stack(string code, int count = 1) =>
    new(shared.World.World.GetItem(new AssetLocation(code)), count);

  private Placed Bench() {
    TestWorld world = shared.World;
    var pos = new BlockPos(2, 1, 2);
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:crafting-workbench-n")
    );
    var bench = new BlockEntityWorkbench { Pos = pos, Block = block };
    world.Place(pos, block, bench);
    world.Initialize(bench);
    foreach (
      string tool in new[]
      {
        "game:hammer-copper",
        "game:chisel-iron",
        "iiex:file-iron",
        "iiex:scraper-iron",
        "iiex:calipers-iron",
        "iiex:handdrill-iron",
      }
    )
      world.World.GetItem(new AssetLocation(tool)).Durability = 100;
    RccFake.Complete(bench);
    Assert.True(bench.ViceFitted);
    return new Placed(bench, TestPlayer.Create(world));
  }

  // The click the filler of the vice's cell forwards to the bench, as the game sends it; a blank that lies on the
  // top, or the piece lying there, is clicked on the bench top, where the game takes it.
  private bool ClickVice(Placed p, bool shift = false) {
    var block = (BlockWorkbench)p.Bench.Block;
    if (p.Bench.TopLaid || p.Bench.LaysOnTop(p.Player.ActiveSlot.Itemstack))
      return block.OnBlockInteractStart(
        shared.World.World,
        p.Player.Player,
        new BlockSelection { Position = p.Bench.Pos.Copy() }
      );
    var sel = new BlockSelection {
      Position = p.Bench.Pos.Copy(),
      SelectionBoxId = BlockWorkbench.ViceControl,
    };
    BlockPos cell = p.Bench.Pos.AddCopy(
      ExOrientation.RotateOffset(new Vec3i(0, 0, 1), block.StructureAngle)
    );
    p.Player.Player.Entity.Controls.ShiftKey = shift;
    try {
      return ((IFillerInteractionTarget)block).OnFillerInteractStart(
        shared.World.World,
        p.Player.Player,
        sel,
        cell
      );
    } finally {
      p.Player.Player.Entity.Controls.ShiftKey = false;
    }
  }

  private void Seat(Placed p, ItemStack blank) {
    p.Bench.SetViceOpen(true);
    p.Player.Hold(blank);
    Assert.True(ClickVice(p));
    p.Player.Hold(null);
  }

  private void Work(Placed p, string tool, string? offhand, float seconds) {
    ItemStack? held = offhand == null ? null : Stack(offhand);
    if (held != null)
      held.StackSize = held.Collectible.Durability > 0 ? 1 : 2;
    p.Player.HoldOffHand(held);
    p.Player.Interact(p.Bench.Pos, Stack(tool), seconds: seconds);
    p.Player.Hold(null);
  }

  private void Drill(Placed p, int steps) {
    for (int i = 0; i < steps; i++)
      Work(p, "iiex:handdrill-iron", null, 6.2f);
  }

  private List<string> Cut(string blank, Action<Placed>? route = null) {
    Placed p = Bench();
    Seat(p, Stack(blank));
    route?.Invoke(p);
    foreach (ItemSlot slot in p.Player.Hotbar)
      slot.Itemstack = null;
    Assert.True(ClickVice(p));
    return
    [
      .. p
        .Player.Hotbar.Append(p.Player.ActiveSlot)
        .Where(s => !s.Empty)
        .Select(s => s.Itemstack.Collectible.Code.ToString()),
    ];
  }

  private void Scrape(Placed p) {
    Work(p, "iiex:scraper-iron", null, 3.2f);
    Work(p, "iiex:file-iron", null, 2.2f);
  }

  private void CutSeat(Placed p, bool chisel) {
    Drill(p, 1);
    if (chisel)
      Work(p, "game:chisel-iron", "game:hammer-copper", 3.2f);
    Work(p, "iiex:file-iron", null, 2.2f);
  }

  // Fails when a route for the bed or either apron is back, or an item worked from one exists. The mill's frame takes
  // the bed as cast and is the one recipe allowed to.
  [Theory]
  [InlineData("bed")]
  [InlineData("apron")]
  public void The_bed_and_aprons_have_no_bench_route(string part) {
    ItemStack cast = Stack($"iiex:cast-rollingmill-{part}");
    Assert.DoesNotContain(
      shared.World.World.GridRecipes,
      r =>
        r.Output?.Code?.ToString() != "iiex:forming-rollingmill-n"
        && r.ResolvedIngredients?.FirstOrDefault(i => i != null)
          is { } ingredient
        && ingredient.SatisfiesAsIngredient(cast)
    );
    Assert.Null(
      shared.World.World.GetItem(new AssetLocation($"iiex:rollingmill-{part}"))
    );
  }

  // Fails when the scraped standard needs a bolt-hole drill before the seat, or the seat's chisel step is dropped.
  [Fact]
  public void The_standard_cuts_only_its_seat_after_the_scrape() {
    List<string> scraped = Cut("iiex:cast-rollingmill-standard", Scrape);
    List<string> whole = Cut(
      "iiex:shaped-rollingmill-standard",
      p => CutSeat(p, true)
    );
    List<string> unchipped = Cut(
      "iiex:shaped-rollingmill-standard",
      p => CutSeat(p, false)
    );

    Assert.Contains("iiex:shaped-rollingmill-standard", scraped);
    Assert.Contains("iiex:rollingmill-standard", whole);
    Assert.DoesNotContain("iiex:rollingmill-standard", unchipped);
  }

  // Fails when a worked item leaves its casting's units or has no shape.
  [Fact]
  public void Worked_items_hold_their_castings_units() {
    Dictionary<string, int> expected = new() {
      [RollingMillBenchItemDefinitions.ShapedStandardCode] = 2580,
      [RollingMillBenchItemDefinitions.ShapedChockCode] = 330,
      [RollingMillBenchItemDefinitions.StandardCode] = 2580,
      [RollingMillBenchItemDefinitions.PinionStandCode] = 945,
    };

    foreach (
      ExItemDef def in RollingMillBenchItemDefinitions.Definitions("iiex")
    ) {
      JObject json = (JObject)def.ToJson();
      Assert.Equal(
        expected[def.Code],
        (int)json["attributes"]!["materialUnits"]!
      );
      Assert.NotNull((string?)json["shape"]!["base"]);
    }
    Assert.Equal(
      expected.Count,
      RollingMillBenchItemDefinitions.Definitions("iiex").Count()
    );
  }
}

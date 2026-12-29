using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The riveted pipe cap cut, drilled and dressed at the vice from one iron plate.</summary>
[Collection(ItemViewsCollection.Name)]
public class PipeCapTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PipeCapItemDefinitions).Assembly;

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
        "iiex:handdrill-iron",
      }
    )
      world.World.GetItem(new AssetLocation(tool)).Durability = 100;
    RccFake.Complete(bench);
    Assert.True(bench.ViceFitted);
    return new Placed(bench, TestPlayer.Create(world));
  }

  private bool ClickVice(Placed p) {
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
    return ((IFillerInteractionTarget)block).OnFillerInteractStart(
      shared.World.World,
      p.Player.Player,
      sel,
      cell
    );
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

  private void Drill(Placed p, int holes) =>
    Work(p, "iiex:handdrill-iron", null, (holes * 2f) + 0.2f);

  private void Chisel(Placed p, float seconds) =>
    Work(p, "game:chisel-iron", "game:hammer-copper", seconds);

  private void File(Placed p, float seconds) =>
    Work(p, "iiex:file-iron", null, seconds);

  private List<string> Cut(string blank, Action<Placed> route) {
    Placed p = Bench();
    Seat(p, Stack(blank));
    route(p);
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

  // Fails when the riveted cap's chisel, drill or file step is dropped from its sequence: each leaves the plate uncut,
  // undrilled or undressed and no cap comes off the vice.
  [Fact]
  public void PipeCapRiveted_RouteIsCutHoledDressed() {
    List<string> whole = Cut(
      "game:metalplate-iron",
      p => {
        Chisel(p, 3.2f);
        Drill(p, PipeCapItemDefinitions.RivetedHoles);
        File(p, 2.2f);
      }
    );
    List<string> uncut = Cut(
      "game:metalplate-iron",
      p => {
        Drill(p, PipeCapItemDefinitions.RivetedHoles);
        File(p, 2.2f);
      }
    );
    List<string> undrilled = Cut(
      "game:metalplate-iron",
      p => {
        Chisel(p, 3.2f);
        File(p, 2.2f);
      }
    );
    List<string> undressed = Cut(
      "game:metalplate-iron",
      p => {
        Chisel(p, 3.2f);
        Drill(p, PipeCapItemDefinitions.RivetedHoles);
      }
    );

    Assert.Contains("iiex:pipecap-riveted", whole);
    Assert.DoesNotContain("iiex:pipecap-riveted", uncut);
    Assert.DoesNotContain("iiex:pipecap-riveted", undrilled);
    Assert.DoesNotContain("iiex:pipecap-riveted", undressed);
  }

  // Fails when the drill step is any count but the drawing's eight bolt holes: seven strokes leave the cap short of a
  // hole, and the sequence's hit count is not the count the item declares.
  [Fact]
  public void PipeCapRiveted_HoleStepsMatchDrawing() {
    List<string> eight = Cut(
      "game:metalplate-iron",
      p => {
        Chisel(p, 3.2f);
        Drill(p, 8);
        File(p, 2.2f);
      }
    );
    List<string> seven = Cut(
      "game:metalplate-iron",
      p => {
        Chisel(p, 3.2f);
        Drill(p, 7);
        File(p, 2.2f);
      }
    );

    Assert.Equal(8, PipeCapItemDefinitions.RivetedHoles);
    Assert.Contains("iiex:pipecap-riveted", eight);
    Assert.DoesNotContain("iiex:pipecap-riveted", seven);
  }

  // Fails when the cap's recipe takes more than the one iron plate, or when the cut gives back anything but the cap and
  // one iron bit.
  [Fact]
  public void PipeCapRiveted_OnlyThePlateIsTaken() {
    Job route = JobRegistry.Shared.Find(
      "iiex:workbench-vice/riveted-pipe-cap"
    )!;

    JobStack plate = Assert.Single(route.Inputs);
    Assert.Equal("game:metalplate-*", plate.Code);
    Assert.Equal(1, plate.Quantity);

    List<string> made = Cut(
      "game:metalplate-iron",
      p => {
        Chisel(p, 3.2f);
        Drill(p, 8);
        File(p, 2.2f);
      }
    );

    Assert.Equal(
      ["game:metalbit-iron", "iiex:pipecap-riveted"],
      made.Distinct().Order().ToList()
    );
  }
}

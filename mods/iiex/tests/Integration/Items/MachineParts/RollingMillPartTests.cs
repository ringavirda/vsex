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

/// <summary>The rolling mill's smithed parts: their anvil plans and the nut plate and screw box finished at the vice.</summary>
[Collection(ItemViewsCollection.Name)]
public class RollingMillPartTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(RollingMillPartItemDefinitions).Assembly;

  private static JObject Plan(string code) =>
    (JObject)
      DefinitionGoldens
        .Collect("iiex", Iiex)
        .OfType<ExRecipeDef>()
        .Single(d => d.Category == "smithing" && d.Code == code)
        .ToJson();

  private static int Voxels(JObject plan) =>
    plan["pattern"]!
      .SelectMany(l => l)
      .Sum(r => ((string)r!).Count(c => c == '#'));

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

  private void Drill(Placed p) => Work(p, "iiex:handdrill-iron", null, 6.2f);

  private void Chisel(Placed p, int hits) =>
    Work(
      p,
      "game:chisel-iron",
      "game:hammer-copper",
      WorkbenchViceTests.Hits("game:chisel-iron", hits)
    );

  private void File(Placed p, int hits) =>
    Work(
      p,
      "iiex:file-iron",
      null,
      WorkbenchViceTests.Hits("iiex:file-iron", hits)
    );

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

  // Fails when a rolling mill part's code carries "wrench", which every block's rotate help and click take for a rotating wrench.
  [Fact]
  public void No_mill_part_is_taken_for_a_rotating_wrench() {
    foreach (
      ExItemDef def in RollingMillPartItemDefinitions.Definitions("iiex")
    )
      Assert.DoesNotContain("wrench", def.Code, StringComparison.Ordinal);
  }

  // Fails when a plan's voxel count is not the drawing's: the screw blank's 40, the screw key's 24, the nut plate blank's 19
  // and the screw box blank's 40.
  [Theory]
  [InlineData(RollingMillPartItemDefinitions.ScrewBlankCode, 40)]
  [InlineData(RollingMillPartItemDefinitions.ScrewKeyCode, 24)]
  [InlineData(RollingMillPartItemDefinitions.NutPlateBlankCode, 19)]
  [InlineData(RollingMillPartItemDefinitions.ScrewBoxBlankCode, 40)]
  public void Each_plan_matches_its_drawing(string code, int voxels) {
    Assert.Equal(voxels, Voxels(Plan(code)));
  }

  // Fails when the screw box blank is forged from any ingot but brass, or another part from any but iron.
  [Fact]
  public void The_screw_box_is_smithed_from_brass() {
    Assert.Equal(
      "game:ingot-brass",
      (string?)
        Plan(RollingMillPartItemDefinitions.ScrewBoxBlankCode)["ingredient"]![
          "code"
        ]
    );
    foreach (
      string code in new[]
      {
        RollingMillPartItemDefinitions.ScrewBlankCode,
        RollingMillPartItemDefinitions.ScrewKeyCode,
        RollingMillPartItemDefinitions.NutPlateBlankCode,
      }
    )
      Assert.Equal(
        "game:ingot-iron",
        (string?)Plan(code)["ingredient"]!["code"]
      );
  }

  // Fails when the nut plate's chisel step is dropped, so a drilled hole is filed round, or when its drill step is.
  [Fact]
  public void The_nut_plate_hole_is_drilled_then_squared() {
    List<string> whole = Cut(
      "iiex:rollingmill-nutplateblank",
      p => {
        Drill(p);
        Chisel(p, 3);
        File(p, 1);
      }
    );
    List<string> unsquared = Cut(
      "iiex:rollingmill-nutplateblank",
      p => {
        Drill(p);
        File(p, 1);
      }
    );

    Assert.Contains("iiex:rollingmill-nutplate", whole);
    Assert.Contains("game:metalbit-iron", whole);
    Assert.DoesNotContain("iiex:rollingmill-nutplate", unsquared);
  }

  // Fails when the screw box's file step is dropped, so the chiselled hexagon is left rough.
  [Fact]
  public void The_screw_box_hexagon_is_chiselled_and_filed() {
    List<string> whole = Cut(
      "iiex:rollingmill-screwboxblank-threaded",
      p => {
        Chisel(p, 11);
        File(p, 4);
      }
    );
    List<string> unfiled = Cut(
      "iiex:rollingmill-screwboxblank-threaded",
      p => Chisel(p, 11)
    );

    Assert.Contains("iiex:rollingmill-screwbox", whole);
    Assert.Contains("game:metalbit-brass", whole);
    Assert.DoesNotContain("iiex:rollingmill-screwbox", unfiled);
  }

  // Fails when the unthreaded screw box blank has a vice route to the screw box.
  [Fact]
  public void The_screw_box_bore_has_no_bench_thread() {
    List<string> made = Cut(
      "iiex:rollingmill-screwboxblank",
      p => {
        Drill(p);
        Chisel(p, 11);
        File(p, 4);
        Chisel(p, 11);
        File(p, 4);
      }
    );

    Assert.DoesNotContain("iiex:rollingmill-screwbox", made);
    Assert.DoesNotContain("iiex:rollingmill-screwboxblank-threaded", made);
  }

  // Fails when the chock needs fewer than its two drill steps to become the safety cap.
  [Fact]
  public void The_safety_cap_is_a_bored_chock_with_two_studs() {
    List<string> whole = Cut(
      "iiex:rollingmill-chock",
      p => {
        Drill(p);
        Drill(p);
      }
    );
    List<string> onehole = Cut("iiex:rollingmill-chock", Drill);

    Assert.Contains("iiex:rollingmill-safetycap", whole);
    Assert.Contains("iiex:metalbit-castiron", whole);
    Assert.DoesNotContain("iiex:rollingmill-safetycap", onehole);
  }

  // Fails when any grid recipe outputs the screw or the chock, or the scraped chock has a vice route to the bored one.
  [Fact]
  public void Lathe_outputs_have_no_hand_route() {
    string[] lathe =
    [
      "iiex:" + RollingMillPartItemDefinitions.ScrewCode,
      "iiex:" + RollingMillPartItemDefinitions.ChockCode,
    ];
    List<string> made = DefinitionGoldens
      .Collect("iiex", Iiex)
      .OfType<ExRecipeDef>()
      .Where(d => d.Category == "grid")
      .SelectMany(d => d.ToJson().SelectTokens("$..output.code"))
      .Select(t => (string)t!)
      .Where(lathe.Contains)
      .ToList();
    List<string> cut = Cut(
      "iiex:shaped-rollingmill-chock",
      p => {
        Drill(p);
        Drill(p);
        Chisel(p, 3);
        File(p, 1);
      }
    );

    Assert.Empty(made);
    Assert.DoesNotContain("iiex:rollingmill-chock", cut);
    Assert.DoesNotContain("iiex:rollingmill-safetycap", cut);
  }
}

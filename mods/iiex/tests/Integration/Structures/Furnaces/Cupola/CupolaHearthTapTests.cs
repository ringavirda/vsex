using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The built cupola hearth's two taps: the iron tap at (-1, 1, 0) and the slag hole at (1, 1, 0), found by
/// their cells, opened with the rabble, taking the ladle and pouring at their spouts.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class CupolaHearthTapTests {
  private const string Iron = "game:ingot-iron";

  private sealed record Rig(
    BlockEntityCupolaFurnace Furnace,
    TestWorld World,
    BlockPos IronCell,
    BlockPos EastCell,
    BlockPos RingCell
  );

  private static Rig Stood(string side = "north") {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem("iiex:" + PuddlingToolItemDefinitions.RabbleCode);
    var furnace = new BlockEntityCupolaFurnace {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(
        new BlockCupolaHearth(),
        $"iiex:furnace-cupolahearth-{side[0]}",
        1,
        ("type", "cupolahearth"),
        ("side", side)
      ),
    };
    world.Place(furnace.Pos, furnace.Block, furnace);
    world.Attach(furnace);
    world.Initialize(furnace);
    int angle = ExpandedLib.Helpers.ExOrientation.AngleFromSide(side);
    var rig = new Rig(
      furnace,
      world,
      ExpandedLib.Helpers.ExOrientation.GlobalPos(furnace.Pos, -1, 1, 0, angle),
      ExpandedLib.Helpers.ExOrientation.GlobalPos(furnace.Pos, 1, 1, 0, angle),
      ExpandedLib.Helpers.ExOrientation.GlobalPos(furnace.Pos, 1, 0, 1, angle)
    );
    foreach (
      BlockPos cell in new[] { rig.IronCell, rig.EastCell, rig.RingCell }
    ) {
      var filler = new BlockEntityStructureFiller {
        Principal = furnace.Pos.Copy(),
      };
      world.Place(
        cell,
        TestBlocks.Configure(new Block(), "iiex:filler", 2),
        filler
      );
      world.Attach(filler);
    }
    return rig;
  }

  private static IServerPlayer Player(ItemStack? held = null) {
    var slot = new DummySlot(held);
    var player = Substitute.For<IServerPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    entity.RightHandItemSlot.Returns(slot);
    player.Entity.Returns(entity);
    player.InventoryManager.ActiveHotbarSlot.Returns(slot);
    player.WorldData.CurrentGameMode.Returns(EnumGameMode.Survival);
    return player;
  }

  private static float TurnOf(FurnaceTapHole hole) =>
    (float)
      ReflectionHelpers.GetField(
        MoltenFlowGuards.PortStream(hole, "_port"),
        "_fixedTurn"
      )!;

  // Fails when the iron tap has other than one control box in its own cell, or another cell has one (mutation:
  // the irontap row removed from the layout file).
  [Fact]
  public void The_iron_tap_has_the_one_tap_control_box() {
    foreach (
      ((int X, int Y, int Z) cell, CellBoxes boxes) in LayoutCells.Of(
        BlockCupolaHearth.Definitions("iiex").Single()
      )
    ) {
      string[] taps =
      [
        .. (boxes.Controls ?? [])
          .Select(c => c.Id)
          .Where(id => id is "irontap" or "slaghole"),
      ];
      string[] expected = cell == (-1, 1, 0) ? ["irontap"] : [];
      Assert.Equal(expected, taps);
    }
  }

  // Fails when TapAt is not overridden: a part cell of the hearth then answers null and the furnace finds no tap.
  [Fact]
  public void TapAt_ReturnsTheHearthHole() {
    Rig rig = Stood();

    Assert.Same(rig.Furnace.IronHole, rig.Furnace.TapAt(rig.IronCell));
    Assert.Null(rig.Furnace.TapAt(rig.EastCell));
    Assert.Null(rig.Furnace.TapAt(rig.RingCell));
    Assert.True(rig.Furnace.IronHole.IsPlugged);
  }

  // Fails when a hosted hole answers its host's position: the tap then sits in the principal's cell.
  [Fact]
  public void HostedHole_PosIsItsCell() {
    Rig rig = Stood("east");

    Assert.Equal(rig.IronCell, rig.Furnace.IronHole.Pos);
    Assert.NotEqual(rig.Furnace.Pos, rig.Furnace.IronHole.Pos);
    Assert.Equal(new BlockPos(0, 17, -1), rig.IronCell);
  }

  // Fails when a built hearth sends a click on the iron tap to the construction payment: the rabble then opens nothing.
  [Fact]
  public void Rabble_OpensTheIronTap() {
    Rig rig = Stood();
    var rabble = new ItemStack(
      rig.World.World.GetItem(
        new AssetLocation("iiex:" + PuddlingToolItemDefinitions.RabbleCode)
      )!
    );

    bool handled = (
      (IFillerInteractionTarget)rig.Furnace.Block
    ).OnFillerInteractStart(
      rig.World.World,
      Player(rabble),
      new BlockSelection { Position = rig.Furnace.Pos.Copy() },
      rig.IronCell
    );

    Assert.True(handled);
    Assert.False(rig.Furnace.IronHole.IsPlugged);
  }

  private static ItemStack Rabble(Rig rig) =>
    new(
      rig.World.World.GetItem(
        new AssetLocation("iiex:" + PuddlingToolItemDefinitions.RabbleCode)
      )!
    );

  // Fails when the tap's own box stops answering: a click on the iron tap's id then leaves it plugged, or its help
  // is empty.
  [Fact]
  public void TapBox_AtATapCell_OpensTheTapAndShowsItsHelp() {
    Rig rig = Stood();
    var block = (IFillerInteractionTarget)rig.Furnace.Block;
    var tap = new BlockSelection {
      Position = rig.Furnace.Pos.Copy(),
      SelectionBoxId = BlockCupolaHearth.IronTapControl,
    };

    bool handled = block.OnFillerInteractStart(
      rig.World.World,
      Player(Rabble(rig)),
      tap,
      rig.IronCell
    );

    Assert.True(handled);
    Assert.False(rig.Furnace.IronHole.IsPlugged);
    Assert.NotEmpty(
      block.GetFillerInteractionHelp(rig.World.World, tap, null!, rig.IronCell)
    );
  }

  // Fails when the ladle is taken at every cell of a built hearth, not only at the two taps.
  [Fact]
  public void Ladle_IsTaken_AtATapCell() {
    Rig rig = Stood();
    Block ladle = TestBlocks.Configure(
      new BlockShankLadle(),
      "iiex:molten-shankladle-riveted-dried-n",
      3,
      ("construction", "riveted"),
      ("daub", "dried"),
      ("side", "n")
    );
    rig.World.Register(ladle);
    IServerPlayer player = Player(new ItemStack(ladle));
    var block = (IFillerInteractionTarget)rig.Furnace.Block;

    Assert.True(block.TakesHeldBlock(rig.World.World, player, rig.IronCell));
    Assert.True(block.TakesHeldBlock(rig.World.World, player, rig.IronCell));
    Assert.False(block.TakesHeldBlock(rig.World.World, player, rig.RingCell));
  }

  // Fails when the client takes a ladle the tap leaves to its own placement (no support under the spout), or
  // passes one refused with a message (wet, or the spout cell taken).
  [Theory]
  [InlineData(true, "dried", false, false, false)]
  [InlineData(false, "dried", false, false, false)]
  [InlineData(true, "wet", false, false, true)]
  [InlineData(false, "wet", false, false, true)]
  [InlineData(true, "dried", true, true, true)]
  [InlineData(false, "dried", true, true, true)]
  public void LadleClick_IsTheTapsOnlyWhereItParksOrIsRefused(
    bool client,
    string daub,
    bool supported,
    bool taken,
    bool expected
  ) {
    Rig rig = Stood();
    rig.World.World.Side.Returns(
      client ? EnumAppSide.Client : EnumAppSide.Server
    );
    rig.World.Register(rig.World.Filler);
    Block ladle = TestBlocks.Configure(
      new BlockShankLadle(),
      $"iiex:molten-shankladle-riveted-{daub}-n",
      3,
      ("construction", "riveted"),
      ("daub", daub),
      ("side", "n")
    );
    rig.World.Register(ladle);
    BlockPos spout = rig.Furnace.IronHole.SpoutPos()!;
    if (supported)
      rig.World.Place(
        spout.DownCopy(),
        TestBlocks.Configure(new Block(), "game:rock-granite", 953)
      );
    if (taken)
      rig.World.Place(
        spout,
        TestBlocks.Configure(new Block(), "game:rock-basalt", 954)
      );

    bool handled = (
      (IFillerInteractionTarget)rig.Furnace.Block
    ).OnFillerInteractStart(
      rig.World.World,
      Player(new ItemStack(ladle)),
      new BlockSelection { Position = rig.Furnace.Pos.Copy() },
      rig.IronCell
    );

    Assert.Equal(expected, handled);
  }

  // Fails when the client passes a charge offered to an unbuilt hearth, so the server never says why.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void UnbuiltHearth_TakesAChargeClick(bool client) {
    Rig rig = Stood();
    rig.World.World.Side.Returns(
      client ? EnumAppSide.Client : EnumAppSide.Server
    );
    PuddlingHearthBuildTests.Unbuild(rig.Furnace);
    var coke = new ItemStack(rig.World.RegisterItem("game:coke"));

    Assert.True(
      rig.Furnace.Block.OnBlockInteractStart(
        rig.World.World,
        Player(coke),
        new BlockSelection { Position = rig.Furnace.Pos.Copy() }
      )
    );
  }

  // Fails when a built hearth takes a click with an item away from its tap-holes, or passes an empty hand there.
  [Theory]
  [InlineData(true, true)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(false, false)]
  public void AnUnusedItem_PassesTheBuiltHearth(bool client, bool holding) {
    Rig rig = Stood();
    rig.World.World.Side.Returns(
      client ? EnumAppSide.Client : EnumAppSide.Server
    );
    ItemStack? held = holding
      ? new ItemStack(rig.World.RegisterItem("game:stick"))
      : null;

    Assert.Equal(
      !holding,
      ((IFillerInteractionTarget)rig.Furnace.Block).OnFillerInteractStart(
        rig.World.World,
        Player(held),
        new BlockSelection { Position = rig.Furnace.Pos.Copy() },
        rig.RingCell
      )
    );
  }

  // Fails when the pose names the hit cell, not the spout: the ghost stands in the tap-hole's face while the
  // ladle parks under the spout.
  [Theory]
  [InlineData("iron")]
  public void Ladle_PreviewsAtTheSpoutCell(string hole) {
    Rig rig = Stood();
    rig.World.Register(rig.World.Filler);
    Block ladle = TestBlocks.Configure(
      new BlockShankLadle(),
      "iiex:molten-shankladle-riveted-dried-n",
      3,
      ("construction", "riveted"),
      ("daub", "dried"),
      ("side", "n")
    );
    rig.World.Register(ladle);
    IServerPlayer player = Player(new ItemStack(ladle));
    FurnaceTapHole tap = rig.Furnace.IronHole;
    var block = (IFillerInteractionTarget)rig.Furnace.Block;

    var pose = block.ParkedPose(
      rig.World.World,
      player,
      new BlockSelection { Position = tap.Pos.Copy(), Face = BlockFacing.UP }
    );

    Assert.Equal(tap.SpoutPos(), pose!.Value.Cell);
    Assert.NotEqual(tap.Pos, pose.Value.Cell);
    Assert.Same(ladle, pose.Value.Placed);
  }

  // Fails when a wet ladle previews as a fit: the click refuses it with the wet error.
  [Fact]
  public void WetLadle_PreviewsRefusedAtTheSpoutCell() {
    Rig rig = Stood();
    Block ladle = TestBlocks.Configure(
      new BlockShankLadle(),
      "iiex:molten-shankladle-riveted-wet-n",
      3,
      ("construction", "riveted"),
      ("daub", "wet"),
      ("side", "n")
    );
    rig.World.Register(ladle);
    IServerPlayer player = Player(new ItemStack(ladle));
    var block = (IFillerInteractionTarget)rig.Furnace.Block;

    var pose = block.ParkedPose(
      rig.World.World,
      player,
      new BlockSelection {
        Position = rig.Furnace.IronHole.Pos.Copy(),
        Face = BlockFacing.UP,
      }
    );

    Assert.Equal("game:ingameerror-iiex-ladlewet", pose!.Value.Refusal);
  }

  // Fails when a spout or its turn is wrong: the pour lands in another cell, or the hole is turned without the
  // quarter that carries the shape's +z lip out of the tap.
  [Theory]
  [InlineData("iron", "north", -2, 16, 0, 270f)]
  [InlineData("iron", "east", 0, 16, -2, 180f)]
  public void Drain_PoursAtTheSpout(
    string hole,
    string side,
    int x,
    int y,
    int z,
    float turnDegrees
  ) {
    Rig rig = Stood(side);
    var start = new BlockEntityMoltenCanalStart {
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanalstart-ns",
        4,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    rig.World.Place(new BlockPos(x, y, z), start.Block, start);
    rig.World.Attach(start);
    FurnaceTapHole tap = rig.Furnace.IronHole;
    tap.SetPlugged(false);

    int accepted = tap.TryPourMetal(
      new ItemStack(rig.World.World.GetItem(new AssetLocation(Iron))!, 20),
      1400f
    );

    Assert.True(accepted > 0);
    Assert.True(start.CellAmount > 0);
    Assert.Equal(turnDegrees * MathF.PI / 180f, TurnOf(tap), 0.001f);
  }

  // Fails when a pouring tap draws no surface on its trough, or draws it short of the hearth's end of the hole, past
  // the stream, off the lining's top or after the pour has stopped (mutation: IronSpout's run ended at the wall's face).
  [Theory]
  [InlineData("iron", -2, 2f, 0f)]
  public void Pour_LaysASurfaceOnTheTroughFromInsideTheHoleToTheLip(
    string hole,
    int x,
    float liningTop,
    float holeZ
  ) {
    Rig rig = Stood();
    var start = new BlockEntityMoltenCanalStart {
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanalstart-ns",
        4,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    rig.World.Place(new BlockPos(x, 16, 0), start.Block, start);
    rig.World.Attach(start);
    FurnaceTapHole tap = rig.Furnace.IronHole;
    tap.SetPlugged(false);
    Assert.Null(tap.Surface);

    tap.TryPourMetal(
      new ItemStack(rig.World.World.GetItem(new AssetLocation(Iron))!, 20),
      1400f
    );

    var spout = (MoltenSpout)
      ReflectionHelpers.GetField(
        MoltenFlowGuards.PortStream(tap, "_port"),
        "_fixedSpout"
      )!;
    Cuboidf surface = tap.Surface!;
    Assert.Equal(
      spout.Lip.Z + (spout.Lip.Z < 0 ? -spout.Depth : spout.Depth) / 2f,
      spout.Lip.Z < 0 ? surface.Z1 : surface.Z2
    );
    Assert.Equal(holeZ, spout.Lip.Z < 0 ? surface.Z2 : surface.Z1);
    Assert.Equal(liningTop, surface.Y1);
    Assert.Equal(spout.SurfaceY, surface.Y2);

    tap.EndPour();
    Assert.Null(tap.Surface);
  }

  private static string Info(CupolaRig rig, BlockPos? looked) {
    var player = Substitute.For<IPlayer>();
    player.CurrentBlockSelection.Returns(
      looked is null ? null : new BlockSelection { Position = looked.Copy() }
    );
    var sb = new System.Text.StringBuilder();
    rig.Furnace.GetBlockInfo(player, sb);
    return sb.ToString();
  }

  private static bool ShowsTap(string iron) {
    try {
      TestLang
        .Service.Received()
        .Get(
          Arg.Is<string>(k => k == IiexLang.CupolaInfoTap),
          Arg.Is<object[]>(a => a.Length == 1 && (string)a[0] == iron)
        );
      return true;
    } catch (Exception) {
      return false;
    }
  }

  // Fails when the tap line reads a frozen state (mutant: AppendTapsLine passes tap-closed always).
  [Fact]
  public void TheTapLine_ReadsTheTapsState() {
    var rig = new CupolaRig(charge: -1);
    TestLang.Service.ClearReceivedCalls();
    Info(rig, rig.Furnace.IronHole.Pos);
    Assert.True(ShowsTap("iiex:tap-closed"));

    rig.Furnace.IronHole.SetPlugged(false);
    TestLang.Service.ClearReceivedCalls();
    Info(rig, rig.Furnace.Pos);
    Assert.True(ShowsTap("iiex:tap-open"));
  }

  // Fails when the tap's own problem is shown on a hearth cell that is no tap, or frozen in the cached text (mutant:
  // ProblemLine answers the no-canal line for a null tap).
  [Fact]
  public void OtherHearthCell_ShowsNoTapProblem() {
    var rig = new CupolaRig().FeedBlast().Tick();
    rig.Furnace.IronHole.SetPlugged(false);
    Assert.Contains(
      "iiex:tap-err-nocanal",
      Info(rig, rig.Furnace.IronHole.Pos)
    );

    string text = Info(rig, rig.Furnace.Pos);

    Assert.DoesNotContain("iiex:tap-err-nocanal", text);
    Assert.Contains(IiexLang.BfInfoReady, text);
  }

  // Fails when the cupola keeps the slag notch as its iron capacity (mutant: the IronCapacityUnits override
  // removed: 5120) or counts the slag's share as iron (mutant: IronShare answers its argument: 8960).
  [Fact]
  public void The_hearth_holds_8960_u_to_the_tuyeres_8670_of_it_iron() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = new CupolaRig(charge: -1);

    Assert.Equal(8960, rig.Furnace.PoolCapacityUnits);
    Assert.Equal(8670, rig.Furnace.IronCapacityUnits);
    rig.SetMoltenCastIron(8670);
    Assert.Contains("Iron: 8670 of 8670 u", HearthPanel(rig));
  }

  private static string Info(CupolaRig rig) => FurnaceInfo.Read(rig.Furnace);

  private static string HearthPanel(CupolaRig rig) =>
    FurnaceInfo.Read(rig.Furnace, null, false);

  // Fails when the uid is lost between the click and the fire of the slag that falls on a wooden floor (mutants:
  // FurnaceTapVerbs opens for nobody; FurnaceTapHole.DropToFloor passes nobody).
  [Fact]
  public void Slag_let_out_with_the_rabble_burns_in_the_clickers_name() {
    Rig rig = Stood();
    rig.World.RegisterItem("game:ingot-slag", 1500f);
    TestPlayer opener = rig.World.Player("opener");
    opener.Hold(Rabble(rig));
    BlockPos spout = rig.Furnace.IronHole.SpoutPos()!;
    SpillRig.LayPlanks(rig.World, spout);

    Assert.True(
      ((IFillerInteractionTarget)rig.Furnace.Block).OnFillerInteractStart(
        rig.World.World,
        opener.Player,
        new BlockSelection { Position = rig.Furnace.Pos.Copy() },
        rig.IronCell
      )
    );
    ItemStack slag = MoltenMetal.CreateStack(
      rig.World.World,
      "game:ingot-slag",
      1450f
    )!;
    slag.StackSize = 20;

    rig.Furnace.Pool.AddLiquid(PoolMaterial.Slag, 300, 1600f);

    Assert.Equal(20, rig.Furnace.IronHole.TryPourMetal(slag, 1450f));
    Assert.Equal("opener", SpillRig.FireStarter(rig.World, spout));
  }
}

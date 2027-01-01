using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Events;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.SmokeStackSite;

namespace IronIndustryExpanded.Tests;

/// <summary>The trowel and the hammer on a laid junction: the side they turn, what they leave, and the run that sees it.</summary>
[Collection(ItemViewsCollection.Name)]
public class FlueTrowelTests : IClassFixture<SmokeStackSite.Loaded> {
  public static TheoryData<string> Sides =>
    [.. BlockFacing.ALLFACES.Select(f => f.Code)];

  private const string Trowel = "iiex:trowel-iron";
  private const string Hammer = "game:hammer-iron";

  private static TestPlayer Mason(string tool = Trowel) {
    TestPlayer player = World.Player("flue-mason");
    player.GameMode = EnumGameMode.Survival;
    player.Entity.Controls.CtrlKey = false;
    player.Hold(new ItemStack(World.World.GetItem(new AssetLocation(tool))));
    return player;
  }

  // The hammer's click, which the junction takes; returns what the block answered.
  private static bool Strike(
    TestPlayer player,
    BlockPos at,
    BlockFacing face,
    bool ctrl = false
  ) {
    player.Entity.Controls.CtrlKey = ctrl;
    return World
      .GetBlock(at)
      .OnBlockInteractStart(
        World.World,
        player.Player,
        new BlockSelection {
          Position = at,
          Face = face,
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
        }
      );
  }

  private static void Press(
    TestPlayer player,
    BlockPos at,
    BlockFacing face,
    bool ctrl = false,
    bool firstEvent = true
  ) {
    player.Entity.Controls.CtrlKey = ctrl;
    var handling = EnumHandHandling.NotHandled;
    player.ActiveSlot.Itemstack!.Collectible.OnHeldInteractStart(
      player.ActiveSlot,
      player.Entity,
      new BlockSelection {
        Position = at,
        Face = face,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      },
      null!,
      firstEvent,
      ref handling
    );
    Assert.Equal(EnumHandHandling.PreventDefault, handling);
  }

  private static string OpenAt(BlockPos at) =>
    World.GetBlock(at).Variant["orientation"];

  // Fails when a click turns another side, costs a use, or turns the side the other way (mutants: the CtrlKey arm of
  // SideTurnedBy dropped; the OpensTo test of CloseSide or of OpenSide dropped).
  [Theory]
  [MemberData(nameof(Sides))]
  public void The_trowel_closes_a_side_and_the_hammer_opens_it(string side) {
    BlockFacing face = BlockFacing.FromCode(side);
    foreach (bool ctrl in new[] { false, true }) {
      BlockPos at = Origin();
      Set(at, "iiex:flue-junction-red-neswud");
      char turned = (ctrl ? face.Opposite : face).Code[0];
      string closed = "neswud".Replace($"{turned}", "");

      TestPlayer player = Mason(Hammer);
      ItemStack hammer = player.ActiveSlot.Itemstack!;
      int blows = hammer.Collectible.GetRemainingDurability(hammer);
      Assert.True(Strike(player, at, face, ctrl));
      Assert.Equal("neswud", OpenAt(at));

      player = Mason();
      ItemStack trowel = player.ActiveSlot.Itemstack!;
      int uses = trowel.Collectible.GetRemainingDurability(trowel);
      Press(player, at, face, ctrl);
      Assert.Equal(closed, OpenAt(at));
      Press(player, at, face, ctrl);
      Assert.Equal(closed, OpenAt(at));
      Assert.Equal(uses, trowel.Collectible.GetRemainingDurability(trowel));

      player = Mason(Hammer);
      Assert.True(Strike(player, at, face, ctrl));
      Assert.Equal("neswud", OpenAt(at));
      Assert.Equal(blows, hammer.Collectible.GetRemainingDurability(hammer));
    }
  }

  // Fails when another tool than the hammer opens a side, or a straight answers the hammer (mutants: the GetTool test
  // or the IsJunction test of OnBlockInteractStart dropped).
  [Fact]
  public void Only_a_hammer_opens_a_side_and_only_on_a_junction() {
    BlockPos at = Origin();
    Set(at, "iiex:flue-junction-red-ne");
    Assert.False(Strike(Mason("game:wrench-iron"), at, BlockFacing.UP));
    Assert.Equal("ne", OpenAt(at));
    Set(at, "iiex:flue-straight-red-we");
    Assert.False(Strike(Mason(Hammer), at, BlockFacing.UP));
  }

  // Fails when a held trowel button turns a side again (mutant: the firstEvent test of ItemTrowel dropped).
  [Fact]
  public void A_held_button_closes_nothing_more() {
    BlockPos at = Origin();
    Set(at, "iiex:flue-junction-red-neswud");
    Press(Mason(), at, BlockFacing.NORTH, firstEvent: false);
    Assert.Equal("neswud", OpenAt(at));
  }

  // Fails when a state has no way on: every side of every state is turned (mutant: letters joined in the order clicked).
  [Fact]
  public void Every_state_turns_into_the_state_with_that_side_changed() {
    foreach (string open in BrickFlueDefinitions.Junctions) {
      var flue = (BlockBrickFlue)Named("iiex:flue-junction-red-" + open);
      foreach (BlockFacing face in BlockFacing.ALLFACES) {
        Block? turned = flue.WithSideTurned(World.World, face);
        if (open == face.Code[..1]) {
          Assert.Null(turned);
          continue;
        }
        var next = Assert.IsType<BlockBrickFlue>(turned);
        Assert.All(
          BlockFacing.ALLFACES,
          f => Assert.Equal(flue.OpensTo(f) != (f == face), next.OpensTo(f))
        );
      }
    }
  }

  // Fails when the last open side closes (mutant: IsLastOpen always false finds no block to set, or an unnamed one).
  [Theory]
  [MemberData(nameof(Sides))]
  public void The_last_open_side_stays(string side) {
    BlockPos at = Origin();
    Set(at, "iiex:flue-junction-red-" + side[0]);

    Press(Mason(), at, BlockFacing.FromCode(side));

    Assert.Equal(side[..1], OpenAt(at));
  }

  // Fails when a claim does not keep the junction (mutant: Protection.Refuses dropped from TurnSide).
  [Fact]
  public void A_claim_keeps_the_junction() {
    BlockPos at = Origin();
    Set(at, "iiex:flue-junction-red-neswud");
    TestPlayer player = Mason();
    bool shut = true;
    World
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(_ => !shut);
    World
      .World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(_ =>
        shut
          ? EnumWorldAccessResponse.LandClaimed
          : EnumWorldAccessResponse.Granted
      );
    try {
      Press(player, at, BlockFacing.NORTH);
      Assert.Equal("neswud", OpenAt(at));
    } finally {
      shut = false;
    }
    Press(player, at, BlockFacing.NORTH);
    Assert.Equal("eswud", OpenAt(at));

    player = Mason(Hammer);
    shut = true;
    try {
      Strike(player, at, BlockFacing.NORTH);
      Assert.Equal("eswud", OpenAt(at));
    } finally {
      shut = false;
    }
  }

  // Fails when a side of a straight turns it into another block.
  [Fact]
  public void A_straight_has_no_side_to_turn() =>
    Assert.All(
      BlockFacing.ALLFACES,
      f =>
        Assert.Null(
          ((BlockBrickFlue)Named("iiex:flue-straight-red-ud")).WithSideTurned(
            World.World,
            f
          )
        )
    );

  // Fails when the draught or the run outlives a side closed between the fire and the stack, or an opened side is no
  // open end (mutant: FlueRun.IsUnchanged always true).
  [Fact]
  public void A_closed_side_cuts_the_fire_off_at_once() {
    Stack stack = Closed("bbbbbbbb");
    Fire fire = Join(stack, -1, 0, "f")[0];
    Assert.True(stack.Whole());
    BlockPos behind = stack.At(-2, 0, 1);
    Assert.True(((BlockBrickFlue)World.GetBlock(behind)).IsJunction);
    Tick(stack);
    float share = ShareOf(stack, fire);
    Assert.True(share > 0f);

    BlockFacing toFire = BlockFacing.FromNormal(
      fire.Opening.Cell.SubCopy(behind).AsVec3i
    );
    TestPlayer player = Mason();
    Press(player, behind, toFire);
    Tick(stack);
    Assert.Equal(0f, ShareOf(stack, fire));
    Assert.DoesNotContain(
      FlueRun.Through(World.Accessor, behind)!.Inlets,
      i => i.Opening?.Cell.Equals(fire.Opening.Cell) == true
    );

    player = Mason(Hammer);
    Strike(player, behind, toFire);
    Tick(stack);
    Assert.Equal(share, ShareOf(stack, fire));

    Strike(player, behind, BlockFacing.UP);
    Assert.Contains(
      FlueRun.Through(World.Accessor, behind)!.OpenEnds,
      e => e.Cell.Equals(behind) && e.Face == BlockFacing.UP
    );
  }

  // Fails when a side the trowel closes still counts as an open end (mutant: OpensTo true for every side of a junction).
  [Fact]
  public void A_closed_spare_side_gives_the_draught_back() {
    Stack stack = Closed("bbbbbbbb");
    Fire fire = Join(stack, -1, 0, "f")[0];
    Assert.True(stack.Whole());
    BlockPos behind = stack.At(-2, 0, 1);
    Tick(stack);
    float whole = ShareOf(stack, fire);

    Strike(Mason(Hammer), behind, BlockFacing.UP);
    Tick(stack);
    Assert.Equal(0f, ShareOf(stack, fire));

    Press(Mason(), behind, BlockFacing.UP);
    Tick(stack);
    Assert.Equal(whole, ShareOf(stack, fire));
  }

  // Fails when the last open side stays without a word, or another side has one (mutant: the TriggerIngameError call of
  // TurnSide dropped; IsLastOpen dropped before it).
  [Theory]
  [InlineData("n", true)]
  [InlineData("ne", false)]
  public void The_client_says_why_the_last_open_side_stays(
    string open,
    bool last
  ) {
    using IDisposable lang = RealLang.Use("en");
    BlockPos at = Origin();
    Set(at, "iiex:flue-junction-red-" + open);
    TestPlayer player = Mason();
    player.Entity.World = World.ClientApi.World;
    World.ClientApi.ClearReceivedCalls();

    Press(player, at, BlockFacing.NORTH);

    Assert.Equal(
      last ? new[] { "iiex-flue-lastside: The last open side stays open" } : [],
      World
        .ClientApi.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "TriggerIngameError")
        .Select(c => $"{c.GetArguments()[1]}: {c.GetArguments()[2]}")
    );
    Assert.Equal(open, OpenAt(at));
  }

  // Fails when the help offers to turn the last open side, or names the wrong turn, or the info misses an open side.
  [Fact]
  public void Help_and_info_follow_the_state() {
    using IDisposable lang = RealLang.Use("en");
    BlockPos at = Origin();
    string[] Help(string open, BlockFacing face) {
      Set(at, "iiex:flue-junction-red-" + open);
      return
      [
        .. World
          .GetBlock(at)
          .GetPlacedBlockInteractionHelp(
            World.World,
            new BlockSelection { Position = at, Face = face },
            Mason().Player
          )
          .Select(h => h.ActionLangCode)
          .Where(c => c.StartsWith("iiex:blockhelp-flue-")),
      ];
    }

    Assert.Equal(
      ["iiex:blockhelp-flue-closeside", "iiex:blockhelp-flue-openfarside"],
      Help("ne", BlockFacing.NORTH)
    );
    Assert.Equal(
      ["iiex:blockhelp-flue-openfarside"],
      Help("n", BlockFacing.NORTH)
    );
    Assert.Equal(
      ["iiex:blockhelp-flue-openside"],
      Help("n", BlockFacing.SOUTH)
    );
    Set(at, "iiex:flue-junction-red-nu");
    Assert.Contains(
      "Open sides: north, above\nLeads nowhere: north, above",
      World.GetBlock(at).GetPlacedBlockInfo(World.World, at, Mason().Player)
    );
  }

  #region Ghost

  // What the client draws, a frame after the player aims at a face of the cell with the item in hand.
  private static (AimedPlacement? Answer, JObject? Drawn) Look(
    BlockPos at,
    BlockFacing? face,
    bool ctrl = false,
    string held = "iiex:trowel-iron"
  ) {
    ICoreClientAPI capi = World.ClientApi;
    World.ClientTesselates = true;
    if (!PlacingProjections.Of(capi).OfType<MegablockShapePreview>().Any())
      Assert
        .IsType<ItemTrowel>(
          World.World.GetItem(new AssetLocation("iiex:trowel-iron"))
        )
        .OnLoaded(capi);
    TestPlayer mason = Mason();
    mason.Entity.Controls.CtrlKey = ctrl;
    capi.World.Player.Entity.Returns(mason.Entity);
    var slot = new DummySlot(
      new ItemStack(World.World.GetItem(new AssetLocation(held)))
    );
    capi.World.Player.InventoryManager.ActiveHotbarSlot.Returns(slot);
    BlockSelection? aim =
      face == null ? null : new BlockSelection { Position = at, Face = face };
    capi.World.Player.CurrentBlockSelection.Returns(aim);
    World.StepClientFrames(0.06f, 1);
    return (
      aim == null
        ? null
        : BlockBrickFlue.PanelGhost(capi, capi.World.Player, aim),
      PlacingProjections
        .Of(capi)
        .OfType<MegablockShapePreview>()
        .Select(p => p.Drawn())
        .SingleOrDefault(d => d != null)
    );
  }

  // The sides whose opening, clear of the frame's members, holds the whole mesh.
  private static IEnumerable<BlockFacing> SidesOf(MeshData mesh) =>
    BlockFacing.ALLFACES.Where(side =>
      mesh.VerticesCount > 0
      && Enumerable
        .Range(0, mesh.VerticesCount)
        .All(v =>
          Enumerable
            .Range(0, 3)
            .All(axis => {
              float voxels = mesh.xyz[v * 3 + axis] * 16 - 8;
              return axis == (int)side.Axis
                ? voxels * side.Normali[axis] is >= 5.4f and <= 8f
                : Math.Abs(voxels) <= 5.51f;
            })
        )
    );

  // Fails when the ghost stands in another side than the click turns or draws no panel, or a side about to open has one.
  // Mutants: SideTurnedBy without Ctrl in PanelGhost; "/*" dropped from the panel's path; OpensTo dropped.
  [Theory]
  [MemberData(nameof(Sides))]
  public void The_ghost_is_the_panel_the_click_sets(string side) {
    BlockFacing face = BlockFacing.FromCode(side);
    foreach (bool ctrl in new[] { false, true }) {
      BlockPos at = Origin();
      Set(at, "iiex:flue-junction-red-neswud");

      var (answer, drawn) = Look(at, face, ctrl);
      Press(Mason(), at, face, ctrl);

      BlockFacing shown = Assert.Single(SidesOf(answer!.Mesh!));
      Assert.Equal("neswud".Replace(shown.Code[..1], ""), OpenAt(at));
      Assert.Equal((at, null), (answer.Cell, answer.Refusal));
      Assert.Equal(PlacingProjections.State(false), (string?)drawn!["state"]);
      Assert.Equal(
        PlacingProjections.Cell(at).ToString(),
        drawn["abs"]!.ToString()
      );

      (answer, drawn) = Look(at, face, ctrl);
      Assert.Null(answer);
      Assert.Null(drawn);
    }
  }

  // Fails when the panels of two bricks are one mesh (mutant: the brick dropped from the mesh's key).
  [Fact]
  public void The_ghost_is_of_the_junctions_own_brick() {
    MeshData[] panels =
    [
      .. new[] { "red", "tier2" }.Select(brick =>
      {
        BlockPos at = Origin();
        Set(at, $"iiex:flue-junction-{brick}-neswud");
        AimedPlacement ghost = Look(at, BlockFacing.NORTH).Answer!;
        Assert.Equal(brick, ghost.Placed.Variant["brick"]);
        Assert.Same(ghost.Mesh, Look(at, BlockFacing.NORTH).Answer!.Mesh);
        return ghost.Mesh!;
      }),
    ];
    Assert.NotSame(panels[0], panels[1]);
  }

  // Fails when the panel of a side that stays open is drawn as one about to close (mutant: IsLastOpen dropped from
  // TurnRefusal).
  [Theory]
  [MemberData(nameof(Sides))]
  public void The_last_open_side_shows_a_refused_ghost(string side) {
    BlockFacing face = BlockFacing.FromCode(side);
    BlockPos at = Origin();
    Set(at, "iiex:flue-junction-red-" + side[0]);

    var (answer, drawn) = Look(at, face);

    Assert.Equal("iiex-flue-lastside", answer!.Refusal);
    Assert.Equal(face, Assert.Single(SidesOf(answer.Mesh!)));
    Assert.Equal(PlacingProjections.State(true), (string?)drawn!["state"]);
  }

  // Fails when a claimed junction shows a ghost the click would not set (mutant: Protection dropped from TurnRefusal).
  [Fact]
  public void A_claimed_junction_shows_a_refused_ghost() {
    BlockPos at = Origin();
    Set(at, "iiex:flue-junction-red-neswud");
    bool shut = true;
    World
      .ClientApi.World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(_ =>
        shut
          ? EnumWorldAccessResponse.LandClaimed
          : EnumWorldAccessResponse.Granted
      );
    try {
      var (answer, drawn) = Look(at, BlockFacing.NORTH);
      Assert.Equal("exlib-handassembly-claimed", answer!.Refusal);
      Assert.Equal(PlacingProjections.State(true), (string?)drawn!["state"]);
    } finally {
      shut = false;
    }
    Assert.Null(Look(at, BlockFacing.NORTH).Answer!.Refusal);
  }

  // Fails when the ghost outlives the aim, the junction or the trowel, or stands on a straight (mutants: IsJunction
  // dropped from PanelGhost; MegablockShapePreview.Update keeping the last answer on a null one).
  [Fact]
  public void The_ghost_goes_with_the_aim_the_junction_and_the_trowel() {
    BlockPos at = Origin();
    void Stand() {
      Set(at, "iiex:flue-junction-red-neswud");
      Assert.NotNull(Look(at, BlockFacing.UP).Drawn);
    }

    Stand();
    Assert.Null(Look(at, null).Drawn);

    Stand();
    Assert.Null(Look(at, BlockFacing.UP, held: "game:hammer-iron").Drawn);

    Stand();
    Set(at, "iiex:flue-straight-red-ud");
    Assert.Null(Look(at, BlockFacing.UP).Drawn);

    Stand();
    Set(at, Red);
    Assert.Null(Look(at, BlockFacing.UP).Drawn);
  }

  #endregion
}

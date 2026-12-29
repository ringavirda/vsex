using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.DevTools;
using ExpandedLib.Scenarios;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Scenarios.Live;

/// <summary>The scenario player's hand assembly: the candidate a placement takes, the route an
/// opted-in block takes, the tool and fasteners it is paid with, and the take-off's returns.</summary>
public class ScenarioPlayerAssemblyTests {
  private static readonly BlockPos Cell = new(64, 16, 64, 0);
  private static readonly BlockPos Ground = new(64, 15, 64, 0);
  private static readonly BlockPos North = Cell.AddCopy(BlockFacing.NORTH);
  private static readonly BlockPos East = Cell.AddCopy(BlockFacing.EAST);

  private const string Pack =
    """{ pack: { scope: "all", gathered: { "test:wrench-iron": 1, "test:bolt": 4 } } }""";

  private static ScenarioContext Context(
    HandAssemblyFixTests.Scene scene,
    List<string> lines,
    string extra = "{}"
  ) {
    TestWorld test = scene.World;
    var ctx = new ScenarioContext(
      test.World,
      new ScenarioWorld(test.World, new BlockPos(0, 0, 0), test.Networks),
      () => 0,
      new ScenarioErrors([]),
      lines.Add,
      "case.json"
    );
    if (extra != "{}")
      ctx.Pack = SetupPack.Start(
        LiveFixture.Case("[]", extra).Model,
        _ => null
      );
    return ctx;
  }

  private static AssemblyCandidate Candidate(
    string code,
    int id,
    string? turn = null,
    params BlockFacing[] arms
  ) => new(TestBlocks.Configure(new Block(), code, id), "", turn, arms, [], 0);

  private static HandAssemblyFixTests.Scene Scene() {
    var scene = HandAssemblyFixTests.Scene.Standing(["nes", "nw", "ns"]);
    scene.Pipe(North, "ns");
    scene.Pipe(East, "we");
    return scene;
  }

  private static AssemblyResult? Place(
    HandAssemblyFixTests.Scene scene,
    ScenarioContext ctx,
    string token,
    int steps = 0
  ) =>
    HandAssemblyPlay.Place(
      ctx,
      scene.World.World,
      scene.Player.Player,
      scene.Part("nes"),
      Cell,
      BlockFacing.UP,
      ScenarioPlayer.Hit(BlockFacing.UP),
      new AssemblyPick(
        Block: token == "" ? null : $"test:pipe-{token}",
        Steps: steps
      )
    );

  // Fails when the arms filter is dropped, so the first candidate wins whatever faces it couples on.
  [Fact]
  public void Choose_takes_the_candidate_whose_arms_are_named() {
    var ns = Candidate("t:ns", 1, null, BlockFacing.NORTH, BlockFacing.SOUTH);
    var we = Candidate("t:we", 2, null, BlockFacing.EAST, BlockFacing.WEST);

    Assert.Same(we, new AssemblyPick(Arms: "ew").Choose([ns, we]));
    Assert.Null(new AssemblyPick(Arms: "ud").Choose([ns, we]));
  }

  // Fails when the turn filter is dropped, so a fitting's first turn is taken whatever the pick names.
  [Fact]
  public void Choose_takes_the_candidate_whose_turn_is_named() {
    var first = Candidate("t:a", 1, "n");
    var second = Candidate("t:b", 2, "e");

    Assert.Same(second, new AssemblyPick(Turn: "e").Choose([first, second]));
  }

  // Fails when the right-clicks do not step on, or do not wrap to the first after the last.
  [Fact]
  public void Choose_steps_through_the_candidates_and_wraps_after_the_last() {
    AssemblyCandidate[] list =
    [
      Candidate("t:a", 1),
      Candidate("t:b", 2),
      Candidate("t:c", 3),
    ];

    Assert.Same(list[1], new AssemblyPick(Steps: 1).Choose(list));
    Assert.Same(list[0], new AssemblyPick(Steps: 3).Choose(list));
  }

  // Fails when assemble ignores its steps: the first candidate goes down, not the one stepped to.
  [Fact]
  public void Assemble_steps_then_fixes() {
    var scene = Scene();
    var lines = new List<string>();
    IReadOnlyList<AssemblyCandidate> offered = scene.Offer(
      Ground,
      BlockFacing.UP
    );
    Assert.True(offered.Count > 1);

    Assert.Null(Place(scene, Context(scene, lines), "", steps: 1));

    Assert.Equal(offered[1].Block.Code, scene.World.GetBlock(Cell).Code);
    Assert.True(scene.RecordAt(Cell).Fixed);
  }

  // Fails when a placement calls the block's own TryPlaceBlock: the gate refuses it for want of the
  // tool, nothing is fixed and no fastener is spent.
  [Fact]
  public void Place_fixes_through_the_handler_and_spends_the_fasteners() {
    var scene = Scene();
    var lines = new List<string>();

    AssemblyResult? refused = Place(scene, Context(scene, lines), "nes");

    Assert.Null(refused);
    BEBehaviorAssembled record = scene.RecordAt(Cell);
    Assert.True(record.Fixed);
    Assert.Equal(2, record.FastenerAt(BlockFacing.NORTH)!.StackSize);
    Assert.Equal(0, scene.Carried);
    Assert.Null(scene.Player.ActiveSlot.Itemstack);
    Assert.Null(scene.Player.OffHandSlot.Itemstack);
  }

  // Fails when the live runner answers harness-nocandidate for a part that refused every placement itself, instead of the part's own refusal.
  [Fact]
  public void A_part_that_refuses_every_placement_returns_its_own_refusal() {
    var scene = HandAssemblyFixTests.Scene.Standing(
      ["nes"],
      refusing: "nes",
      refusalCode: "gate-refused"
    );

    AssemblyResult? refused = Place(scene, Context(scene, []), "");

    Assert.Equal("gate-refused", refused!.Code);
    Assert.Equal(0, scene.World.GetBlock(Cell).Id);
  }

  // Fails when a refusal is turned into a placement or dropped: the server's code comes back.
  [Fact]
  public void A_refused_fix_returns_the_servers_code() {
    var scene = Scene();
    scene.Player.GameMode = EnumGameMode.Survival;
    scene.World.UnloadChunkAt(Cell.AddCopy(BlockFacing.WEST));

    AssemblyResult? refused = Place(scene, Context(scene, []), "nes");

    Assert.Equal(HandAssemblyServer.Unloaded, refused!.Code);
    Assert.Equal(0, scene.World.GetBlock(Cell).Id);
  }

  // Fails when the grant line is not printed outside scope all, or is printed again for a second
  // grant of the same fastener.
  [Fact]
  public void Grant_printed_outside_scope_all() {
    var scene = Scene();
    var lines = new List<string>();
    ScenarioContext ctx = Context(scene, lines);

    Assert.Null(Place(scene, ctx, "nes"));
    scene.World.World.BlockAccessor.SetBlock(0, Cell);
    Assert.Null(Place(scene, ctx, "nes"));

    Assert.Equal(
      ["granted 4 test:bolt for hand assembly"],
      lines.Where(l => l.StartsWith("granted"))
    );
  }

  // Fails when a grant the inventory takes only part of passes.
  [Fact]
  public void A_grant_that_only_partly_fits_fails_the_step() {
    var scene = Scene();
    scene
      .Player.Player.InventoryManager.TryGiveItemstack(
        Arg.Any<ItemStack>(),
        Arg.Any<bool>()
      )
      .Returns(call => {
        call.Arg<ItemStack>().StackSize -= 1;
        return true;
      });

    StepFailure e = Assert.Throws<StepFailure>(() =>
      Place(scene, Context(scene, []), "nes")
    );

    Assert.Contains("the player has no room for 4 test:bolt", e.Message);
  }

  // Fails when the fasteners are granted under scope all instead of drawn from the pack, which then
  // keeps them: the line prints and the pack still holds all four.
  [Fact]
  public void Under_scope_all_the_fasteners_are_drawn_from_the_pack() {
    var scene = Scene();
    var lines = new List<string>();
    ScenarioContext ctx = Context(scene, lines, Pack);

    Assert.Null(Place(scene, ctx, "nes"));

    Assert.Empty(lines.Where(l => l.StartsWith("granted")));
    Assert.Equal(0, ctx.Pack!.Held("test:bolt"));
    Assert.Equal(1, ctx.Pack.Held("test:wrench-iron"));
  }

  // Fails when the take-off leaves what it returned with the player: the pack holds neither the
  // piece nor its fasteners afterwards.
  [Fact]
  public void TakeOff_returns_to_pack() {
    var scene = Scene();
    ScenarioContext ctx = Context(scene, [], Pack);
    Assert.Null(Place(scene, ctx, "nes"));

    AssemblyResult? refused = HandAssemblyPlay.TakeOff(
      ctx,
      scene.World.World,
      scene.Player.Player,
      Cell
    );

    Assert.Null(refused);
    Assert.Equal(0, scene.World.GetBlock(Cell).Id);
    Assert.Equal(4, ctx.Pack!.Held("test:bolt"));
    Assert.Equal(1, ctx.Pack.Held("test:pipe-nes"));
    Assert.Equal(1, ctx.Pack.Held("test:wrench-iron"));
    Assert.Equal(0, scene.Carried);
  }

  // Fails when the route sends an opted-in block to the plain click: it is placed outside the handler.
  [Fact]
  public void Run_opted_in_goes_through_handler() {
    var scene = Scene();
    var routed = new List<string>();
    RunStep.PlayerPlace plain = (
      Block b,
      BlockPos at,
      BlockFacing f,
      out string? failure
    ) => {
      routed.Add("plain " + b.Code);
      failure = null;
      return true;
    };
    RunStep.PlayerPlace assembled = (
      Block b,
      BlockPos at,
      BlockFacing f,
      out string? failure
    ) => {
      routed.Add("assembled " + b.Code);
      failure = null;
      return true;
    };
    RunStep.PlayerPlace place = RunStep.Routed(plain, assembled);

    place(scene.Part("nes"), Cell, BlockFacing.UP, out _);
    place(
      TestBlocks.Configure(new Block(), "test:ordinary", 900),
      Cell,
      BlockFacing.UP,
      out _
    );

    Assert.Equal(["assembled test:pipe-nes", "plain test:ordinary"], routed);
  }

  // Fails when the placement law places an opted-in part with the plain click: the handler is not
  // reached and the cell holds no fixed piece.
  [Fact]
  public void PlacementLaw_places_an_opted_in_part_by_hand() {
    var scene = Scene();
    Block part = scene.Part("nes");
    HandAssemblySpec spec = HandAssemblySpec.Of(part)!;

    bool went = PlacementLaw.PlaceByHand(
      scene.World,
      scene.Player,
      part,
      spec,
      new BlockSelection {
        Position = Ground.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      },
      out string failure
    );

    Assert.True(went, failure);
    Assert.NotNull(scene.World.World.BlockAccessor.GetBlockEntity(Cell));
    Assert.NotEqual(0, scene.World.GetBlock(Cell).Id);
  }

  private const string LaidSpec =
    """{"handAssembly":{"tool":"test:wrench-*","laid":true}}""";

  private static BlockSelection Aim() =>
    new() {
      Position = Ground.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };

  // Fails when a laid part with neither arms nor turn is not picked by its own code, so the first candidate stands.
  [Fact]
  public void OfPlace_names_the_variant_of_a_laid_part_with_no_arms_or_turn() {
    var scene = HandAssemblyFixTests.Scene.Standing(
      ["ns", "we"],
      spec: LaidSpec
    );
    Block we = scene.Part("we");

    AssemblyPick pick = AssemblyPick.OfPlace(
      HandAssemblySpec.Of(we)!,
      we,
      null,
      null
    );

    Assert.Equal("test:pipe-we", pick.Block);
    Assert.Null(pick.Arms);
    Assert.Null(pick.Turn);
  }

  // Fails when the laid rule swallows an explicit arms or turn, or a part with a fastener is picked by its code.
  [Theory]
  [InlineData(true, "ew", null)]
  [InlineData(true, null, "e")]
  [InlineData(false, null, null)]
  public void OfPlace_leaves_the_rest_to_arms_and_turn(
    bool laid,
    string? arms,
    string? turn
  ) {
    var scene = laid
      ? HandAssemblyFixTests.Scene.Standing(["ns", "we"], spec: LaidSpec)
      : HandAssemblyFixTests.Scene.Standing(["ns", "we"]);
    Block we = scene.Part("we");

    AssemblyPick pick = AssemblyPick.OfPlace(
      HandAssemblySpec.Of(we)!,
      we,
      arms,
      turn
    );

    Assert.Null(pick.Block);
    Assert.Equal(arms, pick.Arms);
    Assert.Equal(turn, pick.Turn);
  }

  // Fails when a place of a fixed part takes the first candidate over the variant its code names
  // (mutant: the Named lookup dropped from Choose), or refuses when that variant is not offered.
  [Fact]
  public void OfPlace_takes_the_named_variant_where_it_is_offered() {
    var scene = HandAssemblyFixTests.Scene.Standing(["ns", "we"]);
    Block we = scene.Part("we");
    AssemblyCandidate ns = Candidate("test:pipe-ns", 900);
    AssemblyCandidate named = Candidate("test:pipe-we", 901);

    AssemblyPick pick = AssemblyPick.OfPlace(
      HandAssemblySpec.Of(we)!,
      we,
      null,
      null
    );

    Assert.Same(named, pick.Choose([ns, named]));
    Assert.Same(ns, pick.Choose([ns]));
  }

  // Fails when a laid part is paid a fastener: the pack is asked for the empty code and the run throws, or a grant is printed.
  [Fact]
  public void Place_of_a_laid_part_stands_as_named_and_asks_for_no_fastener() {
    var scene = HandAssemblyFixTests.Scene.Standing(
      ["ns", "we"],
      spec: LaidSpec
    );
    var lines = new List<string>();
    Block we = scene.Part("we");

    AssemblyResult? refused = HandAssemblyPlay.Place(
      Context(scene, lines),
      scene.World.World,
      scene.Player.Player,
      we,
      Cell,
      BlockFacing.UP,
      ScenarioPlayer.Hit(BlockFacing.UP),
      AssemblyPick.OfPlace(HandAssemblySpec.Of(we)!, we, null, null)
    );

    Assert.Null(refused);
    Assert.Equal("test:pipe-we", scene.World.GetBlock(Cell).Code.ToString());
    Assert.Empty(lines.Where(l => l.StartsWith("granted")));
    Assert.Equal(0, scene.Carried);
  }

  // Fails when the placement law asks the world for the empty fastener of a laid part and refuses it as not loaded.
  [Fact]
  public void PlacementLaw_places_a_laid_part_by_hand() {
    var scene = HandAssemblyFixTests.Scene.Standing(
      ["ns", "we"],
      spec: LaidSpec
    );
    Block part = scene.Part("ns");

    bool went = PlacementLaw.PlaceByHand(
      scene.World,
      scene.Player,
      part,
      HandAssemblySpec.Of(part)!,
      Aim(),
      out string failure
    );

    Assert.True(went, failure);
    Assert.NotEqual(0, scene.World.GetBlock(Cell).Id);
    Assert.Equal(0, scene.Carried);
  }

  private static BlockSelection Clickable(
    HandAssemblyFixTests.Scene scene,
    AssemblyPick pick
  ) {
    Block part = scene.Part("ew");
    HandAssemblyAct act = HandAssemblyPlay.Hold(
      Context(scene, []),
      scene.World.World,
      scene.Player.Player,
      part,
      Cell,
      BlockFacing.UP,
      ScenarioPlayer.Hit(BlockFacing.UP),
      pick
    );
    BlockSelection selection = HandAssemblyPlay.Clickable(
      scene.World.World,
      scene.Player.Player,
      part,
      Cell,
      act
    );
    act.Finish();
    return selection;
  }

  private static HandAssemblyFixTests.Scene Hanging() {
    var scene = HandAssemblyFixTests.Scene.Standing(["ew", "ns"]);
    scene.World.Place(Ground, scene.World.World.GetBlock(0));
    return scene;
  }

  // Fails when a cell that already has a block behind it is aimed by a neighbour instead.
  [Fact]
  public void A_click_on_a_block_behind_the_cell_is_kept() {
    var scene = Hanging();
    scene.Pipe(Ground, "ns");
    scene.Pipe(North, "ns");

    Assert.Equal(Ground, Clickable(scene, new AssemblyPick()).Position);
  }

  // Fails when an empty cell behind the face stays the aim, which no crosshair selects.
  [Fact]
  public void An_empty_cell_is_aimed_by_the_face_of_a_neighbour() {
    var scene = Hanging();
    scene.Pipe(North, "ns");

    BlockSelection selection = Clickable(scene, new AssemblyPick());

    Assert.Equal(North, selection.Position);
    Assert.Equal(BlockFacing.SOUTH, selection.Face);
  }

  // Fails when a neighbour is taken whose face does not offer the wanted placement.
  [Fact]
  public void The_neighbour_clicked_offers_the_candidate() {
    var scene = Hanging();
    scene.Pipe(North, "ns");
    scene.Pipe(East, "ew");

    Assert.Equal(East, Clickable(scene, new AssemblyPick(Arms: "ew")).Position);
  }

  // Fails for the replaceable block when a neighbour the part would replace is clicked, and for the
  // block with no box when one no crosshair selects is.
  [Theory]
  [InlineData(6000, true)]
  [InlineData(0, false)]
  public void A_neighbour_that_cannot_be_clicked_is_passed_over(
    int replaceable,
    bool boxed
  ) {
    var scene = Hanging();
    Block block = TestBlocks.Configure(new Block(), "test:tuft", 900);
    block.Replaceable = replaceable;
    if (!boxed)
      block.SelectionBoxes = [];
    scene.World.Place(North, block);

    Assert.Equal(Cell, Clickable(scene, new AssemblyPick()).Position);
  }
}

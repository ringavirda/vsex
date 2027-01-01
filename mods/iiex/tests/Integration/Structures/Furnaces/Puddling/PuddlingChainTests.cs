using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Events;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Forgings;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The chain hung from the puddling chimney's top to the damper pull.</summary>
public class PuddlingChainTests {
  private static readonly BlockPos At = new(64, 40, 64);
  private const string ChainItem = "iiex:chain-iron";

  private TestPlayer _hand = null!;

  private TestWorld Stand() {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    IndustryModule.RegisterNetworkTypes(world.Networks);
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    foreach (
      ExBlockDef def in new[]
      {
        ExDefinitions
          .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
          .Single(),
        BlockPuddlingTop.Definitions("iiex").Single(),
        BlockPuddlingPull.Definitions("iiex").Single(),
      }
        .Concat(BrickFlueDefinitions.Definitions("iiex"))
        .Concat(BlockCastIronShaft.Definitions("iiex"))
        .Concat(BlockCastIronBevel.Definitions("iiex"))
        .Concat(HoopedBrickDefinitions.Definitions("iiex"))
    )
      // A flue's other forms drop its item, which has to stand first.
      foreach (
        DefinitionCodes.Registered variant in DefinitionCodes
          .Expand(def)
          .OrderByDescending(v =>
            v.Code.EndsWith($"-{BrickFlueDefinitions.AllOpen}")
          )
          .ThenByDescending(v =>
            v.Code.EndsWith($"-{BrickFlueDefinitions.ItemOrientation}")
          )
      )
        world.DefineBlock(def, variant);
    world.RegisterItem("iiex:bolt");
    world.RegisterItem(ChainItem);
    world.RegisterItem("iiex:lever");
    world.RegisterItem("iiex:link");
    world.RegisterItem("iiex:shaftkey");
    foreach (int size in PulleyItemDefinitions.Sizes)
      world.RegisterItem(
        "iiex:"
          + PulleyItemDefinitions.CodeOf(size, PulleyItemDefinitions.MainBore)
      );
    world.RegisterItem("iiex:linegear-21-main");
    world.RegisterItem("game:metalplate-iron");
    world.RegisterItem("game:hammer-iron").Tool = EnumTool.Hammer;
    world.RegisterItem("game:crowbar-iron").Tool = EnumTool.Crowbar;
    // What a broken flue or hooped brick of fire brick drops.
    world.Register(
      TestBlocks.Configure(new Block(), "game:claybricks-good-fire", 901)
    );
    _hand = world.Player();
    _hand.Entity.Pos.SetPos(At.X + 0.5, At.Y, At.Z + 4.5);
    return world;
  }

  private static BlockEntityPuddlingPull PlacePull(
    TestWorld world,
    BlockPos pos,
    string side,
    bool bolted = true
  ) {
    Place(world, "iiex:furnace-puddlingpull", pos, side);
    var pull = (BlockEntityPuddlingPull)world.Accessor.GetBlockEntity(pos)!;
    if (bolted)
      HeldClickTests.Complete(pull);
    return pull;
  }

  private static BlockEntityPuddlingTop PlaceTop(
    TestWorld world,
    int drop,
    string side,
    bool finished = true
  ) {
    Vec3i eye = ExOrientation.RotateOffset(
      0,
      0,
      2,
      ExOrientation.AngleFromSide(side)
    );
    BlockPos at = At.AddCopy(-eye.X, drop, -eye.Z);
    Place(world, "iiex:furnace-puddlingtop", at, side);
    var top = (BlockEntityPuddlingTop)world.Accessor.GetBlockEntity(at)!;
    if (finished)
      HeldClickTests.Complete(top);
    return top;
  }

  private static void Place(
    TestWorld world,
    string code,
    BlockPos pos,
    string side
  ) {
    Block block = world.World.GetBlock(new AssetLocation($"{code}-{side}"));
    var player = world.Player("builder");
    Vec3i front = ExOrientation.RotateOffset(
      0,
      0,
      4,
      ExOrientation.AngleFromSide(side)
    );
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      pos.X + 0.5 + front.X,
      pos.Y + 0.5,
      pos.Z + 0.5 + front.Z
    );
    string failure = "";
    Assert.True(
      block.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(block),
        new BlockSelection {
          Position = pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    Assert.Equal(side, world.GetBlock(pos).Variant["side"]);
  }

  private static ItemStack Stack(TestWorld world, string code, int size = 1) =>
    new(world.World.GetItem(new AssetLocation(code)), size);

  private static BlockSelection Sel(BlockPos pos) =>
    new() {
      Position = pos.Copy(),
      Face = BlockFacing.SOUTH,
      HitPosition = new Vec3d(0.5, 0.5, 0.2),
      SelectionBoxId = BlockPuddlingPull.PullControl,
    };

  private void Click(TestWorld world, BlockPos? pos = null) =>
    world
      .Accessor.GetBlock(pos ?? At)
      .OnBlockInteractStart(world.World, _hand.Player, Sel(pos ?? At));

  private TestPlayer HoldChain(TestWorld world, int lengths) {
    TestPlayer player = _hand;
    player.Hold(Stack(world, ChainItem, lengths));
    player.OffHandSlot.Itemstack = Stack(world, "game:hammer-iron");
    return player;
  }

  private void Crowbar(TestWorld world) {
    TestPlayer player = _hand;
    player.Hold(Stack(world, "game:crowbar-iron"));
    Block block = world.Accessor.GetBlock(At);
    if (!block.OnBlockInteractStart(world.World, player.Player, Sel(At)))
      return;
    block.OnBlockInteractStep(0.6f, world.World, player.Player, Sel(At));
    block.OnBlockInteractStop(1f, world.World, player.Player, Sel(At));
  }

  private int Returned(TestWorld world) =>
    world
      .Drops.Concat(_hand.Hotbar.Select(s => s.Itemstack))
      .Where(s => s?.Collectible.Code.ToString() == ChainItem)
      .Sum(s => s!.StackSize);

  private void Break(TestWorld world, BlockPos pos) =>
    world.Accessor.GetBlock(pos).OnBlockBroken(world.World, pos, _hand.Player);

  private static void Solid(TestWorld world, int up) {
    Block block = TestBlocks.Configure(new Block(), "game:rock-granite", 900);
    block.SideSolid = new SmallBoolArray(63);
    world.Place(At.UpCopy(up), block);
  }

  // Courses over the foot are the drop less 2. Mutations: LengthsFor divides by 40 for 36; the pull's OnBlockBroken
  // gives back no chain.
  [Theory]
  [InlineData(9, 5, "crowbar")]
  [InlineData(10, 5, "top")]
  [InlineData(11, 5, "pull")]
  [InlineData(12, 6, "crowbar")]
  [InlineData(13, 6, "top")]
  [InlineData(14, 7, "pull")]
  [InlineData(15, 7, "crowbar")]
  [InlineData(16, 8, "top")]
  public void The_chain_costs_its_lengths_and_gives_them_all_back(
    int drop,
    int lengths,
    string off
  ) {
    TestWorld world = Stand();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, drop, "n");
    TestPlayer player = HoldChain(world, 8);
    if (lengths == 8)
      player.Hold(Stack(world, ChainItem, 9));

    Click(world);

    Assert.Equal((lengths, drop), (top.Chain, top.ChainDrop));
    Assert.Equal(
      (lengths == 8 ? 9 : 8) - lengths,
      player.ActiveSlot.Itemstack?.StackSize ?? 0
    );
    player.Hold(null);

    if (off == "crowbar")
      Crowbar(world);
    else
      Break(world, off == "top" ? top.Pos : At);

    Assert.Equal(lengths, Returned(world));
    if (off != "top")
      Assert.Equal(0, top.Chain);
  }

  // Mutation: the count check refuses a stack equal to the need (< becomes <=).
  [Fact]
  public void The_exact_count_is_enough() {
    TestWorld world = Stand();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 12, "n");
    TestPlayer player = HoldChain(world, 6);

    Click(world);

    Assert.Equal(6, top.Chain);
    Assert.True(player.ActiveSlot.Empty);
  }

  // Fails when hanging the chain leaves the press unspent (mutant: ControlPress.Take dropped from
  // BlockPuddlingPull): the held button throws the damper with the hand it emptied.
  [Fact]
  public void The_button_held_after_the_chain_is_hung_leaves_the_damper() {
    TestWorld world = Stand();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 12, "n");
    TestPlayer player = HoldChain(world, 6);
    bool open = top.IsOpen;

    Assert.Equal(
      1,
      HeldActTests.Hold(world, player, Sel(At), EnumAppSide.Client)
    );
    Assert.Equal(1, HeldActTests.Hold(world, player, Sel(At)));
    Assert.Equal(6, top.Chain);
    Assert.True(player.ActiveSlot.Empty);
    Assert.Equal(open, top.IsOpen);

    Assert.Equal(1, HeldActTests.Hold(world, player, Sel(At)));
    Assert.Equal(!open, top.IsOpen);
  }

  // Each case also holds every later fault, so it fails when the order changes. Mutation: the blocked refusal is
  // left out.
  [Theory]
  [InlineData("pull", "iiex-chain-nopull")]
  [InlineData("notop", "iiex-chain-notop")]
  [InlineData("turned", "iiex-chain-notop")]
  [InlineData("top", "iiex-chain-topunbuilt")]
  [InlineData("blocked", "iiex-chain-blocked")]
  [InlineData("few", "iiex-chain-toofew")]
  public void A_chain_that_cannot_hang_is_refused_and_nothing_is_spent(
    string fault,
    string code
  ) {
    TestWorld world = Stand();
    PlacePull(world, At, "n", bolted: fault != "pull");
    BlockEntityPuddlingTop? top =
      fault == "notop"
        ? null
        : PlaceTop(
          world,
          9,
          fault == "turned" ? "e" : "n",
          finished: fault is "blocked" or "few"
        );
    if (fault != "few") {
      Solid(world, 3);
      Solid(world, 4);
    }
    TestPlayer player = HoldChain(world, 4);

    Click(world);

    player
      .ServerPlayer!.Received(1)
      .SendIngameError(code, null, Arg.Any<object[]>());
    if (fault == "few")
      player
        .ServerPlayer!.Received()
        .SendIngameError(
          code,
          null,
          Arg.Is<object[]>(a => a.SequenceEqual(new object[] { 5, 4 }))
        );
    Assert.Equal(4, player.ActiveSlot.Itemstack!.StackSize);
    Assert.Equal(0, top?.Chain ?? 0);
  }

  // Mutation: any of these lines is reworded in en.json.
  [Fact]
  public void The_refusals_are_in_the_pages_words() {
    var lang = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json")
      )
    );
    string Text(string code) =>
      (string)lang[$"game:ingameerror-iiex-chain-{code}"]!;

    Assert.Equal("Bolt the damper pull on first", Text("nopull"));
    Assert.Equal(
      "There is no chimney top straight above that faces this way",
      Text("notop")
    );
    Assert.Equal("Finish the chimney top first", Text("topunbuilt"));
    Assert.Equal(
      "Two solid blocks in a row stand in the chain's way",
      Text("blocked")
    );
    Assert.Equal(
      "This chain is {0} lengths long, and there are only {1} in hand",
      Text("toofew")
    );
  }

  // Mutation: ChainBlocked returns false.
  [Theory]
  [InlineData(new[] { 4 }, true)]
  [InlineData(new[] { 2, 4 }, true)]
  [InlineData(new[] { 1, 2 }, false)]
  [InlineData(new[] { 7, 8 }, false)]
  public void One_block_passes_and_two_on_one_another_do_not(
    int[] blocks,
    bool hangs
  ) {
    TestWorld world = Stand();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    foreach (int up in blocks)
      Solid(world, up);
    HoldChain(world, 8);

    Click(world);

    Assert.Equal(hangs ? 5 : 0, top.Chain);
  }

  // Mutation: ChainedTop also asks for a clear column.
  [Fact]
  public void A_block_set_in_the_column_later_changes_nothing() {
    TestWorld world = Stand();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    TestPlayer player = HoldChain(world, 5);
    Click(world);
    Solid(world, 3);
    Solid(world, 4);
    player.Hold(null);

    Click(world);

    Assert.True(top.IsOpen);
    Assert.Equal(5, top.Chain);
  }

  // Mutation: the `top.Chain > 0` pass before the top's build check is dropped.
  [Fact]
  public void A_chained_top_takes_no_second_chain() {
    TestWorld world = Stand();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    top.Hang(5, 9);
    PlacePull(world, At.DownCopy(), "n");
    TestPlayer player = HoldChain(world, 8);

    Click(world, At.DownCopy());

    Assert.Equal((5, 9), (top.Chain, top.ChainDrop));
    Assert.Equal(8, player.ActiveSlot.Itemstack!.StackSize);
  }

  // Mutation: the hammer branch of the chain click is dropped.
  [Fact]
  public void The_hammer_is_needed_and_creative_pays_nothing() {
    TestWorld world = Stand();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    TestPlayer player = _hand;
    player.Hold(Stack(world, ChainItem, 8));
    Click(world);
    Assert.Equal(0, top.Chain);

    player.GameMode = EnumGameMode.Creative;
    player.CtrlHeld = true;
    Click(world);

    Assert.Equal(5, top.Chain);
    Assert.Equal(8, player.ActiveSlot.Itemstack!.StackSize);
  }

  // Mutation: TakeChain throws the damper.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_damper_stands_as_it_stood_after_the_chain_comes_off(bool open) {
    TestWorld world = Stand();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    top.Hang(5, 9);
    if (open)
      top.Toggle();

    Crowbar(world);

    Assert.Equal((0, open), (top.Chain, top.IsOpen));
  }

  // Mutation: the furnace's UnfinishedReason no longer asks for the chain.
  [Fact]
  public void The_furnace_is_not_whole_without_the_chain() {
    TestWorld world = Stand();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    var furnace = new BlockEntityPuddlingFurnace {
      Pos = At.AddCopy(-3, -1, -1),
      Block = TestBlocks.Configure(
        new BlockPuddlingHearth(),
        "iiex:furnace-puddlinghearth-n",
        951,
        ("side", "n")
      ),
      Api = world.Api,
    };
    var owner = (IMultiblockLayoutOwner)furnace;

    Assert.Equal(Lang.Get("iiex:puddling-nochain"), owner.UnfinishedReason(At));
    top.Hang(5, 9);
    Assert.Null(owner.UnfinishedReason(At));
  }

  // Mutation: the pull's GetBlockInfo leaves out the chain's line.
  [Fact]
  public void Both_parts_say_whether_the_chain_hangs() {
    TestWorld world = Stand();
    BlockEntityPuddlingPull pull = PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    string Info(BlockEntity part) {
      var text = new StringBuilder();
      part.GetBlockInfo(_hand.Player, text);
      return text.ToString();
    }
    string none = Lang.Get("iiex:puddling-chain-none");
    Assert.Contains(none, Info(top));
    Assert.Contains(none, Info(pull));

    top.Hang(5, 9);

    string hung = Lang.Get("iiex:puddling-chain-hung", 5);
    Assert.Contains(hung, Info(top));
    Assert.Contains(hung, Info(pull));
  }

  // Mutation: CrowbarActs is true of any pull.
  [Fact]
  public void The_crowbar_acts_only_on_a_hung_chain() {
    TestWorld world = Stand();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    var block = (BlockPuddlingPull)world.Accessor.GetBlock(At);
    int Help() =>
      block
        .GetPlacedBlockInteractionHelp(world.World, Sel(At), _hand.Player)
        .Count(h => h.ActionLangCode == "iiex:blockhelp-puddling-chainoff");
    Assert.False(block.CrowbarActs(world.Accessor, At));
    Assert.Equal(0, Help());

    top.Hang(5, 9);

    Assert.True(block.CrowbarActs(world.Accessor, At));
    Assert.Equal(1, Help());
  }

  // Mutation: the hammerless click passes in silence, or the chained top's pass in that branch is dropped.
  [Fact]
  public void A_hammerless_chain_click_says_so_until_the_chain_hangs() {
    TestWorld world = Stand();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    TestPlayer player = _hand;
    player.Hold(Stack(world, ChainItem, 8));

    Click(world);

    string language = player.ServerPlayer!.LanguageCode;
    string needs = Lang.GetL(
      language,
      "game:placefailure-exlib-handassembly-needstool",
      Lang.GetL(language, "exlib:handassembly-tool-hammer")
    );
    player
      .ServerPlayer.Received(1)
      .SendIngameError("exlib-handassembly-needstool", needs);
    Assert.Equal(0, top.Chain);

    top.Hang(5, 9);
    player.ServerPlayer.ClearReceivedCalls();
    Click(world);

    Assert.True(top.IsOpen);
    Assert.Empty(player.ServerPlayer.ReceivedCalls().Where(IsError));
  }

  private static bool IsError(NSubstitute.Core.ICall call) =>
    call.GetMethodInfo().Name == "SendIngameError";

  // A shaft lying across the column's line, z cells out from it, held by a shaft on a rock at each side.
  private static BlockPos Across(TestWorld world, int up, int z, string code) {
    BlockPos at = At.AddCopy(0, up, z);
    Block bare = world.World.GetBlock(
      new AssetLocation("iiex:mpenergy-shaft-main-we")
    );
    foreach (int side in new[] { -2, -1, 1, 2 }) {
      world.Accessor.SetBlock(bare.BlockId, at.AddCopy(side, 0, 0));
      Block rock = TestBlocks.Configure(new Block(), "game:rock-granite", 900);
      rock.SideSolid = new SmallBoolArray(63);
      world.Place(at.AddCopy(side, -1, 0), rock);
    }
    Block lying = world.World.GetBlock(new AssetLocation(code));
    world.Accessor.SetBlock(lying.BlockId, at);
    return at;
  }

  // Mutation: PartInColumn returns false.
  [Theory]
  [InlineData("shaft", 4, 0, true)]
  [InlineData("pulley1", 1, 0, false)]
  [InlineData("pulley1", 4, 1, true)]
  [InlineData("pulley2", 4, 1, false)]
  [InlineData("linegear16", 8, 0, false)]
  [InlineData("linegear21", 4, 1, false)]
  [InlineData("bevel", 4, 0, false)]
  public void A_pulley_or_a_gear_in_the_column_refuses_the_chain(
    string part,
    int up,
    int z,
    bool hangs
  ) {
    TestWorld world = Stand();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    BlockPos at = Across(
      world,
      up,
      z,
      part switch {
        "bevel" => "iiex:mpenergy-bevel-we",
        "linegear16" => "iiex:mpenergy-shaft-linegear16-we",
        _ => "iiex:mpenergy-shaft-main-we",
      }
    );
    if (part.StartsWith("pulley"))
      Assert.True(
        world
          .Accessor.GetBlockEntity(at)!
          .GetBehavior<BEBehaviorPulley>()!
          .Fit(
            Holding(
              world,
              "iiex:"
                + PulleyItemDefinitions.CodeOf(
                  part[^1] - '0',
                  PulleyItemDefinitions.MainBore
                )
            ),
            true,
            out _
          )
      );
    if (part == "linegear21") {
      Block shaft = world.World.GetBlock(
        new AssetLocation("iiex:mpenergy-shaft-main-we")
      );
      TestPlayer fitter = world.Player("fitter");
      string failure = "";
      Assert.True(
        ((BlockCastIronShaft)shaft).Fit(
          world.World,
          at,
          fitter.Player,
          Holding(world, "iiex:linegear-21-main"),
          ref failure
        ),
        failure
      );
    }
    TestPlayer player = HoldChain(world, 8);

    Click(world);

    Assert.Equal(hangs ? 5 : 0, top.Chain);
    player
      .ServerPlayer!.Received(hangs ? 0 : 1)
      .SendIngameError("iiex-chain-part", null, Arg.Any<object[]>());
  }

  private static ItemSlot Holding(TestWorld world, string code) =>
    new DummySlot(Stack(world, code));

  // Mutation: a broken flue takes the chain off the top over it.
  [Fact]
  public void A_broken_ring_brick_or_flue_leaves_top_and_chain() {
    TestWorld world = Stand();
    BlockEntityPuddlingPull pull = PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    BlockPos flue = top.Pos.DownCopy();
    BlockPos ring = flue.DownCopy();
    world.Place(
      flue,
      world.World.GetBlock(new AssetLocation("iiex:flue-straight-fire-ud"))
    );
    world.Place(
      ring,
      world.World.GetBlock(new AssetLocation("iiex:hoopedbrick-thin-fire-n"))
    );
    top.Hang(5, 9);

    Break(world, flue);
    Break(world, ring);

    Assert.Equal(0, world.GetBlock(flue).Id);
    Assert.Equal(0, world.GetBlock(ring).Id);
    Assert.Same(top, world.Accessor.GetBlockEntity(top.Pos));
    Assert.Same(top, pull.ChainedTop);
    Assert.Equal(5, top.Chain);
    Assert.Equal(0, Returned(world));
  }

  private sealed record Drawn(Vec3d Foot, Vec3d Along);

  // The model matrix the chain is drawn with; null while none draws.
  private static float[]? Model(TestWorld world) {
    ICoreClientAPI api = world.ClientApi;
    IStandardShaderProgram shader = Substitute.For<IStandardShaderProgram>();
    api.Render.StandardShader.Returns(shader);
    float[]? model = null;
    shader.ModelMatrix = Arg.Do<float[]>(m => model = (float[])m.Clone());
    foreach (ChainRenderer chain in Chains(api))
      chain.OnRenderFrame(0f, EnumRenderStage.Opaque);
    return model;
  }

  // What the client's chain renderers draw now; null while none draws.
  private static Drawn? Render(TestWorld world) {
    if (Model(world) is not { } model)
      return null;
    Vec3d cam = world.ClientApi.World.Player.Entity.CameraPos;
    return new(
      new Vec3d(
        model[12] + cam.X - At.X,
        model[13] + cam.Y - At.Y,
        model[14] + cam.Z - At.Z
      ),
      new Vec3d(model[4], model[5], model[6])
    );
  }

  // The chain renderers registered and not taken off.
  private static List<ChainRenderer> Chains(ICoreClientAPI api) {
    List<ChainRenderer> live = [];
    foreach (var call in api.Event.ReceivedCalls()) {
      if (call.GetArguments().FirstOrDefault() is not ChainRenderer chain)
        continue;
      if (call.GetMethodInfo().Name == "RegisterRenderer")
        live.Add(chain);
      else if (call.GetMethodInfo().Name == "UnregisterRenderer")
        live.Remove(chain);
    }
    return live;
  }

  private static void Near(Vec3d expected, Vec3d actual) {
    Assert.Equal(expected.X, actual.X, 0.002);
    Assert.Equal(expected.Y, actual.Y, 0.002);
    Assert.Equal(expected.Z, actual.Z, 0.002);
  }

  // The drawn ring's pivot and lever's eye in voxels from the pull's cell, turned about that cell by the side.
  private static (Vec3d Foot, Vec3d Along) Ends(string side, bool open) {
    Vec3d ring = open ? new(8, 4.498, 2.994) : new(6, 12.46, 3);
    Vec3d eye = open ? new(8, 149.35, 2.78) : new(8, 157.26, 4.41);
    Vec3d Turn(Vec3d p) {
      var (x, z) = ExOrientation.RotateXZ(
        p.X / 16 - 0.5,
        p.Z / 16 - 0.5,
        ExOrientation.AngleFromSide(side)
      );
      return new(x + 0.5, p.Y / 16, z + 0.5);
    }
    Vec3d a = Turn(ring),
      along = Turn(eye).SubCopy(a.X, a.Y, a.Z).Normalize();
    return (
      a.AddCopy(along.X * 3 / 16, along.Y * 3 / 16, along.Z * 3 / 16),
      along
    );
  }

  private TestWorld Client() {
    TestWorld world = Stand();
    world.ClientTesselates = true;
    world.ClientApi.World.Player.Entity.Returns(
      new EntityPlayer { CameraPos = new Vec3d(2, 3, 4) }
    );
    return world;
  }

  // Mutation: FootLift is 0.
  [Theory]
  [InlineData("n", false, true)]
  [InlineData("n", false, false)]
  [InlineData("n", true, true)]
  [InlineData("e", false, false)]
  [InlineData("w", true, false)]
  public void The_chain_runs_from_ring_to_eye_however_the_two_load(
    string side,
    bool open,
    bool pullFirst
  ) {
    TestWorld world = Client();
    BlockEntityPuddlingPull pull = PlacePull(world, At, side);
    BlockEntityPuddlingTop top = PlaceTop(world, 9, side);
    top.Hang(5, 9);
    if (open)
      top.Toggle();
    ClientTwin.Stand(world, world.Accessor.GetBlockEntity(top.EyeCell)!);
    if (pullFirst) {
      ClientTwin.Stand(world, pull);
      ClientTwin.Stand(world, top);
    } else {
      ClientTwin.Stand(world, top);
      Assert.Null(Render(world));
      ClientTwin.Stand(world, pull);
    }

    Drawn drawn = Render(world)!;

    var (foot, along) = Ends(side, open);
    Near(foot, drawn.Foot);
    Near(along, drawn.Along);
  }

  // Both entities exist before either is initialised, as at a world load. Mutations: the top takes a pull that has
  // no Api; the pull does not rest when it is initialised.
  [Theory]
  [InlineData("n", false, true)]
  [InlineData("n", true, true)]
  [InlineData("e", true, true)]
  [InlineData("n", false, false)]
  [InlineData("n", true, false)]
  [InlineData("w", true, false)]
  public void The_chain_is_drawn_when_both_load_together(
    string side,
    bool open,
    bool topFirst
  ) {
    TestWorld world = Client();
    BlockEntityPuddlingPull pull = PlacePull(world, At, side);
    BlockEntityPuddlingTop top = PlaceTop(world, 9, side);
    top.Hang(5, 9);
    if (open)
      top.Toggle();
    ClientTwin.Stand(world, world.Accessor.GetBlockEntity(top.EyeCell)!);

    if (topFirst)
      ClientTwin.Stand(world, top, pull);
    else
      ClientTwin.Stand(world, pull, top);

    Drawn drawn = Render(world)!;
    var (foot, along) = Ends(side, open);
    Near(foot, drawn.Foot);
    Near(along, drawn.Along);
  }

  // 144.82 voxels from ring to eye, less 4.9, and the shackle's 2.05 over the links. Mutation: the shackle is not
  // moved to the eye end.
  [Fact]
  public void The_mesh_ends_in_the_shackle_short_of_the_eye() {
    TestWorld world = Client();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    top.Hang(5, 9);
    List<MeshData> meshes = [];
    world
      .ClientApi.Render.UploadMesh(Arg.Any<MeshData>())
      .Returns(ci => {
        meshes.Add(ci.Arg<MeshData>());
        return Substitute.For<MeshRef>();
      });

    ClientTwin.Stand(world, top);

    float[] Heights(MeshData m) =>
      [.. Enumerable.Range(0, m.VerticesCount).Select(i => m.xyz[i * 3 + 1])];
    Assert.Equal(9, meshes.Count);
    Assert.Equal(0f, Heights(meshes[0]).Min(), 0.001f);
    Assert.Equal(141.97f / 16f, Heights(meshes[^1]).Max(), 0.002f);
  }

  // The eye is read from the drawn shapes: the long arm's eye bar under it, its cheeks before and behind it and the
  // outer arm over it. Mutations: the chain ends 1.07 shorter, as under the eye bar; the mesh is not turned.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_shackle_passes_through_the_eye_at_both_poses(string side) {
    var shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          "puddlingtop.json"
        )
      )
    );
    var (bar, barFrom, barTo) = Element(shape, "LongEyeBar");
    var (_, _, cheekB) = Element(shape, "LongEyeCheekB");
    var (_, cheekA, _) = Element(shape, "LongEyeCheekA");
    var (_, over, _) = Element(shape, "LongArmOuter");
    var (_, pivot, _) = Element(shape, "Lever");
    double arm = (double)bar.Parent!.Parent!.Parent!["rotationX"]!;
    double thrown = (double)
      shape["animations"]!.Single(a => (string)a["code"]! == "open")[
        "keyframes"
      ]!.Last!["elements"]!["Lever"]!["rotationX"]!;

    for (int drop = 9; drop <= 16; drop++)
      foreach (bool open in new[] { false, true }) {
        TestWorld world = Client();
        BlockEntityPuddlingPull pull = PlacePull(world, At, side);
        BlockEntityPuddlingTop top = PlaceTop(world, drop, side);
        top.Hang(BlockEntityPuddlingTop.LengthsFor(drop), drop);
        if (open)
          top.Toggle();
        List<MeshData> meshes = [];
        world
          .ClientApi.Render.UploadMesh(Arg.Any<MeshData>())
          .Returns(ci => {
            meshes.Add(ci.Arg<MeshData>());
            return Substitute.For<MeshRef>();
          });
        ClientTwin.Stand(world, world.Accessor.GetBlockEntity(top.EyeCell)!);
        ClientTwin.Stand(world, pull);
        ClientTwin.Stand(world, top);
        float[] m = Model(world);
        Vec3d cam = world.ClientApi.World.Player.Entity.CameraPos;

        MeshData head = meshes[^1];
        float crest = Enumerable
          .Range(0, head.VerticesCount)
          .Max(i => head.xyz[i * 3 + 1]);
        // The shackle's top vertices in the top's own shape, the lever and its arm unturned.
        List<Vec3d> ends = [];
        for (int i = 0; i < head.VerticesCount; i++) {
          float x = head.xyz[i * 3],
            y = head.xyz[i * 3 + 1],
            z = head.xyz[i * 3 + 2];
          if (y < crest - 0.001f)
            continue;
          double wx = m[0] * x + m[4] * y + m[8] * z + m[12] + cam.X,
            wy = m[1] * x + m[5] * y + m[9] * z + m[13] + cam.Y,
            wz = m[2] * x + m[6] * y + m[10] * z + m[14] + cam.Z;
          var (nx, nz) = ExOrientation.RotateXZ(
            wx - At.X - 0.5,
            wz - At.Z - 0.5,
            -ExOrientation.AngleFromSide(side)
          );
          double py = (wy - At.Y) * 16 - 16 * drop - pivot[1],
            pz = (nz + 0.5) * 16 + 32 - pivot[2];
          double turn = -((open ? thrown : 0) + arm) * Math.PI / 180;
          ends.Add(
            new Vec3d(
              (nx + 0.5) * 16,
              pivot[1] + py * Math.Cos(turn) - pz * Math.Sin(turn),
              pivot[2] + py * Math.Sin(turn) + pz * Math.Cos(turn)
            )
          );
        }

        string at = $"drop {drop}, {(open ? "open" : "shut")}";
        Assert.All(
          ends,
          p => {
            Assert.True(p.Y > barTo[1] && p.Y < over[1], $"{at}: y {p.Y:0.00}");
            Assert.True(
              p.Z > cheekB[2] && p.Z < cheekA[2],
              $"{at}: z {p.Z:0.00}"
            );
          }
        );
        Assert.True(ends.Min(p => p.X) < barFrom[0], at);
        Assert.True(ends.Max(p => p.X) > barTo[0], at);
      }
  }

  // An element of a shape and its ends in voxels of the shape, its own and every turn above it left out.
  private static (JToken Element, double[] From, double[] To) Element(
    JObject shape,
    string name
  ) {
    JToken element = shape
      .Descendants()
      .OfType<JObject>()
      .Single(o => (string?)o["name"] == name);
    double[] from = [0, 0, 0];
    for (JToken? at = element; at is not null; at = at.Parent)
      if (at is JObject { } part && part["from"] is { } start)
        for (int i = 0; i < 3; i++)
          from[i] += (double)start[i]!;
    double[] to =
    [
      .. from.Select(
        (f, i) => f + (double)element["to"]![i]! - (double)element["from"]![i]!
      ),
    ];
    return (element, from, to);
  }

  // Mutation: FromTreeAttributes does not call Redraw.
  [Theory]
  [InlineData("unload")]
  [InlineData("remove")]
  public void The_renderer_follows_the_top(string gone) {
    TestWorld world = Client();
    BlockEntityPuddlingPull pull = PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    top.Toggle();
    ClientTwin.Stand(world, world.Accessor.GetBlockEntity(top.EyeCell)!);
    var motion = ClientTwin
      .Stand(world, pull)[0]
      .Twin.GetBehavior<BEBehaviorMotion>()!;
    ClientTwin damper = ClientTwin.Stand(world, top)[0];
    Assert.Empty(Chains(world.ClientApi));

    top.Hang(5, 9);
    Assert.True(damper.Sync());
    ChainRenderer first = Assert.Single(Chains(world.ClientApi));
    top.Hang(0, 9);
    Assert.True(damper.Sync());
    Assert.Empty(Chains(world.ClientApi));
    top.Hang(5, 9);
    Assert.True(damper.Sync());
    ChainRenderer second = Assert.Single(Chains(world.ClientApi));
    Assert.NotSame(first, second);
    damper.Twin.OnExchanged(damper.Twin.Block);
    Assert.NotSame(second, Assert.Single(Chains(world.ClientApi)));

    if (gone == "unload")
      damper.Twin.OnBlockUnloaded();
    else
      damper.Twin.OnBlockRemoved();

    Assert.Empty(Chains(world.ClientApi));
    if (gone == "remove")
      Assert.NotNull(motion.Played("closed"));
  }

  // Stands the client twin of every entity in the pull's column, and of the top.
  private static void StandClient(TestWorld world, BlockEntity? top) =>
    ClientTwin.Stand(
      world,
      [
        .. Enumerable
          .Range(0, 18)
          .Select(up => world.Accessor.GetBlockEntity(At.UpCopy(up)))
          .Append(top)
          .OfType<BlockEntity>()
          .Distinct(),
      ]
    );

  // What the client answers for the chain in hand aimed at pos.
  private AimedPlacement? Preview(TestWorld world, BlockPos? pos = null) {
    IWorldAccessor server = _hand.Entity.World;
    _hand.Entity.World = world.ClientApi.World;
    AimedPlacement? shown = BlockPuddlingPull.ChainGhost(
      _hand.Player,
      Sel(pos ?? At)
    );
    _hand.Entity.World = server;
    return shown;
  }

  // Mutations: ChainGhost passes no refusal on; it answers no missing hammer.
  [Theory]
  [InlineData("none", null)]
  [InlineData("hammer", "exlib-handassembly-needstool")]
  [InlineData("pull", "iiex-chain-nopull")]
  [InlineData("top", "iiex-chain-topunbuilt")]
  [InlineData("blocked", "iiex-chain-blocked")]
  [InlineData("part", "iiex-chain-part")]
  [InlineData("few", "iiex-chain-toofew")]
  public void The_preview_and_the_click_give_the_same_answer(
    string fault,
    string? code
  ) {
    TestWorld world = Client();
    PlacePull(world, At, "n", bolted: fault != "pull");
    BlockEntityPuddlingTop top = PlaceTop(
      world,
      9,
      "n",
      finished: fault != "top"
    );
    if (fault == "blocked") {
      Solid(world, 3);
      Solid(world, 4);
    }
    if (fault == "part")
      Across(world, 4, 0, "iiex:mpenergy-bevel-we");
    TestPlayer player = HoldChain(world, fault == "few" ? 4 : 5);
    if (fault == "hammer")
      player.OffHandSlot.Itemstack = null;
    StandClient(world, top);

    AimedPlacement? shown = Preview(world);

    Assert.NotNull(shown?.Mesh);
    Assert.Equal((At, code), (shown.Cell, shown.Refusal));
    Assert.Empty(player.ServerPlayer!.ReceivedCalls().Where(IsError));
    Assert.Equal(0, top.Chain);

    Click(world);

    Assert.Equal(
      code,
      player
        .ServerPlayer.ReceivedCalls()
        .Where(IsError)
        .Select(c => (string)c.GetArguments()[0]!)
        .SingleOrDefault()
    );
    Assert.Equal(code == null ? 5 : 0, top.Chain);
  }

  // Mutation: a top chained already answers as one with no chain.
  [Theory]
  [InlineData("chained")]
  [InlineData("aside")]
  [InlineData("notop")]
  public void No_chain_is_shown_where_none_could_hang(string why) {
    TestWorld world = Client();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop? top =
      why == "notop" ? null : PlaceTop(world, 9, "n");
    if (why == "chained")
      top!.Hang(5, 9);
    TestPlayer player = HoldChain(world, 8);
    StandClient(world, top);
    BlockPos aim = why == "aside" ? top!.Pos : At;

    Assert.Null(Preview(world, aim));

    Click(world, aim);
    Assert.Equal(why == "chained" ? 5 : 0, top?.Chain ?? 0);
    Assert.Equal(8, player.ActiveSlot.Itemstack!.StackSize);
  }

  // The lever's eye swings 7.91 voxels down and 1.63 back as the damper opens. Mutations: the shown chain is not
  // tipped to the eye; it is built again at every look.
  [Theory]
  [InlineData("n", false)]
  [InlineData("e", false)]
  [InlineData("s", false)]
  [InlineData("w", false)]
  [InlineData("n", true)]
  [InlineData("e", true)]
  public void The_shown_chain_runs_from_the_ring_to_the_lever(
    string side,
    bool open
  ) {
    TestWorld world = Client();
    PlacePull(world, At, side);
    BlockEntityPuddlingTop top = PlaceTop(world, 9, side);
    if (open)
      top.Toggle();
    HoldChain(world, 5);
    StandClient(world, top);

    MeshData mesh = Preview(world)!.Mesh!;

    var (foot, along) = Ends(side, false);
    if (open) {
      var (x, z) = ExOrientation.RotateXZ(
        0,
        -1.63 / 16,
        ExOrientation.AngleFromSide(side)
      );
      foot.Add(x, -7.91 / 16, z);
    }
    var run = new List<double>();
    double aside = 0;
    for (int i = 0; i < mesh.VerticesCount; i++) {
      Vec3d from = new Vec3d(
        mesh.xyz[i * 3],
        mesh.xyz[i * 3 + 1],
        mesh.xyz[i * 3 + 2]
      ).SubCopy(foot.X, foot.Y, foot.Z);
      double up = from.X * along.X + from.Y * along.Y + from.Z * along.Z;
      run.Add(up);
      aside = Math.Max(aside, Math.Sqrt(from.LengthSq() - up * up));
    }
    Assert.Equal(0, run.Min(), 0.02);
    Assert.Equal(141.97 / 16, run.Max(), 0.02);
    Assert.InRange(aside, 0, 2 / 16.0);
    Assert.Same(mesh, Preview(world)!.Mesh);
  }

  // Mutation: ItemChain registers no preview.
  [Fact]
  public void The_held_chain_shows_green_and_red_and_goes_with_the_look() {
    TestWorld world = Client();
    PlacePull(world, At, "n");
    BlockEntityPuddlingTop top = PlaceTop(world, 9, "n");
    var chain = new ItemChain {
      Code = new AssetLocation(ChainItem),
      ItemId = 990,
    };
    world.Register(chain);
    TestPlayer player = HoldChain(world, 5);
    player.Entity.CameraPos = new Vec3d();
    player.Entity.World = world.ClientApi.World;
    ICoreClientAPI capi = world.ClientApi;
    capi.World.Player.Entity.Returns(player.Entity);
    IPlayerInventoryManager hands = player.Player.InventoryManager;
    capi.World.Player.InventoryManager.Returns(hands);
    var sent = new List<MeshData>();
    capi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(ci => {
        sent.Add(ci.Arg<MeshData>());
        return new MultiTextureMeshRef([], []);
      });
    chain.OnLoadedNative(capi);
    StandClient(world, top);

    string? Shown(int lengths, BlockPos aim) {
      player.Hold(lengths == 0 ? null : new ItemStack(chain, lengths));
      capi.World.Player.CurrentBlockSelection.Returns(Sel(aim));
      world.StepClientFrames(0.06f, 1);
      return PlacingProjections
        .Of(capi)
        .Select(p => p.Drawn())
        .SingleOrDefault(d => d != null)
        ?["state"]?.ToString();
    }

    Assert.Equal("fits", Shown(5, At));
    Assert.Equal("refused", Shown(4, At));
    MeshData shown = BlockPuddlingPull
      .ChainGhost(player.Player, Sel(At))!
      .Mesh!;
    Assert.Single(sent, m => ReferenceEquals(m, shown));
    Assert.Null(Shown(5, top.Pos));
    Assert.Equal("fits", Shown(5, At));
    Assert.Null(Shown(0, At));
  }
}

using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.BlockStructures.Ladle.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The canal pieces laid by projection in the loaded game: what each spends, the turn offered first, and
/// what leaves a laid piece as it stands.</summary>
[Collection(IiexWorldCollection.Name)]
public class CanalHandLaidTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = Loaded(shared.World);

  private static TestWorld Loaded(TestWorld world) {
    if (world.World.Blocks.OfType<BlockMoltenCanal>().First().Type != null)
      return world;
    foreach (
      Block block in world
        .World.Blocks.Where(b =>
          b
            is BlockMoltenCanal
              or BlockMoltenCanalSlopeRunner
              or BlockSandCastingBed
              or BlockSandCastingSmallFlask
              or BlockLadleSupport
        )
        .ToList()
    ) {
      ReflectionHelpers.SetField(block, "api", world.Api);
      block.OnLoaded(world.Api);
    }
    return world;
  }

  public static TheoryData<string> Types =>
    new() { "straight", "bend", "tjunction", "xjunction", "start", "tap" };

  private Block Code(string code) =>
    _world.World.GetBlock(new AssetLocation(code))
    ?? throw new Xunit.Sdk.XunitException($"{code} is not loaded");

  private Block Piece(string type, string turn = "") =>
    _world.World.Blocks.First(b =>
      b.Code?.Domain == "iiex"
      && b.Code.Path.StartsWith($"molten-canal-{type}-red-{turn}")
    );

  /// <summary>A free cell over rock, with four cells of its own round it.</summary>
  private BlockPos Spot() {
    BlockPos ground = shared.Cell(4).Add(2, 0, 2);
    _world.Place(ground, Code("game:rock-granite"));
    return ground.UpCopy();
  }

  private TestPlayer Layer(BlockPos cell, Block held, bool trowel = true) {
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Sneaking = false;
    foreach (ItemSlot slot in player.Hotbar)
      slot.Itemstack = null;
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y, cell.Z + 3.5);
    player.Entity.Pos.Yaw = Enumerable
      .Range(0, 4)
      .Select(q => q * GameMath.PIHALF)
      .First(yaw => BlockFacing.HorizontalFromYaw(yaw) == BlockFacing.NORTH);
    player.Hold(new ItemStack(held));
    player.HoldOffHand(
      trowel
        ? new ItemStack(
          _world.World.GetItem(new AssetLocation("iiex:trowel-iron"))
        )
        : null
    );
    return player;
  }

  private static BlockSelection Aim(BlockPos at, BlockFacing face) =>
    new() {
      Position = at.Copy(),
      Face = face,
      HitPosition = new Vec3d(
        0.5 + 0.5 * face.Normali.X,
        0.5 + 0.5 * face.Normali.Y,
        0.5 + 0.5 * face.Normali.Z
      ),
    };

  private IReadOnlyList<AssemblyCandidate> Offers(
    TestPlayer player,
    BlockSelection aim
  ) =>
    HandAssemblyCandidates.Of(
      _world.World,
      player.Player,
      player.ActiveSlot.Itemstack!.Block,
      aim
    );

  private AssemblyResult? Lay(
    TestPlayer player,
    BlockSelection aim,
    string candidate
  ) =>
    HandAssemblyServer.Fix(
      _world.World,
      player.Player,
      new AssemblyFix {
        X = aim.Position.X,
        Y = aim.Position.Y,
        Z = aim.Position.Z,
        Face = aim.Face.Index,
        HitX = aim.HitPosition.X,
        HitY = aim.HitPosition.Y,
        HitZ = aim.HitPosition.Z,
        Slot = player.ActiveNumber,
        PartCode = player.ActiveSlot.Itemstack!.Block.Code.ToString(),
        CandidateCode = candidate,
      }
    );

  // Fails when HandLaid is dropped from the type's def (no spec), or the laying takes a fastener or a second use.
  [Theory]
  [MemberData(nameof(Types))]
  public void A_piece_is_laid_for_itself_and_one_use_of_the_trowel(string type) {
    BlockPos cell = Spot();
    TestPlayer player = Layer(cell, Piece(type));
    BlockSelection aim = Aim(cell.DownCopy(), BlockFacing.UP);
    ItemStack trowel = player.OffHandSlot.Itemstack!;
    int uses = trowel.Collectible.GetRemainingDurability(trowel);
    string shown = Offers(player, aim)[0].Block.Code.ToString();

    AssemblyResult? refused = Lay(player, aim, shown);

    Assert.Null(refused);
    Assert.Equal(shown, _world.GetBlock(cell).Code.ToString());
    HandAssemblySpec spec = HandAssemblySpec.Of(_world.GetBlock(cell))!;
    Assert.True(spec.Laid);
    Assert.Equal("iiex:trowel-*", spec.Tool);
    Assert.Null(player.ActiveSlot.Itemstack);
    Assert.Equal(uses - 1, trowel.Collectible.GetRemainingDurability(trowel));
  }

  // Fails when a piece is laid by the hand alone (HandLaid dropped from the def).
  [Fact]
  public void A_piece_without_a_trowel_is_refused() {
    BlockPos cell = Spot();
    TestPlayer player = Layer(cell, Piece("straight"), trowel: false);

    AssemblyResult? refused = Lay(
      player,
      Aim(cell.DownCopy(), BlockFacing.UP),
      Piece("straight", "ns").Code.ToString()
    );

    Assert.Equal("exlib-handassembly-needstool", refused?.Code);
    Assert.Equal(0, _world.GetBlock(cell).Id);
    Assert.NotNull(player.ActiveSlot.Itemstack);
  }

  // Fails when CandidateRank is dropped from the canal: the look north gives the ns straight first.
  [Theory]
  [InlineData(false, "ns")]
  [InlineData(true, "we")]
  public void A_straight_beside_a_run_continues_it_first(bool run, string first) {
    BlockPos cell = Spot();
    if (run)
      _world.Place(cell.EastCopy(), Piece("straight", "we"));
    TestPlayer player = Layer(cell, Piece("straight"));

    IReadOnlyList<AssemblyCandidate> offered = Offers(
      player,
      Aim(cell.DownCopy(), BlockFacing.UP)
    );

    Assert.Equal(["ns", "we"], offered.Select(c => c.Token).Order());
    Assert.Equal(first, offered[0].Token);
  }

  // Fails when the brick is lost between steps: a candidate then wears another colour than the piece held.
  [Theory]
  [MemberData(nameof(Types))]
  public void Every_step_keeps_the_brick_of_the_piece_held(string type) {
    BlockPos cell = Spot();
    TestPlayer player = Layer(cell, Piece(type));

    IReadOnlyList<AssemblyCandidate> offered = Offers(
      player,
      Aim(cell.DownCopy(), BlockFacing.UP)
    );

    Assert.Equal(
      _world.World.Blocks.Count(b =>
        b.Code?.Domain == "iiex"
        && b.Code.Path.StartsWith($"molten-canal-{type}-red-")
      ),
      offered.Count
    );
    Assert.All(offered, c => Assert.Equal("red", c.Block.Variant["brick"]));
  }

  // Fails when a side of the canal without a connector back is taken for open: the cross then stands against it.
  [Fact]
  public void A_cross_against_the_side_of_a_straight_is_refused() {
    BlockPos cell = Spot();
    _world.Place(cell.EastCopy(), Piece("straight", "ns"));
    TestPlayer player = Layer(cell, Piece("xjunction"));

    string? refusal = HandAssemblyCandidates.EmptyRefusal(
      _world.World,
      player.Player,
      Piece("xjunction"),
      Aim(cell.DownCopy(), BlockFacing.UP)
    );

    Assert.StartsWith("exlib-handassembly-crossrefused", refusal);
  }

  private Block Receiver(string kind, BlockPos at, BlockFacing toCanal) =>
    kind switch {
      "bed" => _world.World.Blocks.OfType<BlockSandCastingBed>().First(),
      "flask" => _world
        .World.Blocks.OfType<BlockSandCastingSmallFlask>()
        .First(b =>
          BlockEntitySandCastingCell
            .LaunderFacingsAt(b, at, at)
            .Contains(toCanal)
        ),
      "support" => _world
        .World.Blocks.OfType<BlockLadleSupport>()
        .First(b => b.FacingLadle == toCanal.Opposite),
      _ => _world
        .World.Blocks.OfType<BlockMoltenCanalSlopeRunner>()
        .First(b => b.InletFace == toCanal),
    };

  // Fails when IsValidNonNetworkConnection leaves the receiver out, so its side is only a support: the ns straight
  // is then offered there as well.
  [Theory]
  [InlineData("bed")]
  [InlineData("flask")]
  [InlineData("support")]
  [InlineData("runner")]
  public void A_straight_aimed_at_a_receiver_joins_it(string kind) {
    BlockPos cell = Spot();
    BlockPos at = cell.EastCopy();
    _world.Place(at, Receiver(kind, at, BlockFacing.WEST));
    TestPlayer player = Layer(cell, Piece("straight"));

    AssemblyCandidate offered = Assert.Single(
      Offers(player, Aim(at, BlockFacing.WEST))
    );

    Assert.Equal("we", offered.Token);
    Assert.Equal([BlockFacing.WEST], offered.OpenArms);
  }

  // Fails when the vertical-face rule is dropped from IsValidNonNetworkConnection: the top asks an arm down, and
  // nothing is offered.
  [Fact]
  public void On_the_top_of_a_bed_every_turn_is_offered() {
    BlockPos cell = Spot();
    _world.Place(
      cell.DownCopy(),
      _world.World.Blocks.OfType<BlockSandCastingBed>().First()
    );
    TestPlayer player = Layer(cell, Piece("bend"));

    IReadOnlyList<AssemblyCandidate> offered = Offers(
      player,
      Aim(cell.DownCopy(), BlockFacing.UP)
    );

    Assert.Equal(
      ["en", "nw", "se", "ws"],
      offered.Select(c => c.Token).Order()
    );
  }

  private BlockEntityMoltenCanalTap TapWithMold(BlockPos cell) {
    _world.Place(cell, Piece("tap", "n"), new BlockEntityMoltenCanalTap());
    var tap = (BlockEntityMoltenCanalTap)_world.GetBlockEntity(cell)!;
    _world.Attach(tap);
    tap.AddMold(
      new ItemStack(_world.World.Blocks.First(b => MoldFits.IsOversize(b)))
    );
    Assert.True(tap.HasContent);
    return tap;
  }

  // Fails when HandAssemblyControl.Press passes the click on to the tap: no packet lays the straight.
  [Fact]
  public void A_straight_in_hand_is_laid_at_a_tap_that_keeps_its_mold() {
    BlockPos cell = Spot();
    BlockEntityMoltenCanalTap tap = TapWithMold(cell);
    TestPlayer player = Layer(cell, Piece("straight"));
    var channel = Substitute.For<IClientNetworkChannel>();
    var control = new HandAssemblyControl(channel, (_, _) => { });

    bool taken = control.Press(
      _world.World,
      player.Player,
      Aim(cell, BlockFacing.NORTH),
      sneak: true
    );

    AssemblyFix fix = Assert.Single(
      channel
        .ReceivedCalls()
        .SelectMany(call => call.GetArguments())
        .OfType<AssemblyFix>()
    );
    Assert.True(taken);
    Assert.Null(HandAssemblyServer.Fix(_world.World, player.Player, fix));
    Assert.EndsWith(
      "straight-red-ns",
      _world.GetBlock(cell.NorthCopy()).Code.Path
    );
    Assert.True(tap.HasContent);
  }

  // Fails when the sneak click of an empty hand no longer reaches the tap (mutant: the sneak branch of
  // BlockMoltenCanalTap.OnBlockInteractStart returns early).
  [Fact]
  public void An_empty_hand_takes_the_mold_off_the_tap() {
    BlockPos cell = Spot();
    BlockEntityMoltenCanalTap tap = TapWithMold(cell);
    TestPlayer player = Layer(cell, Piece("straight"), trowel: false);
    player.Hold(null);
    var control = new HandAssemblyControl(
      Substitute.For<IClientNetworkChannel>(),
      (_, _) => { }
    );

    bool taken = control.Press(
      _world.World,
      player.Player,
      Aim(cell, BlockFacing.NORTH),
      sneak: true
    );
    player.Interact(cell, null, sneak: true);

    Assert.False(taken);
    Assert.False(tap.HasContent);
    Assert.Contains(player.Hotbar, s => s.Itemstack?.Block is BlockToolMold);
  }

  // Fails when the def calls HandAssembly and not HandLaid: the canal across the side turns the straight, the empty
  // floor breaks it and the wrench is offered. The piece holds no record of a player's hand.
  [Fact]
  public void A_laid_straight_keeps_its_turn_whatever_changes_beside_it() {
    BlockPos cell = Spot();
    Block straight = Piece("straight", "ns");
    _world.Place(cell, straight, new BlockEntityMoltenCanal());
    _world.Attach(_world.GetBlockEntity(cell)!);

    _world.Place(cell.EastCopy(), Piece("straight", "we"));
    _world
      .GetBlock(cell)
      .OnNeighbourBlockChange(_world.World, cell, cell.EastCopy());
    string beside = _world.GetBlock(cell).Code.Path;

    _world.Accessor.SetBlock(0, cell.EastCopy());
    _world.Accessor.SetBlock(0, cell.DownCopy());
    _world
      .GetBlock(cell)
      .OnNeighbourBlockChange(_world.World, cell, cell.DownCopy());
    string bare = _world.GetBlock(cell).Code.Path;

    ((BlockNetworkNode)straight).Rotate(
      _world.Player().Entity,
      Aim(cell, BlockFacing.UP),
      1
    );

    Assert.Equal((straight.Code.Path, straight.Code.Path), (beside, bare));
    Assert.Equal(straight.Code.Path, _world.GetBlock(cell).Code.Path);
    Assert.Null(straight.GetInterface<IWrenchOrientable>(_world.World, cell));
  }

  // Fails when the family asks a tool tier or its resistance or material leaves the game's brick course.
  [Theory]
  [MemberData(nameof(Types))]
  public void A_piece_breaks_as_the_games_brick_course_does(string type) {
    Block course = _world.World.Blocks.First(b =>
      b.Code?.Domain == "game" && b.Code.Path.StartsWith("brickcourse-")
    );
    Block piece = Piece(type);

    Assert.Equal(
      (course.BlockMaterial, course.Resistance, course.RequiredMiningTier),
      (piece.BlockMaterial, piece.Resistance, piece.RequiredMiningTier)
    );
    Assert.Equal((2f, 0), (piece.Resistance, piece.RequiredMiningTier));
  }

  // Fails when a break by either tool drops nothing, or a piece beside its own (mutant: GetDrops returning none).
  [Theory]
  [InlineData(null)]
  [InlineData("game:pickaxe-copper")]
  public void A_broken_piece_gives_one_of_itself(string? tool) {
    BlockPos cell = Spot();
    Block placed = Piece("straight", "we");
    _world.Place(cell, placed, new BlockEntityMoltenCanal());
    _world.Attach(_world.GetBlockEntity(cell)!);
    TestPlayer player = Layer(cell, placed, trowel: false);
    player.Hold(
      tool == null
        ? null
        : new ItemStack(_world.World.GetItem(new AssetLocation(tool)))
    );

    placed.OnBlockBroken(_world.World, cell, player.Player);

    Assert.Equal(0, _world.GetBlock(cell).Id);
    ItemStack drop = Assert.Single(_world.Drops);
    Assert.Equal(
      (Piece("straight", "ns").Code.ToString(), 1),
      (drop.Collectible.Code.ToString(), drop.StackSize)
    );
  }
}

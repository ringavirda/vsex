using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The column parts, the beam and the bracket are placed only by hand assembly: what each declares, the candidates the beam offers, the refusal of a survival placement outside the handler, what a creative placement owes, and what a break loses.</summary>
[Collection(IiexWorldCollection.Name)]
public class StructuralHandAssemblyTests(IiexWorld shared)
  : IClassFixture<IiexWorld> {
  private static readonly string[] Codes =
  [
    "castiron-column-round-base",
    "castiron-column-round-shaft",
    "castiron-column-round-head",
    "castiron-column-square-base",
    "castiron-column-square-shaft",
    "castiron-column-square-head",
    "castiron-beam-n",
    "castiron-bracket-n",
  ];

  private readonly TestWorld _world = shared.World;

  public static IEnumerable<object[]> MemberRows =>
    Codes.Select(c => new object[] { c });

  public static IEnumerable<object[]> CreativeRows =>
    new[] { "castiron-column-round-base", "castiron-beam-n" }.Select(c =>
      new object[] { c }
    );

  private Block Member(string code) {
    Block block = _world.World.GetBlock(new AssetLocation($"iiex:{code}"));
    ReflectionHelpers.SetField(block, "api", _world.Api);
    block.OnLoaded(_world.Api);
    return block;
  }

  private BlockPos Ground() {
    BlockPos ground = shared.Cell(4);
    _world.Place(
      ground,
      _world.World.GetBlock(new AssetLocation("game:rock-granite"))
    );
    return ground;
  }

  private bool TryPlace(
    TestPlayer player,
    Block block,
    BlockPos ground,
    out string failure
  ) {
    failure = "";
    return block.TryPlaceBlock(
      _world.World,
      player.Player,
      new ItemStack(block),
      new BlockSelection {
        Position = ground.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      },
      ref failure
    );
  }

  // Fails when a placement pays other than one bundle of iiex:bolt, or the tool is not a wrench (mutant: perJoint 2 in the definition).
  [Theory]
  [MemberData(nameof(MemberRows))]
  public void Member_PlacingPaysOneBundle(string code) {
    HandAssemblySpec spec =
      HandAssemblySpec.Of(Member(code))
      ?? throw new Xunit.Sdk.XunitException(
        $"{code} opts out of hand assembly"
      );

    Assert.Equal(1, spec.PerJoint);
    Assert.Equal("iiex:bolt", spec.Fastener);
    Assert.True(WildcardUtil.Match(spec.Tool, "game:wrench-iron"));
  }

  // Fails when a survival placement outside the handler lands the member (mutant: HandAssembly removed from the column chain, or from the bracket chain).
  [Theory]
  [MemberData(nameof(MemberRows))]
  public void Member_PlaceRefused(string code) {
    BlockPos ground = Ground();
    BlockPos cell = ground.UpCopy();
    if (code.Contains("bracket"))
      _world.Place(
        cell.NorthCopy(),
        _world.World.GetBlock(new AssetLocation("game:rock-granite"))
      );
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    player.OffHandSlot.Itemstack = new ItemStack(
      _world.World.GetItem(new AssetLocation("game:wrench-iron"))
    );
    player.Hotbar[1].Itemstack = new ItemStack(
      _world.World.GetItem(new AssetLocation("iiex:bolt")),
      4
    );

    bool placed = TryPlace(player, Member(code), ground, out string failure);

    Assert.False(placed);
    Assert.Equal("__ignore__", failure);
    Assert.Equal(0, _world.World.BlockAccessor.GetBlock(cell).Id);
    Assert.Equal(4, player.Hotbar[1].StackSize);
  }

  // Fails when the beam offers its facings in the scheme's order, not the player's look first (mutant: .Behavior("ExOrientable") removed from the beam chain, one candidate).
  [Fact]
  public void Beam_FacingTowardPlayerFirst() {
    BlockPos ground = Ground();
    BlockPos cell = ground.UpCopy();
    Block beam = Member("castiron-beam-n");
    var selection = new BlockSelection {
      Position = ground.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };
    TestPlayer south = _world.Player();
    south.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    TestPlayer west = _world.Player();
    west.Entity.Pos.SetPos(cell.X - 2.5, cell.Y + 0.5, cell.Z + 0.5);

    IReadOnlyList<AssemblyCandidate> fromSouth = HandAssemblyCandidates.Of(
      _world.World,
      south.Player,
      beam,
      selection
    );
    IReadOnlyList<AssemblyCandidate> fromWest = HandAssemblyCandidates.Of(
      _world.World,
      west.Player,
      beam,
      selection
    );

    Assert.Equal(4, fromSouth.Count);
    Assert.Equal("iiex:castiron-beam-n", fromSouth[0].Block.Code.ToString());
    Assert.Equal("iiex:castiron-beam-e", fromWest[0].Block.Code.ToString());
  }

  // Fails when a survival fix of a bracket with no wall gives other than the bracket's own refusal (mutant: Allows gives no failure code).
  [Fact]
  public void Bracket_NoWallFixAnswersNeedWall() {
    BlockPos ground = Ground();
    BlockPos cell = ground.UpCopy();
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Survival;
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    Block bracket = Member("castiron-bracket-n");
    player.Hold(new ItemStack(bracket));
    player.HoldOffHand(
      new ItemStack(_world.World.GetItem(new AssetLocation("game:wrench-iron")))
    );
    player.Hotbar[1].Itemstack = new ItemStack(
      _world.World.GetItem(new AssetLocation("iiex:bolt")),
      4
    );
    System.Reflection.Assembly lib = typeof(HandAssemblySpec).Assembly;
    object fix = System.Activator.CreateInstance(
      lib.GetType("ExpandedLib.Assembling.AssemblyFix")!
    )!;
    void Set(string name, object value) =>
      fix.GetType().GetField(name)!.SetValue(fix, value);
    Set("X", ground.X);
    Set("Y", ground.Y);
    Set("Z", ground.Z);
    Set("Face", BlockFacing.UP.Index);
    Set("HitX", 0.5);
    Set("HitY", 0.5);
    Set("HitZ", 0.5);
    Set("Slot", player.ActiveNumber);
    Set("PartCode", bracket.Code.ToString());
    Set("CandidateCode", "iiex:castiron-bracket-n");

    object? result = lib.GetType("ExpandedLib.Assembling.HandAssemblyServer")!
      .GetMethod("Fix")!
      .Invoke(null, [_world.World, player.Player, fix]);

    Assert.NotNull(result);
    Assert.Equal(
      "iiex-bracket-needwall",
      result.GetType().GetField("Code")!.GetValue(result)
    );
    Assert.Equal(4, player.Hotbar[1].StackSize);
  }

  // Fails when a creative placement is not recorded fixed and free of fasteners (mutant: HandAssembly removed from the column chain, no record).
  [Theory]
  [MemberData(nameof(CreativeRows))]
  public void Member_CreativePlaceOwesNothing(string code) {
    BlockPos ground = Ground();
    BlockPos cell = ground.UpCopy();
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Creative;
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);

    bool placed = TryPlace(player, Member(code), ground, out _);

    Assert.True(placed);
    BEBehaviorAssembled record = Assert.IsType<BEBehaviorAssembled>(
      _world
        .World.BlockAccessor.GetBlockEntity(cell)
        ?.GetBehavior<BEBehaviorAssembled>()
    );
    Assert.True(record.Fixed);
    Assert.True(record.JointFree);
    Assert.Null(record.Joint);
  }

  // Fails when breaking a member returns the fasteners of its joint (mutant: BEBehaviorAssembled spawns Joint in OnBlockBroken, exlib).
  [Fact]
  public void Member_BreakLosesBundle() {
    BlockPos ground = Ground();
    BlockPos cell = ground.UpCopy();
    TestPlayer player = _world.Player();
    player.GameMode = EnumGameMode.Creative;
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y + 0.5, cell.Z + 3.5);
    Assert.True(
      TryPlace(player, Member("castiron-column-round-base"), ground, out _)
    );
    Item bolt = _world.World.GetItem(new AssetLocation("iiex:bolt"));
    _world
      .World.BlockAccessor.GetBlockEntity(cell)!
      .GetBehavior<BEBehaviorAssembled>()!
      .Joint = new ItemStack(bolt, 1);
    int before = _world.Drops.Count;

    _world.World.BlockAccessor.BreakBlock(cell, null);

    List<ItemStack> dropped = _world.Drops.Skip(before).ToList();
    Assert.DoesNotContain(dropped, d => d.Collectible == bolt);
    Assert.Contains(
      dropped,
      d => d.Collectible.Code.Path == "castiron-column-round-base"
    );
  }
}

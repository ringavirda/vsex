using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;
using static IronIndustryExpanded.Tests.SmokeStackSite;

namespace IronIndustryExpanded.Tests;

/// <summary>A flue laid by hand: the placements offered against what it joins, and the trowel it asks.</summary>
[Collection(ItemViewsCollection.Name)]
public class FlueLayingTests : IClassFixture<SmokeStackSite.Loaded> {
  private const string Trowel = "iiex:trowel-iron";

  public static TheoryData<string, string> KindsAndSides {
    get {
      var rows = new TheoryData<string, string>();
      foreach (
        string kind in new[] { "straight-red-ns", "junction-red-neswud" }
      )
        foreach (BlockFacing side in BlockFacing.ALLFACES)
          rows.Add(kind, side.Code);
      return rows;
    }
  }

  private static TestPlayer Layer(BlockPos cell, string kind, bool trowel) {
    TestPlayer player = World.Player("flue-layer");
    player.GameMode = EnumGameMode.Survival;
    player.Entity.Pos.SetPos(cell.X + 0.5, cell.Y, cell.Z + 3.5);
    player.Hold(new ItemStack(Named("iiex:flue-" + kind)));
    player.HoldOffHand(
      trowel
        ? new ItemStack(World.World.GetItem(new AssetLocation(Trowel)))
        : null
    );
    return player;
  }

  private static IReadOnlyList<AssemblyCandidate> Offers(
    TestPlayer player,
    BlockPos aimed,
    BlockFacing face
  ) =>
    HandAssemblyCandidates.Of(
      World.World,
      player.Player,
      player.ActiveSlot.Itemstack!.Block,
      new BlockSelection {
        Position = aimed,
        Face = face,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      }
    );

  private static AssemblyResult? Lay(
    TestPlayer player,
    BlockPos aimed,
    BlockFacing face,
    Block candidate
  ) =>
    HandAssemblyServer.Fix(
      World.World,
      player.Player,
      new AssemblyFix {
        X = aimed.X,
        Y = aimed.Y,
        Z = aimed.Z,
        Face = face.Index,
        HitX = 0.5,
        HitY = 0.5,
        HitZ = 0.5,
        Slot = player.ActiveNumber,
        PartCode = player.ActiveSlot.Itemstack!.Block.Code.ToString(),
        CandidateCode = candidate.Code.ToString(),
      }
    );

  // Lays the first placement offered from `beside` into the cell on its `face`, open there.
  private static void LaysAgainst(
    string kind,
    BlockPos beside,
    BlockFacing face
  ) {
    BlockPos cell = beside.AddCopy(face);
    TestPlayer player = Layer(cell, kind, trowel: true);

    AssemblyCandidate first = Offers(player, beside, face)[0];

    Assert.Equal(1, first.Joints);
    Assert.DoesNotContain(face.Opposite, first.OpenArms);
    Assert.Equal(first.Arms.Count - 1, first.OpenArms.Count);
    Assert.Null(Lay(player, beside, face, first.Block));
    var laid = Assert.IsType<BlockBrickFlue>(World.GetBlock(cell));
    Assert.True(laid.OpensTo(face.Opposite));
    Assert.Equal(kind.StartsWith("junction"), laid.IsJunction);
  }

  // Fails when an open side of a flue is no joint, or a placement that misses the one aimed at is offered (mutant: JoinedAt
  // asks the near side of the neighbour).
  [Theory]
  [MemberData(nameof(KindsAndSides))]
  public void A_flue_joins_a_flue_on_every_side(string kind, string side) {
    BlockFacing face = BlockFacing.FromCode(side);
    BlockPos straight = Origin();
    Set(
      straight,
      "iiex:flue-straight-red-"
        + (
          face.Axis == EnumAxis.X ? "we"
          : face.Axis == EnumAxis.Y ? "ud"
          : "ns"
        )
    );
    LaysAgainst(kind, straight, face);

    BlockPos junction = Origin();
    Set(junction, "iiex:flue-junction-red-" + side[0]);
    LaysAgainst(kind, junction, face);
  }

  // Fails when an opening is no joint (mutant: JoinedAt answers for flues alone).
  [Theory]
  [MemberData(nameof(KindsAndSides))]
  public void A_flue_joins_an_opening_on_every_level_side(
    string kind,
    string side
  ) {
    BlockFacing face = BlockFacing.FromCode(side);
    if (face.IsVertical)
      return;
    foreach (char letter in "hfb") {
      BlockPos fire = Origin();
      SetFire(letter, fire, face);
      LaysAgainst(kind, fire, face);
    }
  }

  // Fails when a common brick joins an opening that takes refractory alone (mutant: Fits dropped from JoinedAt).
  [Theory]
  [InlineData("red", 0)]
  [InlineData("tier1", 1)]
  public void A_hot_opening_is_joined_by_refractory_brick_alone(
    string brick,
    int joints
  ) {
    BlockPos at = Origin();
    Fire fire = SetFire('f', at, BlockFacing.NORTH);
    fire.Opening = fire.Opening with { RefractoryOnly = true };
    TestPlayer player = Layer(
      at.NorthCopy(),
      $"junction-{brick}-neswud",
      trowel: true
    );

    Assert.Equal(joints, Offers(player, at, BlockFacing.NORTH)[0].Joints);
  }

  // Fails when the intake is no joint, or the open column of the chimney is named by its air (mutant: the
  // BlockEntitySmokeStackIntake.Of arm of JoinedAt dropped).
  [Fact]
  public void A_chimney_is_joined_at_its_intake_and_its_open_column() {
    Stack stack = Stand().Lay("...");
    var flue = (BlockBrickFlue)Named("iiex:flue-junction-red-neswud");
    var joined = (
      from cell in stack.Base().SelectMany(b => new[] { b, b.UpCopy() })
      from face in BlockFacing.HORIZONTALS
      let opening = FlueOpenings.At(
        World.Accessor,
        cell.AddCopy(face),
        face.Opposite
      )
      where opening != null
      select (
        Air: World.GetBlock(cell.AddCopy(face)).BlockId == 0,
        At: flue.JoinedAt(World.Accessor, cell, face)
      )
    ).ToList();

    Assert.NotEmpty(joined);
    Assert.Contains(joined, j => j.Air);
    Assert.All(joined.Where(j => j.Air), j => Assert.Equal(stack.Intake, j.At));
    BlockFacing front = BlockFacing.FromNormal(
      stack.At(0, 0, -1).SubCopy(stack.Intake).AsVec3i
    );
    Assert.Equal(
      stack.Intake,
      flue.JoinedAt(World.Accessor, stack.At(0, 0, -1), front.Opposite)
    );
  }

  // Fails when a flue goes anywhere without the trowel, a ring of brick included (mutant: the HoldsTool check of
  // HandAssemblyServer.Fix dropped), or a ring offers a level straight first (mutant: CandidateRank always 0).
  [Theory]
  [InlineData("straight-red-ns", false)]
  [InlineData("straight-red-ns", true)]
  [InlineData("straight-red-ud", true)]
  [InlineData("junction-red-neswud", true)]
  public void No_flue_is_laid_without_the_trowel(string kind, bool ring) {
    BlockPos cell = Origin();
    BlockPos ground = cell.DownCopy();
    Set(ground, "game:rock-granite");
    if (ring)
      foreach (int x in new[] { -1, 0, 1 })
        foreach (int z in new[] { -1, 0, 1 })
          if ((x, z) != (0, 0))
            Set(cell.AddCopy(x, 0, z), Red);
    TestPlayer player = Layer(cell, kind, trowel: false);
    Block first = Offers(player, ground, BlockFacing.UP)[0].Block;

    Assert.Equal(
      HandAssemblyServer.NeedsTool,
      Lay(player, ground, BlockFacing.UP, first)?.Code
    );
    Assert.Equal(0, World.GetBlock(cell).BlockId);

    player = Layer(cell, kind, trowel: true);
    Assert.Null(Lay(player, ground, BlockFacing.UP, first));
    Assert.Equal(first.Code, World.GetBlock(cell).Code);
    if (ring && kind.StartsWith("straight"))
      Assert.Equal("ud", first.Variant["orientation"]);
  }

  // Fails when the game's own placing puts a flue into a ring, or does not name the trowel (mutant: the refusal of
  // HandAssemblyGate.Refuses returns before its message).
  [Fact]
  public void The_games_own_placing_names_the_trowel_in_a_ring() {
    BlockPos cell = Origin();
    Set(cell.DownCopy(), "game:rock-granite");
    foreach (int x in new[] { -1, 0, 1 })
      foreach (int z in new[] { -1, 0, 1 })
        if ((x, z) != (0, 0))
          Set(cell.AddCopy(x, 0, z), Red);
    TestPlayer player = Layer(cell, "straight-red-ud", trowel: false);
    string failure = "";

    Assert.False(
      player.ActiveSlot.Itemstack!.Block.TryPlaceBlock(
        World.World,
        player.Player,
        player.ActiveSlot.Itemstack,
        new BlockSelection {
          Position = cell,
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
          DidOffset = true,
        },
        ref failure
      )
    );

    Assert.Equal(0, World.GetBlock(cell).BlockId);
    ((IServerPlayer)player.Player)
      .Received(1)
      .SendIngameError(
        HandAssemblyServer.NeedsTool,
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
  }

  // Fails when the upright flue a world of 0.7.0 holds as an item is laid otherwise than the item of now.
  [Fact]
  public void A_held_upright_flue_offers_what_the_level_one_does() {
    BlockPos cell = Origin();
    BlockPos ground = cell.DownCopy();
    Set(ground, "game:rock-granite");
    string[] Offered(string kind) =>
      [
        .. Offers(Layer(cell, kind, true), ground, BlockFacing.UP)
          .Select(c => c.Block.Code.Path),
      ];

    Assert.Equal(3, Offered("straight-red-ud").Length);
    Assert.Equal(Offered("straight-red-ns"), Offered("straight-red-ud"));
  }

  // Fails when a chimney a world of 0.7.0 holds half built is not finished with the trowel, or its flues are other blocks
  // now (mutants: the HoldsTool check of HandAssemblyServer.Fix dropped; CandidateRank always 0).
  [Fact]
  public void A_half_built_chimney_of_an_older_world_is_finished_with_the_trowel() {
    BlockPos hearth = Origin();
    var saved = (JObject)
      JArray.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Mod("iiex"),
            "tests/Saves/Migrations/iiex-0.7.0/iiex.BlockEntityPuddlingFurnace.json"
          )
        )
      )[0];
    Block block = Named((string)saved["block"]!);
    var furnace = (BlockEntityPuddlingFurnace)
      World.Api.ClassRegistry.CreateBlockEntity(block.EntityClass);
    World.Place(hearth, block, furnace);
    furnace.CreateBehaviors(block, World.World);
    TreeAttribute tree = AlphaTrees.Build((JObject)saved["tree"]!, World.World);
    tree.SetInt("posx", hearth.X);
    tree.SetInt("posy", hearth.Y);
    tree.SetInt("posz", hearth.Z);
    furnace.FromTreeAttributes(tree, World.World);
    World.Initialize(furnace);
    var frame = new PuddlingFrame(
      ExOrientation.AngleFromSide(block.Variant["side"]),
      false
    );
    BlockPos At(int x, int y, int z) => frame.At(hearth, new Vec3i(x, y, z));
    for (int y = 3; y < 10; y++)
      foreach (int x in new[] { 2, 3, 4 })
        foreach (int z in new[] { -2, -1, 0 })
          if ((x, z) != (3, -1))
            Set(At(x, y, z), "iiex:hoopedbrick-thin-red-n");
    foreach (int y in new[] { 3, 4 })
      Set(At(3, y, -1), "iiex:flue-straight-tier1-ud");
    int[] Lacking() {
      List<BlockEntityMultiblockStructure.MissingCell> cells = [];
      furnace.IncompleteBlockCount(cells.Add);
      return
      [
        .. Enumerable
          .Range(3, 7)
          .Where(y => cells.Any(c => c.At.Equals(At(3, y, -1)))),
      ];
    }
    Assert.Equal([5, 6, 7, 8, 9], Lacking());

    for (int y = 5; y < 10; y++) {
      BlockPos below = At(3, y - 1, -1);
      TestPlayer player = Layer(At(3, y, -1), "straight-tier1-ns", false);
      Block first = Offers(player, below, BlockFacing.UP)[0].Block;
      Assert.Equal(
        HandAssemblyServer.NeedsTool,
        Lay(player, below, BlockFacing.UP, first)?.Code
      );
      player = Layer(At(3, y, -1), "straight-tier1-ns", true);
      Assert.Null(Lay(player, below, BlockFacing.UP, first));
    }

    Assert.Empty(Lacking());
    Assert.All(
      Enumerable.Range(3, 7),
      y =>
        Assert.Equal(
          "flue-straight-tier1-ud",
          World.GetBlock(At(3, y, -1)).Code.Path
        )
    );
  }
}

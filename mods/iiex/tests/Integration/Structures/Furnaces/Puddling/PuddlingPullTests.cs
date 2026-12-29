using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling chimney's top and the pull that throws it.</summary>
public class PuddlingPullTests {
  internal static readonly BlockPos At = new(64, 40, 64);

  internal static TestWorld Stand() {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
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
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    world.RegisterItem("iiex:bolt");
    return world;
  }

  private static void Place(
    TestWorld world,
    string code,
    BlockPos pos,
    string side
  ) {
    Block block = world.World.GetBlock(new AssetLocation($"{code}-{side}"));
    Vec3i front = Turned(0, 0, 4, side);
    var player = world.Player();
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

  private static Vec3i Turned(int x, int y, int z, string side) =>
    ExOrientation.RotateOffset(x, y, z, ExOrientation.AngleFromSide(side));

  internal static (
    BlockEntityPuddlingTop Top,
    BlockEntityPuddlingPull Pull
  ) Chimney(
    TestWorld world,
    int height,
    string side,
    int chain = 5,
    bool bolted = true,
    string? topSide = null
  ) {
    topSide ??= side;
    Vec3i eye = Turned(0, 0, 2, topSide);
    BlockPos principal = At.AddCopy(-eye.X, height, -eye.Z);
    Place(world, "iiex:furnace-puddlingpull", At, side);
    Place(world, "iiex:furnace-puddlingtop", principal, topSide);
    var top = (BlockEntityPuddlingTop)world.Accessor.GetBlockEntity(principal)!;
    var pull = (BlockEntityPuddlingPull)world.Accessor.GetBlockEntity(At)!;
    HeldClickTests.Complete(top);
    if (bolted)
      HeldClickTests.Complete(pull);
    if (chain > 0)
      top.Hang(chain, height);
    return (top, pull);
  }

  // Fails when a top laid with a filler over its plate keeps it, or loses one of its own two (mutant: the cell over
  // the plate back in the footprint and the layout).
  [Theory]
  [InlineData("n", false)]
  [InlineData("n", true)]
  [InlineData("w", false)]
  [InlineData("w", true)]
  public void A_filler_over_the_plate_goes_at_load(string side, bool broken) {
    TestWorld world = Stand();
    Place(world, "iiex:furnace-puddlingtop", At, side);
    BlockPos over = At.UpCopy();
    BlockPos[] own =
    [
      .. new[] { 1, 2 }.Select(z =>
      {
        Vec3i off = Turned(0, 0, z, side);
        return At.AddCopy(off.X, off.Y, off.Z);
      }),
    ];
    Assert.Equal(0, world.Accessor.GetBlock(over).Id);
    world.Accessor.SetBlock(world.Accessor.GetBlock(own[0]).Id, over);
    (
      (BlockEntityStructureFiller)world.Accessor.GetBlockEntity(over)
    ).Principal = At.Copy();

    if (broken)
      world.Accessor.GetBlock(At).OnBlockBroken(world.World, At, null);
    LoadPass.Run(world, [At, over, .. own]);

    Assert.Equal(0, world.Accessor.GetBlock(over).Id);
    if (broken)
      Assert.Equal(0, world.Accessor.GetBlock(At).Id);
    Assert.All(
      own,
      at =>
        Assert.Equal(
          !broken,
          world.Accessor.GetBlock(at) is BlockStructureFiller
        )
    );
  }

  private static void Click(TestWorld world) =>
    world
      .Accessor.GetBlock(At)
      .OnBlockInteractStart(
        world.World,
        world.Player().Player,
        new BlockSelection {
          Position = At.Copy(),
          Face = BlockFacing.SOUTH,
          HitPosition = new Vec3d(0.5, 0.5, 0.2),
          SelectionBoxId = BlockPuddlingPull.PullControl,
        }
      );

  [Collection(LangCollection.Name)]
  public class InEnglish {
    // Fails when the pull's info leaves the damper's line out, or says the same open and shut.
    [Fact]
    public void The_pull_says_whether_the_damper_is_open_or_shut() {
      using var english = RealLang.Use("en");
      TestWorld world = Stand();
      var (top, pull) = Chimney(world, 9, "n");
      string Info() {
        var text = new StringBuilder();
        pull.GetBlockInfo(world.Player().Player, text);
        return text.ToString();
      }
      bool open = top.IsOpen;
      string before = BlockEntityStackDamper.StateLine(open);
      string after = BlockEntityStackDamper.StateLine(!open);

      Assert.NotEqual(before, after);
      Assert.Contains(before, Info());
      Assert.DoesNotContain(after, Info());

      Click(world);

      Assert.Equal(!open, top.IsOpen);
      Assert.Contains(after, Info());
      Assert.DoesNotContain(before, Info());
    }
  }

  // Fails when a filler cell of the top is missing or does not turn with its side.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_top_takes_three_cells_turned_by_its_side(string side) {
    TestWorld world = Stand();
    Place(world, "iiex:furnace-puddlingtop", At, side);

    foreach ((int y, int z) in new[] { (0, 1), (0, 2) }) {
      Vec3i off = Turned(0, y, z, side);
      Assert.IsType<BlockStructureFiller>(
        world.Accessor.GetBlock(At.AddCopy(off.X, off.Y, off.Z))
      );
    }
    int found = 0;
    for (int x = -3; x <= 3; x++)
      for (int y = -1; y <= 2; y++)
        for (int z = -3; z <= 3; z++)
          if (world.Accessor.GetBlock(At.AddCopy(x, y, z)) is BlockStructureFiller)
            found++;
    Assert.Equal(2, found);
  }

  // Fails when a stage's payment changes.
  [Fact]
  public void The_top_and_the_pull_are_paid_as_their_stages_say() {
    static string Bill(ExBlockDef def) =>
      string.Join(
        ",",
        def.ToJson()
          .SelectTokens("$..requireStacks[*]")
          .Select(s => $"{(int)s["quantity"]!} {(string)s["code"]!}")
      );

    Assert.Equal(
      $"{Items.Fasteners.BoltBundles.Of(6)} iiex:bolt,"
        + "1 game:metalplate-iron,1 iiex:lever,1 iiex:link",
      Bill(BlockPuddlingTop.Definitions("iiex").Single())
    );
    Assert.Equal(
      $"{Items.Fasteners.BoltBundles.Of(8)} iiex:bolt",
      Bill(BlockPuddlingPull.Definitions("iiex").Single())
    );
  }

  // Fails when the bit, the lengths or the drop are left out of the saved tree.
  [Fact]
  public void The_top_keeps_its_bit_and_chain_over_a_reload() {
    TestWorld world = Stand();
    (BlockEntityPuddlingTop top, _) = Chimney(world, 11, "n", chain: 6);
    top.Toggle();

    var tree = new TreeAttribute();
    top.ToTreeAttributes(tree);
    var loaded = new BlockEntityPuddlingTop {
      Pos = top.Pos.Copy(),
      Block = top.Block,
    };
    loaded.FromTreeAttributes(tree, world.World);

    Assert.True(loaded.IsOpen);
    Assert.Equal(6, loaded.Chain);
    Assert.Equal(11, loaded.ChainDrop);
  }

  // Fails when the pull reads the top at a fixed height, or only facing north.
  [Theory]
  [InlineData(9, "n")]
  [InlineData(11, "e")]
  [InlineData(16, "s")]
  [InlineData(16, "w")]
  public void The_ring_throws_the_top_its_chain_hangs_from(
    int height,
    string side
  ) {
    TestWorld world = Stand();
    (BlockEntityPuddlingTop top, _) = Chimney(world, height, side);

    Click(world);
    Assert.True(top.IsOpen);
    Click(world);
    Assert.False(top.IsOpen);
  }

  // Fails when the chain, the pull's bolts, the top's side or the hung drop are left unchecked.
  [Theory]
  [InlineData(0, true, "n", 9)]
  [InlineData(5, false, "n", 9)]
  [InlineData(5, true, "e", 9)]
  [InlineData(5, true, "n", 10)]
  public void Nothing_is_thrown_without_a_chain_to_a_bolted_pull(
    int chain,
    bool bolted,
    string topSide,
    int drop
  ) {
    TestWorld world = Stand();
    (BlockEntityPuddlingTop top, _) = Chimney(
      world,
      9,
      "n",
      chain: 0,
      bolted: bolted,
      topSide: topSide
    );
    top.Hang(chain, drop);

    Click(world);

    Assert.False(top.IsOpen);
  }

  // Fails when a throw of the top does not pose the pull in the same tick, or when only the pull's own
  // Initialize poses it: whichever of the two loads last must.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_rings_clip_follows_the_top_however_the_two_load(
    bool pullFirst
  ) {
    TestWorld world = Stand();
    world.ClientTesselates = true;
    (BlockEntityPuddlingTop top, BlockEntityPuddlingPull pull) = Chimney(
      world,
      9,
      "n"
    );
    top.Toggle();
    // A client looks the top up through the filler in the lever's eye.
    ClientTwin.Stand(world, world.Accessor.GetBlockEntity(top.EyeCell)!);
    ClientTwin one = ClientTwin.Stand(world, pullFirst ? pull : top)[0];
    ClientTwin two = ClientTwin.Stand(world, pullFirst ? top : pull)[0];
    ClientTwin ring = pullFirst ? one : two;
    ClientTwin damper = pullFirst ? two : one;
    var motion = ring.Twin.GetBehavior<BEBehaviorMotion>()!;
    Assert.NotNull(motion.Played("open"));

    top.Toggle();
    Assert.True(damper.Sync());

    Assert.NotNull(motion.Played("closed"));
  }

  // Fails when a chain hung or taken off leaves a client's ring where it stood.
  [Fact]
  public void The_ring_follows_the_chain_as_it_is_hung_and_taken_off() {
    TestWorld world = Stand();
    world.ClientTesselates = true;
    (BlockEntityPuddlingTop top, BlockEntityPuddlingPull pull) = Chimney(
      world,
      9,
      "n",
      chain: 0
    );
    top.Toggle();
    ClientTwin.Stand(world, world.Accessor.GetBlockEntity(top.EyeCell)!);
    var motion = ClientTwin
      .Stand(world, pull)[0]
      .Twin.GetBehavior<BEBehaviorMotion>()!;
    ClientTwin damper = ClientTwin.Stand(world, top)[0];
    Assert.NotNull(motion.Played("closed"));

    top.Hang(5, 9);
    Assert.True(damper.Sync());
    Assert.NotNull(motion.Played("open"));

    top.Hang(0, 9);
    Assert.True(damper.Sync());
    Assert.NotNull(motion.Played("closed"));
  }

  // Fails when the ring's help is shown with no chain hung, or an unbolted pull loses its stage's help.
  [Fact]
  public void The_pulls_help_names_the_ring_only_on_a_chain() {
    TestWorld world = Stand();
    (BlockEntityPuddlingTop top, BlockEntityPuddlingPull pull) = Chimney(
      world,
      9,
      "n",
      chain: 0,
      bolted: false
    );
    string[] Help() =>
      [
        .. world
          .Accessor.GetBlock(At)
          .GetPlacedBlockInteractionHelp(
            world.World,
            new BlockSelection
            {
              Position = At.Copy(),
              Face = BlockFacing.SOUTH,
              SelectionBoxId = BlockPuddlingPull.PullControl,
            },
            world.Player().Player
          )
          .Select(h => h.ActionLangCode),
      ];
    Assert.NotEmpty(Help());
    Assert.DoesNotContain(IiexLang.ChimneycapHelpToggle, Help());

    HeldClickTests.Complete(pull);
    Assert.Empty(Help());

    top.Hang(5, 9);
    Assert.Equal(
      [IiexLang.ChimneycapHelpToggle, "iiex:blockhelp-puddling-chainoff"],
      Help()
    );
  }

  // Fails when the furnace counts a pull facing another way, or one with no chain, in its pull's cell.
  [Fact]
  public void The_furnaces_pull_cell_takes_a_pull_facing_as_the_hearth() {
    ExBlockDef def = BlockPuddlingHearth.Definitions("iiex").Single();
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = FurnaceLayoutRig.Stand(
      furnace,
      def,
      new BlockPos(0, 16, 0),
      "iiex:furnace-puddlinghearth",
      "north",
      complete: false
    );
    var owner = (IMultiblockLayoutOwner)furnace;
    BlockPos cell = rig.Cell(3, 1, 1);
    Block Pull(string side) =>
      TestBlocks.Configure(
        new BlockPuddlingPull(),
        $"iiex:furnace-puddlingpull-{side}",
        951,
        ("type", "puddlingpull"),
        ("side", side)
      );

    rig.World.Place(cell, Pull("n"));
    Assert.Equal(
      Lang.Get("iiex:puddling-nochain"),
      owner.UnfinishedReason(cell)
    );
    rig.World.Place(cell, Pull("e"));
    Assert.Equal(
      Lang.Get("iiex:puddling-nopull"),
      owner.UnfinishedReason(cell)
    );
    Assert.Null(owner.UnfinishedReason(rig.Cell(3, 2, 1)));
  }
}

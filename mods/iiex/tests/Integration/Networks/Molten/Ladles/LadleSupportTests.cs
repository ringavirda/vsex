using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The ladle's input supports: placed only through a ladle cell of an input side, seven refusals, the
/// launder that fills the bath, and the removal in both directions, on blocks stood up from the shipped definitions.</summary>
[Collection("RccSettings")]
public class LadleSupportTests {
  internal const string Iron = "game:ingot-iron";
  internal static readonly BlockPos LadlePos = new(64, 64, 64);

  internal static void Define(TestWorld world, ExBlockDef def) {
    foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
      world.DefineBlock(def, variant);
  }

  internal static BlockPos Column(BlockFacing side, int level = 0) =>
    LadlePos.AddCopy(side, 2).Up(1 - level);

  internal static TestWorld Stand(params BlockFacing[] bare) {
    TestWorld world = StandUnfinished(bare);
    LadleBuild.Finish(world.GetBlockEntity(LadlePos)!);
    return world;
  }

  private static TestWorld StandUnfinished(params BlockFacing[] bare) {
    var world = new TestWorld();
    StandUnfinishedIn(world, LadlePos, BlockFacing.EAST, bare);
    return world;
  }

  /// <summary>Registers the ladle and its supports in <paramref name="world"/> and stands a finished ladle at
  /// <paramref name="at"/>, its lever toward <paramref name="lever"/> or east.</summary>
  internal static void StandInto(
    TestWorld world,
    BlockPos at,
    BlockFacing? lever = null
  ) {
    StandUnfinishedIn(world, at, lever ?? BlockFacing.EAST);
    LadleBuild.Finish(world.GetBlockEntity(at)!);
  }

  private static void StandUnfinishedIn(
    TestWorld world,
    BlockPos at,
    BlockFacing lever,
    params BlockFacing[] bare
  ) {
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    world.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    IndustryModule.RegisterNetworkTypes(world.Networks);
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem("game:ingot-copper", 1084f);
    world.RegisterItem("game:metalbit-iron", 1500f);
    foreach (
      (string code, _) in LadleBills.Concat(SupportBills).SelectMany(b => b)
    )
      world.RegisterItem(code);
    Define(
      world,
      ExDefinitions
        .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
        .Single()
    );
    Define(world, BlockLadle.Definitions("iiex").Single());
    Define(world, BlockLadleSupport.Definitions("iiex").Single());
    Define(world, BlockMoltenCanalStart.Definitions("iiex").First());

    world
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(true);

    Block ground = SandBedPit.Solid(world, "test:ground", 500);
    foreach (
      BlockFacing side in new[]
      {
        BlockFacing.WEST,
        BlockFacing.NORTH,
        BlockFacing.SOUTH,
        BlockFacing.EAST,
      }
    )
      if (!bare.Contains(side))
        world.Place(at.AddCopy(side, 2).Down(2), ground);

    Assert.True(
      TryPlace(world, "iiex:molten-ladle-n", at, out string failure, lever),
      failure
    );
  }

  /// <summary>Places <paramref name="code"/> with its principal at <paramref name="pos"/>; a ladle is aimed at the
  /// cell below, since it stands one cell above the cell it is placed in, and placed from <paramref name="lever"/>'s
  /// side, or the east, so that its lever looks at the player.</summary>
  private static bool TryPlace(
    TestWorld world,
    string code,
    BlockPos pos,
    out string failure,
    BlockFacing? lever = null
  ) {
    Block held = world.World.GetBlock(new AssetLocation(code));
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    if (held is BlockLadle)
      player.Entity.Pos.SetPos(
        pos.X + 0.5 + 4 * (lever ?? BlockFacing.EAST).Normali.X,
        pos.Y,
        pos.Z + 0.5 + 4 * (lever ?? BlockFacing.EAST).Normali.Z
      );
    else
      player.Entity.Pos.SetPos(pos.X + 0.5, pos.Y, pos.Z + 4.5);
    failure = "";
    return held.TryPlaceBlock(
      world.World,
      player.Player,
      new ItemStack(held),
      new BlockSelection {
        Position = held is BlockLadle ? pos.DownCopy() : pos.Copy(),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      ref failure
    );
  }

  /// <summary>Right-clicks <paramref name="clicked"/> on <paramref name="face"/> holding a support, the way the
  /// client's selection offers the cell beside it.</summary>
  private static bool TryAttach(
    TestWorld world,
    BlockPos clicked,
    BlockFacing face,
    out string failure,
    Vec3d? hit = null
  ) {
    Block held = world.World.GetBlock(
      new AssetLocation("iiex:molten-ladlesupport-n")
    );
    failure = "";
    return held.TryPlaceBlock(
      world.World,
      world.Player().Player,
      new ItemStack(held),
      new BlockSelection {
        Position = clicked.AddCopy(face),
        Face = face,
        DidOffset = true,
        HitPosition = hit ?? new Vec3d(0.5, 0.5, 0.5),
      },
      ref failure
    );
  }

  internal static BlockEntityLadle Ladle(TestWorld world) =>
    (BlockEntityLadle)world.GetBlockEntity(LadlePos)!;

  internal static BlockEntityLadleSupport Support(
    TestWorld world,
    BlockFacing side
  ) => (BlockEntityLadleSupport)world.GetBlockEntity(Column(side))!;

  private static BlockPos West => LadlePos.WestCopy();

  private static void AttachUnfinished(TestWorld world, BlockFacing side) =>
    Assert.True(
      TryAttach(world, LadlePos.AddCopy(side), side, out string failure),
      failure
    );

  internal static void Attach(TestWorld world, BlockFacing side) {
    AttachUnfinished(world, side);
    LadleBuild.Finish(world.GetBlockEntity(Column(side))!);
  }

  /// <summary>Attaches a finished support on <paramref name="side"/> of the ladle at <paramref name="at"/>.</summary>
  internal static void AttachTo(TestWorld world, BlockPos at, BlockFacing side) {
    Assert.True(
      TryAttach(world, at.AddCopy(side), side, out string failure),
      failure
    );
    LadleBuild.Finish(world.GetBlockEntity(at.AddCopy(side, 2).Up())!);
  }

  #region Placement

  // Fails when the ladle does not place the column two out facing it, or does not record the side.
  [Fact]
  public void A_click_on_the_west_cell_places_a_support_looking_east_and_records_the_side() {
    TestWorld world = Stand();

    Attach(world, BlockFacing.WEST);

    Assert.Equal(
      "iiex:molten-ladlesupport-e",
      world.GetBlock(Column(BlockFacing.WEST)).Code.ToString()
    );
    Assert.Equal(
      Column(BlockFacing.WEST),
      (
        world.GetBlockEntity(Column(BlockFacing.WEST, 1))
        as BlockEntityStructureFiller
      )?.Principal
    );
    Assert.Equal(
      Column(BlockFacing.WEST),
      (
        world.GetBlockEntity(Column(BlockFacing.WEST, 2))
        as BlockEntityStructureFiller
      )?.Principal
    );
    Assert.Equal([BlockFacing.WEST], Ladle(world).SupportSides);
  }

  // Fails when the north and south sides are not turned to look at the ladle.
  [Theory]
  [InlineData("north", "s")]
  [InlineData("south", "n")]
  public void A_support_on_the_north_or_south_side_looks_at_the_ladle(
    string side,
    string looks
  ) {
    TestWorld world = Stand();
    BlockFacing face = BlockFacing.FromCode(side)!;

    Attach(world, face);

    Assert.Equal(
      $"iiex:molten-ladlesupport-{looks}",
      world.GetBlock(Column(face)).Code.ToString()
    );
  }

  // Fails when a corner cell takes the side from anything but the face clicked: the north-west cell clicked on its north face is the north side.
  [Fact]
  public void A_corner_cell_names_the_side_of_the_face_clicked() {
    TestWorld world = Stand();
    BlockPos corner = LadlePos.AddCopy(-1, 0, -1);

    Assert.True(
      TryAttach(world, corner, BlockFacing.NORTH, out string failure),
      failure
    );

    Assert.Equal([BlockFacing.NORTH], Ladle(world).SupportSides);
  }

  // A corner cell clicked on its north face, where a block stands across that face.
  private static (TestPlayer Player, BlockSelection Sent) SentIntoBlock(
    TestWorld world
  ) {
    BlockPos across = LadlePos.AddCopy(-1, 0, -2);
    world.Place(across, SandBedPit.Solid(world, "test:across", 501));
    TestPlayer player = world.Player();
    player.Hold(
      new ItemStack(
        world.World.GetBlock(new AssetLocation("iiex:molten-ladlesupport-n"))
      )
    );
    return (
      player,
      new BlockSelection {
        Position = across,
        Face = BlockFacing.NORTH,
        DidOffset = true,
        HitPosition = new Vec3d(0.5, 0.5, 0),
      }
    );
  }

  // Fails when the server refuses a support for the block across the clicked face (mutant:
  // ignoreServerReplaceableTest dropped from the support).
  [Fact]
  public void The_server_attaches_a_support_with_a_block_across_the_clicked_face() {
    TestWorld world = Stand();
    var (player, sent) = SentIntoBlock(world);
    Block across = world.GetBlock(sent.Position);

    Assert.Null(ServerPlacing.Refusal(world, player, sent));

    Assert.IsType<BlockLadleSupport>(world.GetBlock(Column(BlockFacing.NORTH)));
    Assert.Equal(across, world.GetBlock(sent.Position));
  }

  // Fails when a taken or claimed column is built in, or a cell is not given back (mutants: RefusalFor answers
  // null, GiveBack dropped from TryAttachSupport, or the principal alone given back).
  [Theory]
  [InlineData(0, false)]
  [InlineData(1, false)]
  [InlineData(2, false)]
  [InlineData(0, true)]
  [InlineData(1, true)]
  [InlineData(2, true)]
  public void The_server_gives_back_the_column_of_a_refused_support(
    int level,
    bool claimed
  ) {
    TestWorld world = Stand();
    var (player, sent) = SentIntoBlock(world);
    BlockPos cell = Column(BlockFacing.NORTH, level);
    if (claimed)
      world
        .World.Claims.TryAccess(
          Arg.Any<IPlayer>(),
          Arg.Is<BlockPos>(p => p.Equals(cell)),
          Arg.Any<EnumBlockAccessFlags>()
        )
        .Returns(false);
    else
      world.Place(cell, world.GetBlock(sent.Position));
    world.Accessor.ClearReceivedCalls();

    Assert.Equal(
      claimed ? BlockLadleSupport.Claimed : BlockLadleSupport.ColumnTaken,
      ServerPlacing.Refusal(world, player, sent)
    );

    Assert.Empty(Ladle(world).SupportSides);
    for (int i = 0; i < 3; i++)
      world.Accessor.Received().MarkBlockDirty(Column(BlockFacing.NORTH, i));
  }

  // Fails when a corner cell clicked on its top face ignores the hit point: the side nearer the hit is taken.
  [Fact]
  public void A_corner_cell_clicked_on_top_names_the_side_nearer_the_hit() {
    TestWorld world = Stand();
    BlockPos corner = LadlePos.AddCopy(-1, 1, -1);

    Assert.True(
      TryAttach(
        world,
        corner,
        BlockFacing.UP,
        out string failure,
        new Vec3d(0.6, 1, 0.1)
      ),
      failure
    );
    Assert.Equal([BlockFacing.NORTH], Ladle(world).SupportSides);
  }

  // Fails when a support is placed by a click on the ground, on any block that is not a ladle cell.
  [Fact]
  public void A_support_placed_by_hand_with_no_ladle_is_refused() {
    TestWorld world = Stand();
    var far = new BlockPos(80, 64, 80);

    bool placed = TryPlace(
      world,
      "iiex:molten-ladlesupport-n",
      far,
      out string failure
    );

    Assert.False(placed);
    Assert.Equal(BlockLadleSupport.NeedLadle, failure);
    Assert.Equal(0, world.GetBlock(far).Id);
  }

  // Fails when the support is taken for a turned machine: the plain click turns it and is not passed on.
  [Fact]
  public void A_plain_click_with_a_support_in_hand_is_left_to_the_placement() {
    TestWorld world = Stand();
    Block held = world.World.GetBlock(
      new AssetLocation("iiex:molten-ladlesupport-n")
    );
    TestPlayer player = world.Player();
    player.Hold(new ItemStack(held));
    player.Player.CurrentBlockSelection.Returns(
      new BlockSelection {
        Position = LadlePos.AddCopy(8, -2, 8),
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      }
    );
    var control = new MegablockStandControl(
      Substitute.For<IClientNetworkChannel>()
    );
    EnumHandling handled = EnumHandling.PassThrough;

    control.OnAction(
      world.World,
      player.Player,
      EnumEntityAction.InWorldRightMouseDown,
      true,
      ref handled
    );

    Assert.Equal(EnumHandling.PassThrough, handled);
    CollectibleBehaviorMegablockPreview.Attach(held, world.ClientApi);
    EnumHandling help = EnumHandling.PassThrough;
    Assert.DoesNotContain(
      held.GetCollectibleBehavior<CollectibleBehaviorMegablockPreview>(false)
        .GetHeldInteractionHelp(player.ActiveSlot, ref help),
      line => line.ActionLangCode.StartsWith("exlib:blockhelp-megablock-")
    );
  }

  // Fails when a click on the ladle's axis column, which lies on no side, places a support.
  [Fact]
  public void A_click_on_the_axis_column_names_no_side() {
    TestWorld world = Stand();

    bool placed = TryAttach(
      world,
      LadlePos.UpCopy(),
      BlockFacing.UP,
      out string failure
    );

    Assert.False(placed);
    Assert.Equal(BlockLadleSupport.NeedLadle, failure);
    Assert.Empty(Ladle(world).SupportSides);
  }

  #endregion

  #region Refusals

  // Fails when the lever's side takes a support: the lever stands east in the north frame.
  [Fact]
  public void The_lever_side_is_refused() {
    TestWorld world = Stand();

    bool placed = TryAttach(
      world,
      LadlePos.EastCopy(),
      BlockFacing.EAST,
      out string failure
    );

    Assert.False(placed);
    Assert.Equal(BlockLadleSupport.LeverSide, failure);
  }

  // Fails when a side already recorded as carrying a support takes a second; the column is empty, so only this refusal rejects.
  [Fact]
  public void A_side_with_a_support_is_refused() {
    TestWorld world = Stand();
    Ladle(world).RecordSupport(BlockFacing.WEST);

    bool placed = TryAttach(world, West, BlockFacing.WEST, out string failure);

    Assert.False(placed);
    Assert.Equal(BlockLadleSupport.SideTaken, failure);
  }

  // Fails when the side the outlet canal leaves by takes a support: the start under the nozzle has its open end west.
  [Fact]
  public void The_side_the_outlet_canal_leaves_by_is_refused() {
    TestWorld world = Stand();
    BlockPos outlet = LadlePos.DownCopy();
    Block start = world
      .World.Blocks.OfType<BlockMoltenCanalStart>()
      .First(b =>
        b.Code.Path.Contains("-red-")
        && b.HasConnectorAt(world.Accessor, outlet, BlockFacing.WEST)
      );
    world.Place(outlet, start);

    bool placed = TryAttach(world, West, BlockFacing.WEST, out string failure);

    Assert.False(placed);
    Assert.Equal(BlockLadleSupport.OutletSide, failure);
  }

  // Fails when a canal start turned away from the side still refuses it: only the side its open end faces is the outlet's.
  [Fact]
  public void A_canal_start_leaving_by_another_side_leaves_this_one_free() {
    TestWorld world = Stand();
    BlockPos outlet = LadlePos.DownCopy();
    Block start = world
      .World.Blocks.OfType<BlockMoltenCanalStart>()
      .First(b =>
        b.Code.Path.Contains("-red-")
        && !b.HasConnectorAt(world.Accessor, outlet, BlockFacing.WEST)
      );
    world.Place(outlet, start);

    Attach(world, BlockFacing.WEST);
  }

  // Fails when a canal start set under the ladle may open toward a side that holds a support: the click on its east face asks for the west end.
  [Fact]
  public void A_canal_start_under_the_ladle_does_not_open_toward_a_supported_side() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);

    BlockMoltenCanalStart placed = PlaceStartBelow(world, BlockFacing.EAST);

    Assert.False(
      placed.HasConnectorAt(
        world.Accessor,
        LadlePos.DownCopy(),
        BlockFacing.WEST
      )
    );
  }

  // Fails when the refusal holds on every side: with no support the start is offered toward all four.
  [Fact]
  public void A_canal_start_under_a_ladle_with_no_support_is_offered_every_way() {
    TestWorld world = Stand();
    BlockMoltenCanalStart start = world
      .World.Blocks.OfType<BlockMoltenCanalStart>()
      .First(b => b.Code.Path.Contains("-red-"));

    Assert.Equal(
      4,
      HandAssemblyCandidates
        .Of(world.World, Looker(world), start, UnderTheNozzle())
        .Count
    );
  }

  // Fails when the start opens toward a supported side with only the east, the lever's side, free.
  [Fact]
  public void A_canal_start_opens_toward_the_only_side_without_a_support() {
    TestWorld world = Stand();
    foreach (
      BlockFacing side in new[]
      {
        BlockFacing.WEST,
        BlockFacing.NORTH,
        BlockFacing.SOUTH,
      }
    )
      Attach(world, side);

    Block start = world
      .World.Blocks.OfType<BlockMoltenCanalStart>()
      .First(b => b.Code.Path.Contains("-red-"));
    string failure = "";
    bool placed = start.TryPlaceBlock(
      world.World,
      Looker(world),
      new ItemStack(start),
      new BlockSelection {
        Position = LadlePos.DownCopy(),
        Face = BlockFacing.EAST,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      },
      ref failure
    );

    Assert.True(placed);
    Assert.True(
      (
        (BlockMoltenCanalStart)world.GetBlock(LadlePos.DownCopy())
      ).HasConnectorAt(world.Accessor, LadlePos.DownCopy(), BlockFacing.EAST)
    );
  }

  internal static IPlayer Looker(TestWorld world) {
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(LadlePos.X + 0.5, LadlePos.Y, LadlePos.Z + 4.5);
    player.GameMode = EnumGameMode.Creative;
    return player.Player;
  }

  internal static BlockMoltenCanalStart PlaceStartBelow(
    TestWorld world,
    BlockFacing face
  ) {
    Block start = world
      .World.Blocks.OfType<BlockMoltenCanalStart>()
      .First(b => b.Code.Path.Contains("-red-"));
    string failure = "";
    Assert.True(
      start.TryPlaceBlock(
        world.World,
        Looker(world),
        new ItemStack(start),
        new BlockSelection {
          Position = LadlePos.DownCopy(),
          Face = face,
          HitPosition = new Vec3d(0.5, 0.5, 0.5),
        },
        ref failure
      ),
      failure
    );
    return (BlockMoltenCanalStart)world.GetBlock(LadlePos.DownCopy());
  }

  // Fails when a block anywhere in the column, at any of its three levels, is passed over.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void A_column_with_a_block_in_it_is_refused(int level) {
    TestWorld world = Stand();
    world.Place(
      Column(BlockFacing.WEST, level),
      SandBedPit.Solid(world, "test:stone", 501)
    );

    bool placed = TryAttach(world, West, BlockFacing.WEST, out string failure);

    Assert.False(placed);
    Assert.Equal(BlockLadleSupport.ColumnTaken, failure);
  }

  // Fails when a column with nothing solid under it takes a support.
  [Fact]
  public void A_column_with_nothing_solid_under_it_is_refused() {
    TestWorld world = Stand(BlockFacing.WEST);

    bool placed = TryAttach(world, West, BlockFacing.WEST, out string failure);

    Assert.False(placed);
    Assert.Equal(BlockLadleSupport.NoGround, failure);
  }

  private static BlockSelection UnderTheNozzle() =>
    new() {
      Position = LadlePos.DownCopy(),
      Face = BlockFacing.EAST,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };

  // Fails when Allows of the start returns true: the outlet is offered toward the supported side.
  [Theory]
  [InlineData("west")]
  [InlineData("north")]
  [InlineData("south")]
  public void A_start_is_not_offered_toward_a_supported_side(string supported) {
    BlockFacing side = BlockFacing.FromCode(supported)!;
    TestWorld world = Stand();
    Attach(world, side);
    BlockMoltenCanalStart start = world
      .World.Blocks.OfType<BlockMoltenCanalStart>()
      .First(b => b.Code.Path.Contains("-red-"));

    string[] offered =
    [
      .. HandAssemblyCandidates
        .Of(world.World, Looker(world), start, UnderTheNozzle())
        .Select(c => c.Token),
    ];

    Assert.Equal(
      new[] { "e", "n", "s", "w" }.Where(t => t[0] != side.Code[0]),
      offered.Order()
    );
    Assert.Equal(
      BlockMoltenCanalStart.SupportSide,
      HandAssemblyCandidates.PartRefusal(
        start,
        world.World,
        LadlePos.DownCopy(),
        world
          .World.Blocks.OfType<BlockMoltenCanalStart>()
          .First(b => b.Code.Path.Contains("-red-") && b.HasConnectorAt(side))
      )
    );
  }

  // Fails when a support of the ladle turns the start that stands under it, or its removal does.
  [Fact]
  public void A_support_leaves_the_laid_start_as_it_stands() {
    TestWorld world = Stand();
    string laid = PlaceStartBelow(world, BlockFacing.SOUTH).Code.Path;
    BlockFacing free = BlockFacing.HORIZONTALS.First(f =>
      f != BlockFacing.EAST
      && !(
        (BlockMoltenCanalStart)world.GetBlock(LadlePos.DownCopy())
      ).HasConnectorAt(f)
    );

    Attach(world, free);
    string supported = world.GetBlock(LadlePos.DownCopy()).Code.Path;
    Ladle(world).ClearSupport(free);

    Assert.Equal(
      (laid, laid),
      (supported, world.GetBlock(LadlePos.DownCopy()).Code.Path)
    );
  }

  // Fails when a column cell an entity stands in takes a support; the column is otherwise free.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void A_column_with_an_entity_in_it_is_refused(int level) {
    TestWorld world = Stand();
    BlockPos cell = Column(BlockFacing.WEST, level);
    world
      .World.GetIntersectingEntities(
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        Arg.Any<Cuboidf[]>(),
        Arg.Any<ActionConsumable<Entity>>()
      )
      .Returns([Substitute.For<Entity>()]);

    bool placed = TryAttach(world, West, BlockFacing.WEST, out string failure);

    Assert.False(placed);
    Assert.Equal(BlockLadleSupport.EntityIntersecting, failure);
  }

  // Fails when a column cell another player has claimed takes a support; the column is otherwise free.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void A_claimed_column_is_refused(int level) {
    TestWorld world = Stand();
    BlockPos cell = Column(BlockFacing.WEST, level);
    world
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(false);

    bool placed = TryAttach(world, West, BlockFacing.WEST, out string failure);

    Assert.False(placed);
    Assert.Equal(BlockLadleSupport.Claimed, failure);
  }

  #endregion

  #region Removal

  // Fails when breaking a support leaves its side recorded on the ladle.
  [Fact]
  public void Breaking_a_support_clears_the_ladles_side() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);

    world.Accessor.BreakBlock(Column(BlockFacing.WEST), world.Player().Player);

    Assert.Empty(Ladle(world).SupportSides);
    Assert.Equal(0, world.GetBlock(Column(BlockFacing.WEST)).Id);
  }

  // Fails when breaking the ladle leaves its supports standing, or breaks them without their drops or their kits.
  [Fact]
  public void A_support_is_kept_no_longer_than_its_ladle() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Attach(world, BlockFacing.NORTH);

    world.Accessor.BreakBlock(LadlePos, world.Player().Player);

    foreach (BlockFacing side in new[] { BlockFacing.WEST, BlockFacing.NORTH }) {
      Assert.Equal(0, world.GetBlock(Column(side)).Id);
      Assert.Equal(0, world.GetBlock(Column(side, 2)).Id);
    }
    Assert.Equal(
      2,
      world.Drops.Count(d =>
        d.Collectible.Code.Path == "cast-ladlesupport-launder"
      )
    );
    Assert.Equal(2, Dropped(world, "iiex:molten-ladlesupport-n"));
    Assert.Equal(1, Dropped(world, "iiex:molten-ladle-n"));
  }

  // Fails when a Creative break of the ladle drops its supports as items.
  [Fact]
  public void A_creative_break_of_the_ladle_drops_no_supports() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    TestPlayer player = world.Player();
    player.Player.WorldData.CurrentGameMode.Returns(EnumGameMode.Creative);

    world.Accessor.BreakBlock(LadlePos, player.Player);

    Assert.Equal(0, world.GetBlock(Column(BlockFacing.WEST)).Id);
    Assert.Empty(
      world.Drops.Where(d =>
        d.Collectible.Code.Path.StartsWith("molten-ladlesupport")
      )
    );
  }

  // Fails when a refused break takes the liquid out of the launder (mutant: BlockLadleSupport removes its entity
  // ahead of the base call), or a break nothing refuses does not land it at the column's foot.
  [Fact]
  public void A_refused_break_leaves_the_liquid_in_the_launder() {
    TestWorld world = Stand();
    SpillRig.Register(world);
    Attach(world, BlockFacing.WEST);
    BlockPos at = Column(BlockFacing.WEST),
      foot = Column(BlockFacing.WEST, 2);
    BEBehaviorMoltenCell cell = Support(world, BlockFacing.WEST).Launder!;
    cell.PushMetalRaw(50, Iron, 1600f, world.World);
    Assert.False(cell.Solidified);
    Block support = world.GetBlock(at),
      filler = world.GetBlock(foot);
    BlockBehavior[] own = support.BlockBehaviors;
    CollectibleBehavior[] ownCollectible = support.CollectibleBehaviors;
    var refusal = new BreakRefusal(support);
    support.BlockBehaviors = [.. own, refusal];
    support.CollectibleBehaviors = [.. ownCollectible, refusal];

    world.Accessor.BreakBlock(at, world.Player().Player);

    Assert.Equal(1, refusal.Asked);
    Assert.Equal(50, cell.CellAmount);
    Assert.Empty(world.Drops);
    Assert.Same(support, world.GetBlock(at));
    Assert.Same(filler, world.GetBlock(foot));
    Assert.Equal([BlockFacing.WEST], Ladle(world).SupportSides);

    support.BlockBehaviors = own;
    support.CollectibleBehaviors = ownCollectible;
    world.Accessor.BreakBlock(at, world.Player().Player);

    Assert.Equal(
      50,
      world
        .GetBlockEntity(foot)
        ?.GetBehavior<BEBehaviorMoltenCell>()
        ?.CellAmount
    );
  }

  // Fails when a support that has set drops no metal: its solid launder returns metal bits.
  [Fact]
  public void A_support_with_a_set_launder_drops_its_metal() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    BEBehaviorMoltenCell cell = Support(world, BlockFacing.WEST).Launder!;
    cell.PushMetalRaw(50, Iron, 900f, world.World);
    cell.UpdateThermal(world.World);
    Assert.True(cell.Solidified);

    world.Accessor.BreakBlock(Column(BlockFacing.WEST), world.Player().Player);

    Assert.Contains(
      world.Drops,
      d => d.Collectible.Code.Path == "metalbit-iron"
    );
  }

  // Fails when a recorded side whose support is gone survives a check: the column holds no support.
  [Fact]
  public void The_check_forgets_a_side_whose_support_is_gone() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    world.Place(Column(BlockFacing.WEST), world.Air);

    Ladle(world).CheckSupports();

    Assert.Empty(Ladle(world).SupportSides);
  }

  // Fails when the check forgets a side whose support stands looking at the ladle.
  [Fact]
  public void The_check_keeps_a_side_whose_support_stands() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);

    Ladle(world).CheckSupports();

    Assert.Equal([BlockFacing.WEST], Ladle(world).SupportSides);
  }

  // Fails when the supported sides are not saved with the ladle.
  [Fact]
  public void The_ladle_saves_its_supported_sides() {
    TestWorld world = Stand();
    BlockEntityLadle ladle = Ladle(world);
    ladle.RecordSupport(BlockFacing.NORTH);
    ladle.RecordSupport(BlockFacing.WEST);
    var tree = new TreeAttribute();
    ladle.ToTreeAttributes(tree);
    var restored = new BlockEntityLadle {
      Pos = LadlePos.Copy(),
      Block = ladle.Block,
    };
    world.Attach(restored);

    restored.FromTreeAttributes(tree, world.World);

    Assert.Equal(
      [BlockFacing.NORTH, BlockFacing.WEST],
      restored.SupportSides.OrderBy(f => f.Index)
    );
  }

  #endregion

  #region Launder

  // Fails when the support's tick leaves the metal it has just taken from the canal in the launder for the ladle's next
  // tick (mutant: Tick does not call the ladle's Pull).
  [Fact]
  public void The_support_tick_hands_the_launder_to_the_ladle() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    BlockEntityMoltenCanalStart canal = CanalAt(
      world,
      Column(BlockFacing.WEST).WestCopy(),
      BlockFacing.EAST
    );
    canal.PushMetalRaw(IndustryValues.MoltenFlowRate, Iron, 1600f, world.World);

    Support(world, BlockFacing.WEST).Tick();

    Assert.Equal(IndustryValues.MoltenFlowRate, Ladle(world).Units);
    Assert.Equal(0, Support(world, BlockFacing.WEST).Launder!.CellAmount);
  }

  // Fails when the launder takes nothing from the canal end against its outer face.
  [Fact]
  public void The_launder_fills_from_the_canal_end_on_its_outer_face() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    BlockEntityMoltenCanalStart canal = CanalAt(
      world,
      Column(BlockFacing.WEST).WestCopy(),
      BlockFacing.EAST
    );
    canal.PushMetalRaw(
      IndustryValues.MoltenFlowRate + 50,
      Iron,
      1600f,
      world.World
    );

    Support(world, BlockFacing.WEST).Tick();

    Assert.Equal(IndustryValues.MoltenFlowRate, Ladle(world).Units);
    Assert.Equal(50, canal.CellAmount);
  }

  // Fails when the launder draws from its north side face: a canal there is not its connector, though it opens toward the support.
  [Fact]
  public void The_launder_ignores_a_canal_on_any_face_but_its_outer_one() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    BlockEntityMoltenCanalStart beside = CanalAt(
      world,
      Column(BlockFacing.WEST).NorthCopy(),
      BlockFacing.SOUTH
    );
    beside.PushMetalRaw(60, Iron, 1600f, world.World);

    Support(world, BlockFacing.WEST).Tick();

    Assert.Equal(0, Support(world, BlockFacing.WEST).Launder!.CellAmount);
    Assert.Equal(60, beside.CellAmount);
  }

  // Fails when the launder draws through a canal's closed wall: the canal stands on the outer face but opens away from it.
  [Fact]
  public void The_launder_leaves_a_canal_with_a_closed_wall_toward_it_alone() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    BlockPos at = Column(BlockFacing.WEST).WestCopy();
    Block start = world
      .World.Blocks.OfType<BlockMoltenCanalStart>()
      .First(b =>
        b.Code.Path.Contains("-red-")
        && !b.HasConnectorAt(world.Accessor, at, BlockFacing.EAST)
      );
    var passing = new BlockEntityMoltenCanalStart();
    world.Place(at, start, passing);
    world.Attach(passing);
    passing.PushMetalRaw(60, Iron, 1600f, world.World);

    Support(world, BlockFacing.WEST).Tick();

    Assert.Equal(0, Support(world, BlockFacing.WEST).Launder!.CellAmount);
    Assert.Equal(60, passing.CellAmount);
  }

  // Fails when the launder keeps the declared 100 units instead of the canal's capacity.
  [Fact]
  public void The_launder_holds_the_canals_capacity() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);

    Assert.Equal(
      IiexValues.CanalDefaultUnitCapacity,
      Support(world, BlockFacing.WEST).Launder!.MaxUnitCapacity
    );
  }

  // Fails when the ladle does not draw the launder's liquid metal into its bath.
  [Fact]
  public void The_ladle_draws_the_launder_into_the_bath() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Support(world, BlockFacing.WEST)
      .Launder!.PushMetalRaw(40, Iron, 1600f, world.World);

    int drawn = Ladle(world).Pull();

    Assert.Equal(40, drawn);
    Assert.Equal(40, Ladle(world).Units);
    Assert.Equal(0, Support(world, BlockFacing.WEST).Launder!.CellAmount);
  }

  // Fails when the launder's slag is refused or left waiting over the bath's iron, or the iron and slag drawn are not
  // the launder's units (mutant: Receive refuses slag while the bath holds metal).
  [Fact]
  public void The_ladle_draws_the_launders_slag_over_its_iron() {
    TestWorld world = Stand();
    string slag = MetalRegistry.MoltenItemOf("slag").ToString();
    world.RegisterItem(slag, 720f);
    Attach(world, BlockFacing.WEST);
    BEBehaviorMoltenCell launder = Support(world, BlockFacing.WEST).Launder!;
    launder.PushMetalRaw(40, Iron, 1600f, world.World);
    int iron = Ladle(world).Pull();
    launder.PushMetalRaw(30, slag, 1400f, world.World);

    Assert.Null(Support(world, BlockFacing.WEST).WaitingLine(Ladle(world)));
    int floated = Ladle(world).Pull();

    Assert.Equal(40, iron);
    Assert.Equal(30, floated);
    Assert.Equal(40, Ladle(world).Units);
    Assert.Equal(30, Ladle(world).SlagUnits);
    Assert.Equal(0, launder.CellAmount);
  }

  // Fails when the ladle draws from a launder whose metal has set.
  [Fact]
  public void The_ladle_leaves_a_set_launder_alone() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    BEBehaviorMoltenCell cell = Support(world, BlockFacing.WEST).Launder!;
    cell.PushMetalRaw(40, Iron, 900f, world.World);
    cell.UpdateThermal(world.World);

    Assert.Equal(0, Ladle(world).Pull());
    Assert.Equal(40, cell.CellAmount);
  }

  // Fails when the ladle draws from a column on a side it has no record of.
  [Fact]
  public void The_ladle_draws_only_from_a_recorded_side() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Support(world, BlockFacing.WEST)
      .Launder!.PushMetalRaw(40, Iron, 1600f, world.World);
    Ladle(world).ClearSupport(BlockFacing.WEST);

    Assert.Equal(0, Ladle(world).Pull());
  }

  // Fails when a ladle of one metal takes the launder's other metal: the launder keeps its 40 units and the bath its iron.
  [Fact]
  public void The_ladle_leaves_a_launder_of_another_metal_alone() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Ladle(world).Receive(Metal(world, Iron, 1600f), 100, 1600f);
    Support(world, BlockFacing.WEST)
      .Launder!.PushMetalRaw(40, "game:ingot-copper", 1300f, world.World);

    Assert.Equal(0, Ladle(world).Pull());
    Assert.Equal(40, Support(world, BlockFacing.WEST).Launder!.CellAmount);
    Assert.Equal(100, Ladle(world).Units);
  }

  // Fails when a full ladle still drains the launder: the launder keeps its 40 units and the bath stays at capacity.
  [Fact]
  public void A_full_ladle_leaves_the_launders_metal() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Ladle(world)
      .Receive(Metal(world, Iron, 1600f), BlockEntityLadle.Capacity, 1600f);
    Support(world, BlockFacing.WEST)
      .Launder!.PushMetalRaw(40, Iron, 1600f, world.World);

    Assert.Equal(0, Ladle(world).Pull());
    Assert.Equal(40, Support(world, BlockFacing.WEST).Launder!.CellAmount);
    Assert.Equal(BlockEntityLadle.Capacity, Ladle(world).Units);
  }

  // Fails when the ladle's one-second tick does not run the pull: the launder's 40 units reach the bath through the tick alone.
  [Fact]
  public void The_ladles_tick_draws_the_launder() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Support(world, BlockFacing.WEST)
      .Launder!.PushMetalRaw(40, Iron, 1600f, world.World);

    world.AdvanceBlockEntityTime(1000);

    Assert.Equal(40, Ladle(world).Units);
  }

  #region Chisel and crowbar

  private static ItemStack ToolItem(string code, EnumTool tool) =>
    new(
      new Item {
        Code = new AssetLocation(code),
        Tool = tool,
        StorageFlags =
          EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand,
      }
    );

  internal static TestPlayer Chiseller(TestWorld world) {
    TestPlayer player = world.Player("chiseller");
    player.GameMode = EnumGameMode.Survival;
    player.Hold(ToolItem("game:chisel-iron", EnumTool.Chisel));
    player.HoldOffHand(ToolItem("game:hammer-iron", EnumTool.Hammer));
    return player;
  }

  internal static int Bits(TestPlayer player) =>
    player
      .Hotbar.Select(slot => slot.Itemstack)
      .Where(stack =>
        stack?.Collectible.Code.ToString() == "game:metalbit-iron"
      )
      .Sum(stack => stack!.StackSize);

  private static int TooHot(TestPlayer player) =>
    player
      .ServerPlayer!.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == "SendIngameError"
        && Equals(c.GetArguments()[0], "iiex-canaltoohot")
      );

  internal static void Fill(
    TestWorld world,
    float temperature,
    int units = 100
  ) =>
    Ladle(world).Receive(Metal(world, Iron, temperature), units, temperature);

  private static void FillLaunder(TestWorld world, float temperature) {
    BEBehaviorMoltenCell cell = Support(world, BlockFacing.WEST).Launder!;
    cell.PushMetalRaw(50, Iron, temperature, world.World);
    cell.UpdateThermal(world.World);
  }

  private static readonly BlockPos[] LadleCells =
  [
    LadlePos.Copy(),
    LadlePos.AddCopy(-1, 1, -1),
    LadlePos.AddCopy(0, 1, 1),
    LadlePos.AddCopy(0, -1, -1),
  ];

  // Fails when a filler cell of the ladle does not route the chisel to the principal's bath (mutant: the chisel branch
  // of BlockLadle's filler start dropped).
  [Fact]
  public void A_hardened_bath_chisels_out_at_any_cell_but_the_lever() {
    foreach (BlockPos cell in LadleCells) {
      TestWorld world = Stand();
      Fill(world, 300f);
      TestPlayer player = Chiseller(world);

      Assert.True(player.Interact(cell), cell.ToString());

      Assert.Equal(0, Ladle(world).Units);
      Assert.Equal(20, Bits(player));
    }
  }

  // Fails when the lever cell chisels the bath out instead of moving the stopper (mutant: the lever test dropped from the
  // filler start's first condition).
  [Fact]
  public void The_chisel_on_the_lever_moves_the_stopper_and_keeps_the_bath() {
    TestWorld world = Stand();
    Fill(world, 300f);
    TestPlayer player = Chiseller(world);

    player.UseControl(LadlePos.EastCopy(), "stopper");

    Assert.True(Ladle(world).StopperOpen);
    Assert.Equal(100, Ladle(world).Units);
    Assert.Empty(world.Spawns);
  }

  // Fails when the chisel reads set where it reads hardened (mutant: CanChiselOut returns IsSet), or the bar reads
  // hardened where it reads set.
  [Fact]
  public void A_set_but_hot_bath_refuses_the_chisel_with_a_reason_and_the_bar_takes_it() {
    TestWorld world = Stand();
    Fill(world, 1000f);
    TestPlayer player = Chiseller(world);
    BlockPos cell = LadlePos.AddCopy(-1, 1, -1);

    player.Interact(cell);

    Assert.Equal(1, TooHot(player));
    Assert.Equal(100, Ladle(world).Units);
    Assert.Empty(world.Spawns);

    ItemStack crowbar = CrowbarTool.In(world);
    Assert.True(player.Interact(cell, crowbar, seconds: 1f));

    Assert.Equal(0, Ladle(world).Units);
    Assert.Equal(20, Assert.Single(world.Spawns).Item1.StackSize);
    Assert.Equal(CrowbarTool.Durability - 1, CrowbarTool.Remaining(crowbar));
  }

  // Fails when a crowbar held on the lever breaks the bath out after moving the stopper (mutant: the lever test dropped
  // from the filler step).
  [Fact]
  public void The_bar_on_the_lever_moves_the_stopper_and_keeps_the_bath() {
    TestWorld world = Stand();
    Fill(world, 1000f);
    TestPlayer player = world.Player("breaker");
    player.GameMode = EnumGameMode.Survival;

    player.UseControl(
      LadlePos.EastCopy(),
      "stopper",
      CrowbarTool.In(world),
      seconds: 1f
    );

    Assert.True(Ladle(world).StopperOpen);
    Assert.Equal(100, Ladle(world).Units);
    Assert.Empty(world.Spawns);
  }

  // Fails when a liquid bath is broken out or refused silently (mutant: the liquid refusal of BlockLadle's tool start
  // dropped).
  [Fact]
  public void A_liquid_bath_refuses_the_bar_and_the_chisel() {
    TestWorld world = Stand();
    Fill(world, 1600f);
    TestPlayer player = Chiseller(world);
    BlockPos cell = LadlePos.AddCopy(-1, 1, -1);

    player.Interact(cell);
    Assert.Equal(0, TooHot(player));

    ItemStack crowbar = CrowbarTool.In(world);
    player.Interact(cell, crowbar, seconds: 1f);

    Assert.Equal(1, CrowbarTool.Refusals(player));
    Assert.Equal(100, Ladle(world).Units);
    Assert.Empty(world.Spawns);
    Assert.Equal(CrowbarTool.Durability, CrowbarTool.Remaining(crowbar));
  }

  private static ItemStack? HeldFor(TestWorld world, string held) =>
    held switch {
      "chisel" => ToolItem("game:chisel-iron", EnumTool.Chisel),
      "crowbar" => CrowbarTool.In(world),
      "charcoal" => new ItemStack(world.RegisterItem("game:charcoal"), 3),
      "coke" => new ItemStack(world.RegisterItem("game:coke"), 3),
      _ => null,
    };

  // Fails when a verb answers the wrong state of the bath, a click with no use is taken (the cover rule takes
  // an empty hand) or a covered bath takes a second fuel (TryCover without its Cover test).
  [Theory]
  [InlineData(1600f, "hand", false, false, "no 100 - 0")]
  [InlineData(1600f, "hand", true, false, "no 100 - 0")]
  [InlineData(1600f, "hand", false, true, "no 100 - 0")]
  [InlineData(1600f, "chisel", false, false, "no 100 - 0")]
  [InlineData(1600f, "crowbar", false, false, "yes 100 - 1")]
  [InlineData(1600f, "crowbar", true, true, "yes 100 - 1")]
  [InlineData(1600f, "charcoal", false, false, "yes 100 charcoal 0")]
  [InlineData(1600f, "charcoal", true, false, "yes 100 charcoal 0")]
  [InlineData(300f, "chisel", true, false, "yes 0 - 0")]
  [InlineData(1000f, "crowbar", false, false, "yes 100 - 0")]
  [InlineData(0f, "crowbar", false, false, "no 0 - 0")]
  [InlineData(0f, "chisel", false, false, "no 0 - 0")]
  [InlineData(1600f, "hand", false, false, "no 100 coke 0", true)]
  [InlineData(1600f, "charcoal", false, false, "no 100 coke 0", true)]
  [InlineData(1600f, "coke", false, false, "no 100 coke 0", true)]
  [InlineData(1600f, "chisel", false, false, "no 100 coke 0", true)]
  [InlineData(1600f, "crowbar", false, false, "yes 100 coke 1", true)]
  [InlineData(300f, "chisel", false, false, "yes 0 - 0", true)]
  [InlineData(1000f, "crowbar", false, false, "yes 100 coke 0", true)]
  public void A_click_on_the_built_ladle_answers_by_what_it_holds(
    float temperature,
    string held,
    bool shift,
    bool ctrl,
    string expected,
    bool covered = false
  ) {
    TestWorld world = Stand();
    if (temperature > 0f)
      Fill(world, temperature);
    if (covered) {
      TestPlayer coverer = world.Player("coverer");
      coverer.GameMode = EnumGameMode.Survival;
      coverer.Hold(HeldFor(world, "coke")!);
      Assert.True(Ladle(world).TryCover(coverer.Player));
    }
    TestPlayer player = world.Player("worker");
    player.GameMode = EnumGameMode.Survival;
    player.HoldOffHand(ToolItem("game:hammer-iron", EnumTool.Hammer));

    bool taken = player.Interact(
      LadlePos.AddCopy(-1, 1, -1),
      HeldFor(world, held),
      sneak: shift,
      ctrl: ctrl
    );

    Assert.Equal(
      expected,
      $"{(taken ? "yes" : "no")} {Ladle(world).Units} {Ladle(world).Cover?.ToString().ToLowerInvariant() ?? "-"} "
        + CrowbarTool.Refusals(player)
    );
  }

  // Fails when the stopper gives way to the crowbar, or to Shift with a liquid container in hand (mutant: the
  // crowbar rule takes the click on the stopper).
  [Theory]
  [InlineData("crowbar", false)]
  [InlineData("bucket", true)]
  public void The_stopper_moves_whatever_is_held(string held, bool shift) {
    TestWorld world = Stand();
    Fill(world, 1600f);
    TestPlayer player = world.Player("worker");
    ItemStack stack =
      held == "crowbar"
        ? CrowbarTool.In(world)
        : new ItemStack(
          TestBlocks.Configure(
            new BlockLiquidContainerTopOpened(),
            "game:woodbucket",
            900
          )
        );

    Assert.True(
      player.UseControl(
        LadlePos.EastCopy(),
        "stopper",
        stack,
        sneak: shift,
        seconds: 1f
      )
    );

    Assert.True(Ladle(world).StopperOpen);
    Assert.Equal(100, Ladle(world).Units);
    Assert.Equal(0, CrowbarTool.Refusals(player));
  }

  // Fails when the unfinished ladle's construction takes a held support's click (mutant: the ladle's
  // LeavesToPlacement dropped).
  [Fact]
  public void A_held_support_is_left_to_placement_on_an_unfinished_ladle() {
    TestWorld world = StandUnfinished();
    Block held = world.World.GetBlock(
      new AssetLocation("iiex:molten-ladlesupport-n")
    );
    TestPlayer player = world.Player("worker");

    bool taken = player.Interact(
      LadlePos.WestCopy(),
      new ItemStack(held),
      face: BlockFacing.WEST
    );

    Assert.False(taken);
    Assert.Equal(0, LadleBuild.Stage(world.GetBlockEntity(LadlePos)!));
    Assert.True(
      TryAttach(
        world,
        LadlePos.WestCopy(),
        BlockFacing.WEST,
        out string failure
      ),
      failure
    );
  }

  // Fails when the ladle's pipeline ignores the padlock (mutant: IgnoresLock on the ladle's pipeline).
  [Fact]
  public void A_padlock_keeps_a_strangers_click_off_the_built_ladle() {
    TestWorld world = Stand();
    Fill(world, 1600f);
    world.StartModSystem<ModSystemBlockReinforcement>();
    Block block = world.GetBlock(LadlePos);
    block.BlockBehaviors =
    [
      .. block.BlockBehaviors,
      new BlockBehaviorLockable(block),
    ];
    block.CollectibleBehaviors = [.. block.BlockBehaviors];
    BlockLockTests.Padlock(world, LadlePos);
    TestPlayer stranger = BlockLockTests.Player(world, "stranger");

    stranger.Interact(LadlePos.AddCopy(-1, 1, -1), HeldFor(world, "charcoal"));

    Assert.Null(Ladle(world).Cover);
    Assert.Equal(3, stranger.ActiveSlot.StackSize);
  }

  // Fails when a filler of the support does not route the chisel to the launder (mutant: the tool branch of
  // BlockLadleSupport's start dropped), or the launder is not cleared.
  [Fact]
  public void A_hardened_launder_chisels_out_at_the_launder_and_at_the_trestle() {
    foreach (int level in new[] { 0, 1, 2 }) {
      TestWorld world = Stand();
      Attach(world, BlockFacing.WEST);
      FillLaunder(world, 300f);
      TestPlayer player = Chiseller(world);

      Assert.True(player.Interact(Column(BlockFacing.WEST, level)));

      Assert.True(Support(world, BlockFacing.WEST).Launder!.IsCellEmpty);
      Assert.Equal(10, Bits(player));
    }
  }

  // Fails when the launder's chisel reads set where it reads hardened (mutant: CanChiselOut drops IsHardened), or its
  // bar needs the hardened state.
  [Fact]
  public void A_set_but_hot_launder_refuses_the_chisel_and_the_bar_takes_it_at_the_trestle() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    FillLaunder(world, 1000f);
    TestPlayer player = Chiseller(world);
    BlockPos trestle = Column(BlockFacing.WEST, 2);

    player.Interact(trestle);

    Assert.Equal(1, TooHot(player));
    Assert.Equal(50, Support(world, BlockFacing.WEST).Launder!.CellAmount);

    Assert.True(player.Interact(trestle, CrowbarTool.In(world), seconds: 1f));

    Assert.True(Support(world, BlockFacing.WEST).Launder!.IsCellEmpty);
    Assert.Equal(10, Assert.Single(world.Spawns).Item1.StackSize);
  }

  // Fails when a liquid launder is broken out or refused silently (mutant: Solidified dropped from CanBreakOut).
  [Fact]
  public void A_liquid_launder_refuses_the_bar_and_the_chisel() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Support(world, BlockFacing.WEST)
      .Launder!.PushMetalRaw(50, Iron, 1600f, world.World);
    TestPlayer player = Chiseller(world);
    BlockPos trestle = Column(BlockFacing.WEST, 1);

    player.Interact(trestle);
    Assert.Equal(0, TooHot(player));

    player.Interact(trestle, CrowbarTool.In(world), seconds: 1f);

    Assert.Equal(1, CrowbarTool.Refusals(player));
    Assert.Equal(50, Support(world, BlockFacing.WEST).Launder!.CellAmount);
    Assert.Empty(world.Spawns);
  }

  #endregion

  #region Construction

  private static readonly (string Code, int Count)[][] LadleBills =
  [
    [],
    [("game:metalplate-iron", 3)],
    [("game:metalplate-iron", 2)],
    [("game:metalplate-iron", 2)],
    [("game:metalplate-iron", 1), ("game:rod-iron", 4), ("iiex:bolt", 1)],
    [("game:refractorybrick-fired-tier1", 4), ("game:mortar", 1)],
    [("game:refractorybrick-fired-tier1", 3), ("game:mortar", 1)],
    [("game:refractorybrick-fired-tier1", 3), ("game:mortar", 1)],
    [("game:clay-fire", 4), ("game:rod-iron", 2), ("iiex:bolt", 1)],
    [
      ("game:rod-iron", 1),
      ("iiex:lever", 1),
      ("game:metalplate-iron", 1),
      ("iiex:bolt", 1),
    ],
  ];

  private const string HammerCode = "game:hammer-iron";
  private const string TrowelCode = "iiex:trowel-iron";
  private const string WrenchCode = "game:wrench-iron";

  private static readonly string?[] LadleTools =
  [
    null,
    HammerCode,
    HammerCode,
    HammerCode,
    HammerCode,
    TrowelCode,
    TrowelCode,
    TrowelCode,
    WrenchCode,
    WrenchCode,
  ];

  private static readonly (string Code, int Count)[][] SupportBills =
  [
    [],
    [("iiex:cast-ladlesupport-launder", 1)],
    [("game:clay-fire", 2)],
  ];

  private static TestPlayer Holding(
    TestWorld world,
    params (string Code, int Count)[] items
  ) {
    TestPlayer player = world.Player();
    player.Entity.WatchedAttributes.SetString("playerUID", "test");
    world.World.PlayerByUid("test").Returns(player.Player);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    for (int i = 0; i < items.Length; i++) {
      var stack = new ItemStack(
        world.RegisterItem(items[i].Code),
        items[i].Count
      );
      player.Hotbar[i].Itemstack = stack;
      if (i == 0)
        player.ActiveSlot.Itemstack = stack.Clone();
    }
    return player;
  }

  private static void Click(
    TestWorld world,
    BlockPos at,
    params (string Code, int Count)[] items
  ) =>
    world
      .GetBlock(at)
      .OnBlockInteractStart(
        world.World,
        Holding(world, items).Player,
        new BlockSelection { Position = at.Copy() }
      );

  // Pays a ladle stage the way a player does: the tool held and swung until the stage is built, or a plain click for
  // a stage that names no tool.
  private static void PayLadle(
    TestWorld world,
    BlockPos at,
    int stage,
    params (string Code, int Count)[] bill
  ) {
    if (LadleTools[stage] is not { } tool) {
      Click(world, at, bill);
      return;
    }
    TestPlayer player = Holding(world, [(tool, 1), .. bill]);
    player.ActiveSlot.Itemstack.Collectible.Durability = 1000;
    var selection = new BlockSelection { Position = at.Copy() };
    Block block = world.GetBlock(at);
    for (int swing = 0; swing < 12; swing++) {
      if (!block.OnBlockInteractStart(world.World, player.Player, selection))
        return;
      block.OnBlockInteractStep(3f, world.World, player.Player, selection);
      block.OnBlockInteractStop(3f, world.World, player.Player, selection);
      if (LadleBuild.Stage(world.GetBlockEntity(LadlePos)!) >= stage)
        return;
    }
  }

  private static (string Code, int Count)[] Short(
    (string Code, int Count)[] bill,
    int ingredient
  ) =>
    [
      .. bill.Select(
          (item, i) =>
            (item.Code, Count: item.Count - (i == ingredient ? 1 : 0))
        )
        .Where(item => item.Count > 0),
    ];

  public static IEnumerable<object[]> LadleIngredients =>
    LadleBills.SelectMany(
      (bill, stage) => bill.Select((_, i) => new object[] { stage, i })
    );

  public static IEnumerable<object[]> SupportIngredients =>
    SupportBills.SelectMany(
      (bill, stage) => bill.Select((_, i) => new object[] { stage, i })
    );

  // Fails when a ladle stage takes less than its bill (the bottom's 3 plates, a course's 2 plates, the lug course's plate, 4 rods and bolt, the lining's 4, 3 and 3 bricks and a mortar a course, the nozzle's 4 clay, 2 rods and bolt, the lever's 2 rods, plate and bolt) or advances with any one ingredient one item short.
  [Theory]
  [MemberData(nameof(LadleIngredients))]
  public void A_ladle_stage_is_paid_by_its_whole_bill_and_not_one_item_short(
    int stage,
    int ingredient
  ) {
    TestWorld world = StandUnfinished();
    for (int earlier = 1; earlier < stage; earlier++)
      PayLadle(world, LadlePos, earlier, LadleBills[earlier]);
    Assert.Equal(stage - 1, LadleBuild.Stage(world.GetBlockEntity(LadlePos)!));

    PayLadle(world, LadlePos, stage, Short(LadleBills[stage], ingredient));
    Assert.Equal(stage - 1, LadleBuild.Stage(world.GetBlockEntity(LadlePos)!));

    PayLadle(world, LadlePos, stage, LadleBills[stage]);
    Assert.Equal(stage, LadleBuild.Stage(world.GetBlockEntity(LadlePos)!));
    Assert.Equal(stage == 9, Ladle(world).IsConstructed);
  }

  // Fails when a ladle stage that names a tool is paid by a plain click with its whole bill.
  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  [InlineData(4)]
  [InlineData(5)]
  [InlineData(6)]
  [InlineData(7)]
  [InlineData(8)]
  [InlineData(9)]
  public void A_ladle_stage_refuses_a_plain_click_for_want_of_its_tool(
    int stage
  ) {
    TestWorld world = StandUnfinished();
    for (int earlier = 1; earlier < stage; earlier++)
      PayLadle(world, LadlePos, earlier, LadleBills[earlier]);

    Click(world, LadlePos, LadleBills[stage]);

    Assert.Equal(stage - 1, LadleBuild.Stage(world.GetBlockEntity(LadlePos)!));
  }

  // Fails when a click on a filler cell of the ladle does not reach the construction.
  [Fact]
  public void A_click_on_a_filler_cell_pays_the_stage() {
    TestWorld world = StandUnfinished();

    PayLadle(world, LadlePos.WestCopy(), 1, LadleBills[1]);

    Assert.Equal(1, LadleBuild.Stage(world.GetBlockEntity(LadlePos)!));
  }

  // Fails when a support stage takes less than its bill (the launder's cast plate, the lining's 2 clay) or advances on one item short.
  [Theory]
  [MemberData(nameof(SupportIngredients))]
  public void A_support_stage_is_paid_by_its_whole_bill_and_not_one_item_short(
    int stage,
    int ingredient
  ) {
    TestWorld world = Stand();
    AttachUnfinished(world, BlockFacing.WEST);
    BlockPos principal = Column(BlockFacing.WEST);
    for (int earlier = 1; earlier < stage; earlier++)
      Click(world, principal, SupportBills[earlier]);

    Click(world, principal, Short(SupportBills[stage], ingredient));
    Assert.Equal(stage - 1, LadleBuild.Stage(world.GetBlockEntity(principal)!));

    Click(world, principal, SupportBills[stage]);
    Assert.Equal(stage, LadleBuild.Stage(world.GetBlockEntity(principal)!));
    Assert.Equal(stage == 2, Support(world, BlockFacing.WEST).IsBuilt);
  }

  // Fails when a ladle that is not finished takes metal.
  [Fact]
  public void A_ladle_before_its_last_stage_takes_no_metal() {
    TestWorld world = StandUnfinished();
    BlockEntityLadle ladle = Ladle(world);

    Assert.Equal(0, ladle.Receive(Metal(world, Iron, 1600f), 40, 1600f));

    LadleBuild.Finish(ladle);
    Assert.Equal(40, ladle.Receive(Metal(world, Iron, 1600f), 40, 1600f));
  }

  // Fails when the stopper of a ladle that is not finished is worked by a click that names it (mutant: the IsConstructed test dropped from the filler start).
  [Fact]
  public void The_stopper_of_an_unfinished_ladle_does_not_open() {
    TestWorld world = StandUnfinished();
    BlockPos lever = LadlePos.EastCopy();
    BlockSelection Stopper() =>
      new() { Position = lever.Copy(), SelectionBoxId = "stopper" };
    TestPlayer player = Holding(world);

    world
      .GetBlock(lever)
      .OnBlockInteractStart(world.World, player.Player, Stopper());
    Assert.False(Ladle(world).StopperOpen);

    LadleBuild.Finish(Ladle(world));
    world
      .GetBlock(lever)
      .OnBlockInteractStart(world.World, player.Player, Stopper());
    Assert.True(Ladle(world).StopperOpen);
  }

  // Fails when a support that is not finished gives its launder to the ladle, or fills its launder from the canal.
  [Fact]
  public void A_support_before_its_last_stage_is_not_drawn_from_and_takes_nothing_from_a_canal() {
    TestWorld world = Stand();
    AttachUnfinished(world, BlockFacing.WEST);
    BlockEntityLadleSupport support = Support(world, BlockFacing.WEST);
    support.Launder!.PushMetalRaw(40, Iron, 1600f, world.World);
    BlockEntityMoltenCanalStart canal = CanalAt(
      world,
      Column(BlockFacing.WEST).WestCopy(),
      BlockFacing.EAST
    );
    canal.PushMetalRaw(50, Iron, 1600f, world.World);

    Assert.Equal(0, Ladle(world).Pull());
    support.Tick();
    Assert.Equal(40, support.Launder.CellAmount);
    Assert.Equal(50, canal.CellAmount);

    LadleBuild.Finish(support);
    Assert.Equal(40, Ladle(world).Pull());
    support.Tick();
    Assert.Equal(50, Ladle(world).Units - 40 + canal.CellAmount);
    Assert.True(Ladle(world).Units > 40);
  }

  // Fails when a ladle broken part-built or finished drops no kit, drops it twice, or keeps the paid stages of a finished one.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_broken_ladle_returns_its_kit_once(bool built) {
    TestWorld world = built ? Stand() : StandUnfinished();

    world.Accessor.BreakBlock(LadlePos, world.Player().Player);

    Assert.Equal(1, Dropped(world, "iiex:molten-ladle-n"));
    Assert.Equal(built, Dropped(world, "game:metalplate-iron") > 0);
  }

  // Fails when a support broken part-built or finished drops no kit, drops it twice, or drops the metal of a launder that has not set.
  [Theory]
  [InlineData(false, false)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public void A_broken_support_returns_its_kit_once_and_the_metal_of_a_set_launder(
    bool built,
    bool set
  ) {
    TestWorld world = Stand();
    if (built)
      Attach(world, BlockFacing.WEST);
    else
      AttachUnfinished(world, BlockFacing.WEST);
    if (set) {
      BEBehaviorMoltenCell cell = Support(world, BlockFacing.WEST).Launder!;
      cell.PushMetalRaw(50, Iron, 900f, world.World);
      cell.UpdateThermal(world.World);
      Assert.True(cell.Solidified);
    }

    world.Accessor.BreakBlock(Column(BlockFacing.WEST), world.Player().Player);

    Assert.Equal(1, Dropped(world, "iiex:molten-ladlesupport-n"));
    Assert.Equal(set, Dropped(world, "game:metalbit-iron") > 0);
  }

  private static int Dropped(TestWorld world, string code) =>
    world
      .Drops.Where(d => d.Collectible.Code.ToString() == code)
      .Sum(d => d.StackSize);

  // Fails when the construction lists other than the materials of the stages paid on the block, whole: the bench-made first stage is not among them.
  [Fact]
  public void The_construction_lists_the_materials_of_the_stages_paid_on_the_block_and_not_the_bench_stage() {
    TestWorld world = StandUnfinished();
    for (int stage = 1; stage <= 5; stage++)
      PayLadle(world, LadlePos, stage, LadleBills[stage]);
    AttachUnfinished(world, BlockFacing.WEST);
    Click(world, Column(BlockFacing.WEST), SupportBills[1]);
    BreakReturnsTests.StoreBrickTiers(
      world,
      LadlePos,
      BlockLadle.Definitions("iiex").Single()
    );

    Assert.Equal(
      new Dictionary<string, int> {
        ["game:metalplate-iron"] = 8,
        ["game:rod-iron"] = 4,
        ["iiex:bolt"] = 1,
        ["game:refractorybrick-fired-tier1"] = 4,
        ["game:mortar"] = 1,
      },
      Scattered(Ladle(world))
    );
    Assert.Equal(
      new Dictionary<string, int> { ["iiex:cast-ladlesupport-launder"] = 1 },
      Scattered(Support(world, BlockFacing.WEST))
    );
  }

  // Fails when breaking a part-built ladle scatters its paid stages (8 plates, 4 rods, a bolt and 4 bricks, 17 items) whole instead of at the salvage ratio, or scatters the bench stage.
  [Fact]
  public void Breaking_a_part_built_ladle_scatters_its_paid_stages_at_the_salvage_ratio() {
    TestWorld world = StandUnfinished();
    RegisterSalvageRatio();
    world.World.Rand.Returns(new System.Random(7));
    for (int stage = 1; stage <= 4; stage++)
      PayLadle(world, LadlePos, stage, LadleBills[stage]);

    world
      .GetBlock(LadlePos)
      .OnBlockBroken(world.World, LadlePos, Holding(world).Player);

    Dictionary<string, int> spilled = world
      .World.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "SpawnItemEntity")
      .Select(c => (ItemStack)c.GetArguments()[0]!)
      .GroupBy(stack => stack.Collectible.Code.ToString())
      .ToDictionary(g => g.Key, g => g.Sum(stack => stack.StackSize));
    Assert.InRange(spilled.Values.Sum(), 1, 16);
    Assert.DoesNotContain("iiex:cast-ladle-standard", spilled.Keys);
  }

  // The salvage ratios are process-wide; the sand bed tests share this collection and register their own.
  private static void RegisterSalvageRatio() {
    (
      (Dictionary<string, System.Func<float>>)
        typeof(ExRccSettings)
          .GetField(
            "_brokenDropsRatios",
            System.Reflection.BindingFlags.NonPublic
              | System.Reflection.BindingFlags.Static
          )!
          .GetValue(null)!
    ).Clear();
    ExRccSettings.ReplaceBrokenDropsRatio(
      "iiex",
      () => IiexValues.RccBrokenDropsRatio
    );
  }

  private static Dictionary<string, int> Scattered(BlockEntity be) =>
    be.GetBehavior<ExRightClickConstructable>()!
      .GetConstructionDrops(1f, new System.Random(1))
      .GroupBy(s => s.Collectible.Code.ToString())
      .ToDictionary(g => g.Key, g => g.Sum(s => s.StackSize));

  // Fails when a stage's elements leave a part of the ladle's or support's shape undrawn at the finished stage.
  [Fact]
  public void The_stages_draw_every_element_of_both_shapes() {
    foreach (
      (string file, IEnumerable<string> drawn, string[] skipped) in new[]
      {
        (
          "ladle",
          LadleStages.Ladle.SelectMany(s => s.Elements),
          new[] { "Launder", "Cover" }
        ),
        (
          "ladlesupport",
          LadleStages.Support.SelectMany(s => s.Elements),
          ["End"]
        ),
      }
    ) {
      JObject shape = JObject.Parse(
        System.IO.File.ReadAllText(
          System.IO.Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "molten",
            file + ".json"
          )
        )
      );
      string[] paths = [.. drawn];
      foreach (JToken group in (JArray)shape["elements"]!) {
        string top = (string)group["name"]!;
        if (skipped.Any(top.StartsWith))
          continue;
        foreach (JToken child in (JArray?)group["children"] ?? []) {
          string path = top + "/" + (string)child["name"]!;
          if (path == "VesselLining/Bath") {
            Assert.Equal(
              ((JArray)child["children"]!)
                .Where(c => ((string)c["name"]!).StartsWith("BathP"))
                .Select(c => path + "/" + (string)c["name"]!),
              BlockLadle.MetalSurfaceElements
            );
            continue;
          }
          if (path == "VesselLining/BathSlag") {
            Assert.Equal(
              ((JArray)child["children"]!).Select(c =>
                path + "/" + (string)c["name"]!
              ),
              BlockLadle.SlagSurfaceElements
            );
            continue;
          }
          Assert.True(
            paths.Contains(top)
              || paths.Contains(top + "/*")
              || paths.Contains(path)
              || paths.Contains(path + "/*"),
            file + " leaves " + path + " undrawn"
          );
        }
      }
    }
  }

  // Fails when a stage draws other than its own group on top of the stages before it: a course set out of order, the two lining courses or the bottom and a course drawn together, or the lining, stopper or lever drawn early.
  [Theory]
  [InlineData(1, "Vessel/ShellBottomIn/*")]
  [InlineData(2, "Vessel/Shell1/*")]
  [InlineData(3, "Vessel/Shell2/*")]
  [InlineData(4, "Vessel/Shell3/*")]
  [InlineData(5, "VesselLining/FloorIn/*")]
  [InlineData(6, "VesselLining/Lining1/*")]
  [InlineData(7, "VesselLining/Lining2/*")]
  [InlineData(8, "Stopper/*")]
  [InlineData(9, "Lever/*")]
  public void A_part_built_ladle_draws_one_assembly_a_stage(
    int stage,
    string added
  ) {
    string[] before = BlockEntityLadle.DrawnElements(
      LadleStages.Ladle,
      stage - 1,
      null,
      []
    );
    string[] after = BlockEntityLadle.DrawnElements(
      LadleStages.Ladle,
      stage,
      null,
      []
    );

    Assert.DoesNotContain(added, before);
    Assert.Contains(added, after);
    Assert.Equal(
      LadleStages.Subtrees(stage).Order(),
      after.Except(before).Order()
    );
  }

  // Fails when a side's launder section is drawn before the lining's last course is in.
  [Fact]
  public void A_launder_section_is_drawn_only_once_the_lining_is_in() {
    Assert.DoesNotContain(
      "LaunderW/*",
      BlockEntityLadle.DrawnElements(
        LadleStages.Ladle,
        LadleStages.Bath - 1,
        null,
        [BlockFacing.WEST]
      )
    );
    Assert.Contains(
      "LaunderW/*",
      BlockEntityLadle.DrawnElements(
        LadleStages.Ladle,
        LadleStages.Bath,
        null,
        [BlockFacing.WEST]
      )
    );
  }

  // Fails when the ladle draws a side's launder section for a support that has not built its launder stage, or does not redraw when the support builds it.
  [Fact]
  public void A_support_draws_its_launder_section_once_it_has_built_its_launder_stage() {
    TestWorld world = Stand();
    AttachUnfinished(world, BlockFacing.WEST);
    BlockEntityLadle ladle = Ladle(world);
    bool Drawn() =>
      ladle.DrawnNow.Any(path =>
        System.Text.RegularExpressions.Regex.IsMatch(path, "^Launder[A-Z]/\\*$")
      );

    Assert.False(Drawn());

    Click(world, Column(BlockFacing.WEST), SupportBills[1]);
    Assert.True(Drawn());
    Assert.True(ladle.RefreshDrawn());
    Assert.False(ladle.RefreshDrawn());
  }

  // Fails when a support that builds its launder stage does not tell its ladle to redraw.
  [Fact]
  public void A_support_tells_its_ladle_to_redraw_when_its_launder_is_built() {
    TestWorld world = Stand();
    AttachUnfinished(world, BlockFacing.WEST);
    BlockEntityLadleSupport support = Support(world, BlockFacing.WEST);
    Click(world, Column(BlockFacing.WEST), SupportBills[1]);
    var tree = new Vintagestory.API.Datastructures.TreeAttribute();
    support.ToTreeAttributes(tree);

    support.FromTreeAttributes(tree, world.World);

    Assert.False(Ladle(world).RefreshDrawn());
  }

  // Fails when a ladle short of its lining's last course draws the cover, or the finished ladle leaves the lever undrawn.
  [Fact]
  public void The_cover_is_drawn_once_the_lining_is_in() {
    Assert.DoesNotContain(
      "VesselLining/Bath/CoverCoke/*",
      BlockEntityLadle.DrawnElements(
        LadleStages.Ladle,
        LadleStages.Bath - 1,
        "coke",
        []
      )
    );
    Assert.Contains(
      "VesselLining/Bath/CoverCoke/*",
      BlockEntityLadle.DrawnElements(
        LadleStages.Ladle,
        LadleStages.Bath,
        "coke",
        []
      )
    );
    Assert.Contains(
      "Lever/*",
      BlockEntityLadle.DrawnElements(
        LadleStages.Ladle,
        LadleStages.Ladle.Count - 1,
        null,
        []
      )
    );
  }

  #endregion

  #region Drawn and clicked

  private sealed class DrawnList(string[] paths) : IExDef {
    public AssetLocation Location { get; } =
      new("iiex", "blocktypes/molten/ladle-drawn");

    public JToken ToJson() =>
      new JObject {
        ["shape"] = new JObject {
          ["base"] = "iiex:molten/ladle",
          ["selectiveElements"] = new JArray(paths),
        },
      };
  }

  private sealed class AnyTexture : ITexPositionSource {
    public Size2i AtlasSize { get; } = new(256, 256);

    public TextureAtlasPosition this[string textureCode] =>
      new() {
        x2 = 1f / 16,
        y2 = 1f / 16,
        atlasTextureId = 1,
      };
  }

  private static IReadOnlyList<string> Judged(string[] asked) =>
    SelectiveElements
      .Check(
        [new DrawnList(asked)],
        "iiex",
        System.IO.Path.Combine(RepoPaths.Assets("iiex"), "shapes")
      )
      .Findings;

  private static int Vertices(TestWorld client, string[] elements) {
    Shape shape = client.ClientApi.Assets.Get<Shape>(
      new AssetLocation("iiex:shapes/molten/ladle.json")
    );
    client.ClientApi.Tesselator.TesselateShape(
      new TesselationMetaData {
        TypeForLogging = "ladle",
        TexSource = new AnyTexture(),
        SelectiveElements = elements,
      },
      shape,
      out MeshData mesh
    );
    return mesh.VerticesCount;
  }

  private static int Panels(string[] asked, string group) =>
    asked.Count(path =>
      path.StartsWith(group, System.StringComparison.Ordinal)
    );

  private static int MetalPanels(string[] asked) =>
    Panels(asked, "VesselLining/Bath/BathP");

  private static int SlagPanels(string[] asked) =>
    Panels(asked, "VesselLining/BathSlag/SlagP");

  // Fails when a stage asks the game for a bare group (which draws none of its children) or for a name the shape does not hold, or draws no more than the stage before (mutant: WithChildren writes the bare path beside the subtree).
  [Fact]
  public void Every_stage_asks_for_elements_the_game_draws_and_draws_more_than_the_stage_before() {
    TestWorld world = StandUnfinished();
    var client = new TestWorld { ClientTesselates = true };
    BlockEntityLadle ladle = Ladle(world);
    int before = 0;

    for (int stage = 0; stage < LadleStages.Ladle.Count; stage++) {
      LadleBuild.To(ladle, stage);
      string[] asked = ladle.DrawnNow;

      Assert.Empty(Judged(asked));
      int vertices = Vertices(client, asked);
      Assert.True(
        vertices > before,
        $"stage {stage} draws {vertices} vertices after {before}"
      );
      before = vertices;
    }
  }

  // Fails when the finished empty ladle draws other than the whole shape less the launders, the covers and the bath's two surfaces (mutant: a part's path left out of its stage).
  [Fact]
  public void The_finished_ladle_is_the_whole_shape_less_launders_covers_and_surfaces() {
    TestWorld world = Stand();
    var client = new TestWorld { ClientTesselates = true };
    JObject shape = JObject.Parse(
      System.IO.File.ReadAllText(
        System.IO.Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "molten",
          "ladle.json"
        )
      )
    );
    var whole = new List<string>();
    foreach (JToken group in (JArray)shape["elements"]!) {
      string top = (string)group["name"]!;
      if (top.StartsWith("Launder"))
        continue;
      foreach (JToken child in (JArray?)group["children"] ?? []) {
        string path = top + "/" + (string)child["name"]!;
        if (path is "VesselLining/Bath" or "VesselLining/BathSlag")
          continue;
        whole.Add(
          child["children"] is JArray { Count: > 0 } ? path + "/*" : path
        );
      }
    }

    Assert.Equal(
      Vertices(client, [.. whole]),
      Vertices(client, Ladle(world).DrawnNow)
    );
  }

  // Fails when an empty bath draws a surface, the metal draws none, slag does not take the metal's place, or the pour that fills it and the pour that empties it do not ask for a redraw (mutants: the test on Held dropped; the bath's presence left out of DrawnState).
  [Fact]
  public void The_bath_draws_its_surface_only_while_it_holds_something_and_redraws_at_the_first_and_last_unit() {
    TestWorld world = Stand();
    var client = new TestWorld { ClientTesselates = true };
    BlockEntityLadle ladle = Ladle(world);
    ladle.RefreshDrawn();

    Assert.Equal(0, MetalPanels(ladle.DrawnNow));
    Assert.Equal(0, SlagPanels(ladle.DrawnNow));
    int empty = Vertices(client, ladle.DrawnNow);

    ladle.Receive(Metal(world, Iron, 1600f), 100, 1600f);
    Assert.True(ladle.RefreshDrawn());
    Assert.Equal(16, MetalPanels(ladle.DrawnNow));
    Assert.Equal(0, SlagPanels(ladle.DrawnNow));
    Assert.True(Vertices(client, ladle.DrawnNow) > empty);

    string slag = MetalRegistry.MoltenItemOf("slag").ToString();
    world.RegisterItem(slag, 720f);
    ladle.Receive(Metal(world, slag, 1500f), 10, 1500f);
    Assert.True(ladle.RefreshDrawn());
    Assert.Equal(0, MetalPanels(ladle.DrawnNow));
    Assert.Equal(16, SlagPanels(ladle.DrawnNow));

    PourOut(world);
    Assert.Equal(0, ladle.Held);
    Assert.True(ladle.RefreshDrawn());
    Assert.Equal(0, MetalPanels(ladle.DrawnNow));
    Assert.Equal(0, SlagPanels(ladle.DrawnNow));
    Assert.Equal(empty, Vertices(client, ladle.DrawnNow));
  }

  private static void PourOut(TestWorld world) {
    BlockEntityLadle ladle = Ladle(world);
    TestPlayer player = world.Player();
    if (!ladle.StopperOpen)
      Assert.True(player.UseControl(LadlePos.EastCopy(), "stopper"));
    PlaceStartBelow(world, BlockFacing.EAST);
    var start = (BlockEntityMoltenCanalStart)
      world.GetBlockEntity(LadlePos.DownCopy())!;
    for (int second = 0; second < 20 && ladle.Held > 0; second++) {
      Assert.True(ladle.Pour(1f) > 0);
      start.DrainMetal(start.CellAmount);
    }
  }

  // Fails when a cover click on the principal's cell or a filler's reaches no bath, or a part of the walk after the first pour is not drawn or not cleared: the launder, the metal, the cover, the slag in the metal's place, and the empty bath at the end (mutants: TryCover left out of the principal's start; the cover left set when the bath empties).
  [Theory]
  [InlineData(0, 0, 0)]
  [InlineData(-1, 0, 0)]
  public void A_ladle_with_a_support_is_poured_in_covered_skimmed_and_poured_out_drawing_each_state(
    int dx,
    int dy,
    int dz
  ) {
    TestWorld world = Stand();
    string slag = MetalRegistry.MoltenItemOf("slag").ToString();
    world.RegisterItem(slag, 720f);
    Attach(world, BlockFacing.WEST);
    BlockEntityLadle ladle = Ladle(world);
    BEBehaviorMoltenCell launder = Support(world, BlockFacing.WEST).Launder!;
    ladle.RefreshDrawn();
    Assert.Contains("LaunderW/*", ladle.DrawnNow);

    launder.PushMetalRaw(40, Iron, 1600f, world.World);
    world.AdvanceBlockEntityTime(1000);
    Assert.Equal(40, ladle.Units);
    Assert.True(ladle.RefreshDrawn());
    Assert.Equal(16, MetalPanels(ladle.DrawnNow));

    TestPlayer player = world.Player();
    Assert.True(
      player.UseControl(
        LadlePos.AddCopy(dx, dy, dz),
        "vessel",
        new ItemStack(world.RegisterItem("game:charcoal"), 64)
      )
    );
    Assert.Equal(LadleCover.Charcoal, ladle.Cover);
    Assert.True(ladle.RefreshDrawn());
    Assert.Contains("VesselLining/Bath/CoverCharcoal/*", ladle.DrawnNow);

    launder.PushMetalRaw(30, slag, 1400f, world.World);
    world.AdvanceBlockEntityTime(1000);
    Assert.Equal(30, ladle.SlagUnits);
    Assert.True(ladle.RefreshDrawn());
    Assert.Equal(0, MetalPanels(ladle.DrawnNow));
    Assert.Equal(16, SlagPanels(ladle.DrawnNow));
    Assert.Contains("VesselLining/Bath/CoverCharcoal/*", ladle.DrawnNow);

    PourOut(world);
    Assert.Equal(0, ladle.Held);
    Assert.Null(ladle.Cover);
    Assert.True(ladle.RefreshDrawn());
    Assert.Equal(0, MetalPanels(ladle.DrawnNow));
    Assert.Equal(0, SlagPanels(ladle.DrawnNow));
    Assert.DoesNotContain("VesselLining/Bath/CoverCharcoal/*", ladle.DrawnNow);
    Assert.Contains("LaunderW/*", ladle.DrawnNow);
  }

  // Fails when the stopper answers a click on the vessel of the lever's cell, or the stopper control does not work it (mutant: IsLeverCell back as a test of the clicked cell).
  [Fact]
  public void The_stopper_answers_its_control_and_the_vessel_beside_it_does_not() {
    TestWorld world = Stand();
    TestPlayer player = world.Player();

    player.UseControl(LadlePos.EastCopy(), "vessel");
    Assert.False(Ladle(world).StopperOpen);

    Assert.True(player.UseControl(LadlePos.EastCopy(), "stopper"));
    Assert.True(Ladle(world).StopperOpen);

    Assert.True(player.UseControl(LadlePos.EastCopy(), "stopper"));
    Assert.False(Ladle(world).StopperOpen);
  }

  // Fails when the chisel, the crowbar or a cover on the vessel of the lever's cell does not reach the bath (mutant: IsLeverCell back as a test of the clicked cell).
  [Fact]
  public void The_vessel_of_the_levers_cell_takes_the_chisel_the_crowbar_and_the_cover() {
    TestWorld world = Stand();
    Fill(world, 300f);
    TestPlayer chisel = Chiseller(world);
    Assert.True(chisel.UseControl(LadlePos.EastCopy(), "vessel"));
    Assert.Equal(0, Ladle(world).Units);
    Assert.Equal(20, Bits(chisel));
    Assert.False(Ladle(world).StopperOpen);

    world = Stand();
    Fill(world, 1000f);
    TestPlayer breaker = world.Player("breaker");
    breaker.GameMode = EnumGameMode.Survival;
    ItemStack crowbar = CrowbarTool.In(world);
    Assert.True(
      breaker.UseControl(LadlePos.EastCopy(), "vessel", crowbar, seconds: 1f)
    );
    Assert.Equal(0, Ladle(world).Units);
    Assert.False(Ladle(world).StopperOpen);

    world = Stand();
    Fill(world, 1600f);
    Assert.True(
      world
        .Player()
        .UseControl(
          LadlePos.EastCopy(),
          "vessel",
          new ItemStack(world.RegisterItem("game:charcoal"), 64)
        )
    );
    Assert.Equal(LadleCover.Charcoal, Ladle(world).Cover);
    Assert.False(Ladle(world).StopperOpen);
  }

  // Fails when an unfinished ladle prints the stopper or the contents line (mutant: the IsConstructed test dropped from GetBlockInfo).
  [Fact]
  public void An_unfinished_ladle_prints_no_stopper_and_no_contents() {
    TestWorld world = StandUnfinished();

    TestLang.Service.ClearReceivedCalls();
    Ladle(world).GetBlockInfo(Looker(world), new System.Text.StringBuilder());
    TestLang
      .Service.DidNotReceive()
      .Get(IiexLang.LadleInfoStopperShut, Arg.Any<object[]>());
    TestLang
      .Service.DidNotReceive()
      .Get(IiexLang.MoltenshankladleInfoEmpty, Arg.Any<object[]>());

    LadleBuild.Finish(Ladle(world));
    TestLang.Service.ClearReceivedCalls();
    Ladle(world).GetBlockInfo(Looker(world), new System.Text.StringBuilder());
    TestLang
      .Service.Received(1)
      .Get(IiexLang.LadleInfoStopperShut, Arg.Any<object[]>());
    TestLang
      .Service.Received(1)
      .Get(IiexLang.MoltenshankladleInfoEmpty, Arg.Any<object[]>());
  }

  [Fact]
  public void Write_the_stage_sheet_shapes_when_requested() {
    string? dir = System.Environment.GetEnvironmentVariable(
      "IIEX_LADLE_SHEET_DIR"
    );
    if (string.IsNullOrWhiteSpace(dir))
      return;
    JObject shape = JObject.Parse(
      System.IO.File.ReadAllText(
        System.IO.Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "molten",
          "ladle.json"
        )
      )
    );
    JArray fill = (JArray)
      shape["animations"]!.Single(a => (string?)a["code"] == "fill")[
        "keyframes"
      ]!;
    float last =
      (int)
        shape["animations"]!.Single(a => (string?)a["code"] == "fill")[
          "quantityframes"
        ]! - 1;
    float Offset(string bath, float frame) {
      float At(JToken key) => (float)key["elements"]![bath]!["offsetY"]!;
      JToken a = fill.First(k => (int)k["frame"]! == 0);
      JToken b = fill.First(k => (int)k["frame"]! == (int)last);
      return At(a) + (At(b) - At(a)) * frame / last;
    }

    int capacity = BlockEntityLadle.Capacity;
    var states = new List<(string Name, string[] Elements, float Level)>();
    for (int stage = 0; stage < LadleStages.Ladle.Count; stage++)
      states.Add(
        (
          $"s{stage}",
          BlockEntityLadle.DrawnElements(LadleStages.Ladle, stage, null, []),
          0f
        )
      );
    states.Add(
      ("empty", BlockEntityLadle.DrawnElements(LadleStages.Ladle, null, []), 0f)
    );
    int held = (int)(0.6f * capacity);
    states.Add(
      (
        "metal",
        BlockEntityLadle.DrawnElements(
          LadleStages.Ladle,
          null,
          [],
          false,
          true
        ),
        (float)held / capacity
      )
    );
    states.Add(
      (
        "slag",
        BlockEntityLadle.DrawnElements(LadleStages.Ladle, null, [], true, true),
        (float)held / capacity
      )
    );

    System.IO.Directory.CreateDirectory(dir);
    foreach ((string name, string[] elements, float level) in states) {
      JObject copy = (JObject)shape.DeepClone();
      float frame = level * last;
      JArray kept = Filter(
        (JArray)copy["elements"]!,
        "",
        elements,
        frame,
        Offset
      );
      copy["elements"] = kept;
      copy["animations"] = new JArray();
      foreach (JProperty t in copy["textures"]!.Cast<JProperty>().ToList())
        if (t.Name == "front1")
          t.Value = "game:block/clay/brick/fire3";
      System.IO.File.WriteAllText(
        System.IO.Path.Combine(dir, name + ".json"),
        copy.ToString()
      );
    }
  }

  private static JArray Filter(
    JArray elements,
    string prefix,
    string[] patterns,
    float frame,
    System.Func<string, float, float> offset,
    bool held = false,
    float shift = 0f
  ) {
    var kept = new JArray();
    foreach (JObject e in elements) {
      string path = prefix + (string)e["name"]!;
      float own = shift;
      if (
        prefix == "VesselLining/"
        && (string)e["name"]! is "Bath" or "BathSlag"
      )
        own = offset((string)e["name"]!, frame);
      bool matched =
        held
        || patterns.Contains(path)
        || patterns.Any(p => p.EndsWith("/*") && path.StartsWith(p[..^1]));
      var children = (JArray?)e["children"] ?? [];
      JArray keptChildren = Filter(
        children,
        path + "/",
        patterns,
        frame,
        offset,
        matched,
        own
      );
      if (!matched && keptChildren.Count == 0)
        continue;
      JObject copy = (JObject)e.DeepClone();
      if (!matched)
        copy.Remove("faces");
      copy["children"] = keptChildren;
      if (own != 0f)
        Shift(copy, own);
      kept.Add(copy);
    }
    return kept;
  }

  private static void Shift(JObject element, float dy) {
    foreach (string key in new[] { "from", "to", "rotationOrigin" })
      if (element[key] is JArray v)
        v[1] = (float)v[1] + dy;
  }

  #endregion

  #region Waiting metal

  private const string Copper = "game:ingot-copper";

  private static readonly string[] WaitKeys =
  [
    IiexLang.LadleWaitsLaunderMetal,
    IiexLang.LadleWaitsLaunderFull,
    IiexLang.LadleWaitsLaunderSet,
    IiexLang.LadleWaitsCanalLaunder,
  ];

  private static void ReadBoth(TestWorld world) {
    TestLang.Service.ClearReceivedCalls();
    Ladle(world).GetBlockInfo(Looker(world), new System.Text.StringBuilder());
    Support(world, BlockFacing.WEST)
      .GetBlockInfo(Looker(world), new System.Text.StringBuilder());
  }

  // Fails when the line names the two metals the wrong way round (mutant: the launder's and the bath's names swapped).
  [Fact]
  public void A_launder_waiting_for_the_metal_names_it_and_the_bath_metal_on_ladle_and_support() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Ladle(world).Receive(Metal(world, Copper, 1300f), 100, 1300f);
    FillLaunder(world, 1500f);

    ReadBoth(world);

    TestLang
      .Service.Received(2)
      .Get(
        IiexLang.LadleWaitsLaunderMetal,
        Arg.Is<object[]>(a =>
          (string)a[0] == MoltenMetal.DisplayName(Iron)
          && (string)a[1] == MoltenMetal.DisplayName(Copper)
        )
      );
  }

  // Fails when a full bath of the launder's own metal is not named as full (mutant: the full branch dropped).
  [Fact]
  public void A_launder_waiting_for_room_says_the_ladle_is_full() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Fill(world, 1500f, BlockEntityLadle.Capacity);
    FillLaunder(world, 1500f);

    ReadBoth(world);

    TestLang
      .Service.Received(2)
      .Get(
        IiexLang.LadleWaitsLaunderFull,
        Arg.Is<object[]>(a => (string)a[0] == MoltenMetal.DisplayName(Iron))
      );
    TestLang
      .Service.DidNotReceive()
      .Get(IiexLang.LadleWaitsLaunderMetal, Arg.Any<object[]>());
  }

  // Fails when a set bath of the launder's own metal is not named as set (mutant: the set branch dropped).
  [Fact]
  public void A_launder_waiting_for_a_set_bath_says_its_metal_has_set() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Fill(world, 300f);
    FillLaunder(world, 1500f);

    ReadBoth(world);

    TestLang
      .Service.Received(2)
      .Get(
        IiexLang.LadleWaitsLaunderSet,
        Arg.Is<object[]>(a => (string)a[0] == MoltenMetal.DisplayName(Iron))
      );
  }

  // Fails when the support does not name the canal's metal against the launder's (mutant: the two names swapped).
  [Fact]
  public void A_canal_waiting_for_the_launder_names_both_metals_on_the_support() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Support(world, BlockFacing.WEST)
      .Launder!.PushMetalRaw(50, Copper, 1300f, world.World);
    CanalAt(world, Column(BlockFacing.WEST).WestCopy(), BlockFacing.EAST)
      .PushMetalRaw(50, Iron, 1600f, world.World);

    ReadBoth(world);

    TestLang
      .Service.Received(1)
      .Get(
        IiexLang.LadleWaitsCanalLaunder,
        Arg.Is<object[]>(a =>
          (string)a[0] == MoltenMetal.DisplayName(Iron)
          && (string)a[1] == MoltenMetal.DisplayName(Copper)
        )
      );
  }

  // Fails when a line prints although the bath and the launder take the metal (mutant: the lines printed whenever
  // the launder holds metal).
  [Fact]
  public void A_bath_and_launder_that_accept_the_metal_print_no_waiting_line() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Fill(world, 1500f);
    FillLaunder(world, 1500f);
    CanalAt(world, Column(BlockFacing.WEST).WestCopy(), BlockFacing.EAST)
      .PushMetalRaw(50, Iron, 1600f, world.World);

    ReadBoth(world);

    foreach (string key in WaitKeys)
      TestLang.Service.DidNotReceive().Get(key, Arg.Any<object[]>());
  }

  #endregion

  private static ItemStack Metal(TestWorld world, string code, float temp) =>
    MoltenMetal.CreateStack(world.World, code, temp)!;

  private static BlockEntityMoltenCanalStart CanalAt(
    TestWorld world,
    BlockPos at,
    BlockFacing open
  ) {
    Block start = world
      .World.Blocks.OfType<BlockMoltenCanalStart>()
      .First(b =>
        b.Code.Path.Contains("-red-")
        && b.HasConnectorAt(world.Accessor, at, open)
      );
    var canal = new BlockEntityMoltenCanalStart();
    world.Place(at, start, canal);
    world.Attach(canal);
    return canal;
  }

  #endregion

  #region Joint and preview

  // Fails when a canal end looking at a support's launder is capped (BlockMoltenCanal.IsValidNonNetworkConnection without the support), or a canal on another face of the support is joined.
  [Fact]
  public void A_canal_end_against_the_launder_draws_no_cap_and_one_across_another_face_does() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    BlockPos at = Column(BlockFacing.WEST).WestCopy();
    BlockEntityMoltenCanalStart canal = CanalAt(world, at, BlockFacing.EAST);

    ((BlockMoltenCanal)canal.Block).OnNeighbourBlockChange(
      world.World,
      at,
      Column(BlockFacing.WEST)
    );

    Assert.DoesNotContain(
      BlockFacing.EAST,
      canal.OpenConnectorFaces ?? Array.Empty<BlockFacing>()
    );
    Assert.False(
      ((BlockMoltenCanal)canal.Block).IsValidNonNetworkConnection(
        world.Accessor,
        at,
        world.GetBlock(Column(BlockFacing.WEST)),
        BlockFacing.NORTH
      )
    );
  }

  // Fails when the held support's pose stands anywhere but the cell the click places it in, or as another variant: on each of the three free sides, the pose's block stands in the pose's cell once the click is made.
  [Theory]
  [InlineData("west")]
  [InlineData("north")]
  [InlineData("south")]
  public void The_held_support_previews_in_the_cell_the_click_places_it(
    string sideCode
  ) {
    BlockFacing side = BlockFacing.FromCode(sideCode);
    TestWorld world = Stand();
    Block held = world.World.GetBlock(
      new AssetLocation("iiex:molten-ladlesupport-n")
    );
    TestPlayer player = world.Player();
    player.Hold(new ItemStack(held));
    var ladle = (BlockLadle)world.GetBlock(LadlePos);
    var aimed = new BlockSelection {
      Position = LadlePos.AddCopy(side),
      Face = side,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
    };

    Assert.True(
      ladle.TakesHeldBlock(world.World, player.Player, aimed.Position)
    );
    var pose = ladle.ParkedPose(world.World, player.Player, aimed);
    Assert.NotNull(pose);
    Assert.Null(pose!.Value.Refusal);
    Attach(world, side);

    Assert.Equal(Column(side), pose.Value.Cell);
    Assert.Equal(pose.Value.Placed.Code, world.GetBlock(pose.Value.Cell).Code);
  }

  // Fails when the pose of a taken side, the lever's side or a click on no side carries no refusal, or carries the wrong one.
  [Fact]
  public void The_held_support_previews_refused_where_the_click_refuses() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Block held = world.World.GetBlock(
      new AssetLocation("iiex:molten-ladlesupport-n")
    );
    TestPlayer player = world.Player();
    player.Hold(new ItemStack(held));
    var ladle = (BlockLadle)world.GetBlock(LadlePos);
    string? Refusal(BlockPos cell, BlockFacing face) =>
      ladle
        .ParkedPose(
          world.World,
          player.Player,
          new BlockSelection {
            Position = cell,
            Face = face,
            HitPosition = new Vec3d(0.5, 0.5, 0.5),
          }
        )!
        .Value.Refusal;

    Assert.Equal(
      "game:placefailure-" + BlockLadleSupport.SideTaken,
      Refusal(LadlePos.WestCopy(), BlockFacing.WEST)
    );
    Assert.Equal(
      "game:placefailure-" + BlockLadleSupport.LeverSide,
      Refusal(LadlePos.EastCopy(), BlockFacing.EAST)
    );
    Assert.Equal(
      "game:placefailure-" + BlockLadleSupport.NeedLadle,
      Refusal(LadlePos, BlockFacing.NORTH)
    );
  }

  // Fails when a support held off a ladle is lifted less than its two feet or finds room: the ghost then stands in the ground, or green where the click refuses.
  [Fact]
  public void A_support_off_a_ladle_previews_on_the_ground_and_refused() {
    TestWorld world = Stand();
    var support = (BlockLadleSupport)
      world.World.GetBlock(new AssetLocation("iiex:molten-ladlesupport-n"));

    Assert.Equal(2, support.PlacingLift(world.World, LadlePos));
    Assert.False(support.HasRoomAt(world.World, LadlePos.AddCopy(5, 0, 5)));
  }

  #endregion

  #region Light and streams

  // Fails when a filled launder is not drawn by its heat on the client (mutants: the RegisterRenderer call of BuildSurface
  // removed; the MetalStack assignment of RefreshSurface removed).
  [Fact]
  public void A_filled_launder_is_drawn_by_its_metal_and_heat_on_the_client() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    BlockEntityLadleSupport support = Support(world, BlockFacing.WEST);
    FillLaunder(world, 1580f);

    ClientTwin.Stand(world, support);

    MoltenRenderer drawn = Assert.Single(
      world
        .ClientApi.Event.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "RegisterRenderer")
        .Select(c => c.GetArguments()[0])
        .OfType<MoltenRenderer>()
    );
    Assert.Equal(Iron, drawn.MetalStack?.Collectible.Code.ToString());
    Assert.Equal(support.Launder!.CellTemperature, drawn.Temperature);
    Assert.Equal(
      (float)support.Launder.CellAmount / support.Launder.MaxUnitCapacity,
      drawn.FillRatio
    );
  }

  internal static BlockEntityMoltenCanal CanalCell(
    TestWorld world,
    BlockPos at,
    string type
  ) {
    Block block = world
      .World.Blocks.OfType<BlockMoltenCanal>()
      .First(b =>
        b.Variant["type"] == type
        && b.Code.Path.Contains("-red-")
        && b.HasConnectorAt(world.Accessor, at, BlockFacing.EAST)
        && (
          type != "straight"
          || b.HasConnectorAt(world.Accessor, at, BlockFacing.WEST)
        )
      );
    BlockEntityMoltenCanal canal =
      type == "start"
        ? new BlockEntityMoltenCanalStart()
        : new BlockEntityMoltenCanal();
    world.Place(at, block, canal);
    world.Initialize(canal);
    return canal;
  }

  // Fails when metal running through a support is not seen, or still is a second after the last of it (mutants:
  // LaunderFill or DisplayRatio reads the cell alone; CountDrawn never called; SettleDrawn keeps its count).
  [Theory]
  [InlineData(false, 0)]
  [InlineData(true, 0)]
  [InlineData(false, 300)]
  [InlineData(true, 300)]
  public void Metal_running_through_a_support_is_seen_in_the_canal_the_launder_and_the_stream(
    bool ladleLast,
    int apartMs
  ) {
    TestWorld world = Stand();
    world
      .ClientApi.Render.UploadMesh(Arg.Any<MeshData>())
      .Returns(_ => Substitute.For<MeshRef>());
    Define(world, BlockMoltenCanal.Definitions("iiex").First());
    HashSet<long> ladleTicks = world.TickListenerIds();
    var none = new HashSet<long>();
    void Network() =>
      world.Networks.ListenerTick(
        world.Accessor,
        BlockNetworkModSystem.ListenerIntervalMs / 1000f
      );
    void Slice(int ms) => world.RunSlice(ms, none, Network, null);

    if (apartMs > 0)
      Slice(apartMs);
    Attach(world, BlockFacing.WEST);
    Attach(world, BlockFacing.NORTH);
    Attach(world, BlockFacing.SOUTH);
    if (apartMs > 0)
      Slice(apartMs);
    BlockPos end = Column(BlockFacing.WEST).WestCopy();
    BlockEntityMoltenCanal cell = CanalCell(world, end, "straight");
    BlockEntityMoltenCanal start = CanalCell(world, end.WestCopy(), "start");
    if (ladleLast)
      world.MoveListenersLast([ladleTicks]);
    if (world.MsIntoSecond > 0)
      Slice(1000 - world.MsIntoSecond);

    ClientTwin[] twins = ClientTwin.Stand(
      world,
      Support(world, BlockFacing.WEST),
      Support(world, BlockFacing.NORTH),
      Support(world, BlockFacing.SOUTH),
      cell
    );
    var seen = new List<string>();
    int lastMoved = 0;
    int held = 0;
    const int Poured = 5000;
    for (int ms = 0; ms < Poured + 5000; ms += TestWorld.SliceMs) {
      if (ms < Poured && ms % 1000 == 0)
        start.PushMetalRaw(60, Iron, 1600f, world.World);
      Slice(TestWorld.SliceMs);
      foreach (ClientTwin twin in twins)
        twin.Sync();
      if (Ladle(world).Units > held) {
        held = Ladle(world).Units;
        lastMoved = ms;
      }

      (bool stream, float fill) = Drawn(twins[0]);
      if (ms >= 2500 && ms < Poured) {
        if (!stream)
          seen.Add($"{ms}: no stream from the lip");
        if (fill <= 0f)
          seen.Add($"{ms}: launder dark");
        if (FillOf(twins[3]) <= 0f)
          seen.Add($"{ms}: canal cell dark");
      }
      if (ms > lastMoved + 1000 && held > 0) {
        if (stream)
          seen.Add($"{ms}: the lip still streams");
        if (fill > 0f)
          seen.Add($"{ms}: launder still lit");
        if (cell.CellAmount == 0 && FillOf(twins[3]) > 0f)
          seen.Add($"{ms}: canal cell still lit");
      }
      foreach (ClientTwin idle in twins[1..3])
        if (Drawn(idle) is not (false, 0f))
          seen.Add($"{ms}: an idle support shows metal");
    }

    Assert.True(held > 200, $"the bath took {held}");
    Assert.True(lastMoved < Poured + 3000, $"metal still ran at {lastMoved}");
    Assert.True(seen.Count == 0, string.Join("\n", seen));
  }

  // Fails when a cell the paddle empties is still drawn full (mutant: PushOn without its EndPassed).
  [Fact]
  public void A_cell_emptied_by_the_paddle_is_drawn_empty_at_once() {
    TestWorld world = Stand();
    Define(world, BlockMoltenCanal.Definitions("iiex").First());
    BlockPos at = Column(BlockFacing.WEST).WestCopy();
    BlockEntityMoltenCanal near = CanalCell(world, at.WestCopy(), "straight");
    CanalCell(world, at, "straight");
    near.PushMetalRaw(40, Iron, 1600f, world.World);

    Assert.Equal(PaddleOutcome.Pushed, near.PushOn(BlockFacing.EAST));

    Assert.Equal(0, near.CellAmount);
    Assert.Equal(0f, near.DisplayRatio);
  }

  // Fails when a cell saved while metal ran through it is drawn with that metal for good after the load (mutant:
  // BlockEntityMoltenCanal.Initialize without its EndPassed).
  [Fact]
  public void A_cell_saved_while_metal_ran_through_it_loads_dark() {
    TestWorld world = Stand();
    Define(world, BlockMoltenCanal.Definitions("iiex").First());
    BlockPos at = Column(BlockFacing.WEST).WestCopy();
    BlockEntityMoltenCanal cell = CanalCell(world, at, "straight");
    cell.PushMetalRaw(40, Iron, 1600f, world.World);
    cell.DrainMetal(40);
    Assert.Equal(
      40f / IiexValues.CanalDefaultUnitCapacity,
      cell.DisplayRatio,
      3
    );

    world.UnloadChunkAt(at, true);
    world.LoadChunkAt(at);

    Assert.Equal(
      0f,
      ((BlockEntityMoltenCanal)world.GetBlockEntity(at)!).DisplayRatio
    );
  }

  private static float FillOf(ClientTwin twin) =>
    (
      (MoltenRenderer)ReflectionHelpers.GetField(twin.Twin, "_renderer")!
    ).FillRatio;

  private static (bool Stream, float Fill) Drawn(ClientTwin support) {
    object stream = ReflectionHelpers.GetField(support.Twin, "_stream")!;
    var column = (MoltenStreamRenderer)
      ReflectionHelpers.GetField(stream, "_renderer")!;
    return (column.Visible, FillOf(support));
  }

  private static byte LightOf(TestWorld world, BlockPos pos) =>
    world.GetBlock(pos).GetLightHsv(world.Accessor, pos)[2];

  internal static void OpenStopper(TestWorld world) {
    if (!Ladle(world).StopperOpen)
      Assert.True(world.Player().UseControl(LadlePos.EastCopy(), "stopper"));
  }

  private static void LetGlowFall(TestWorld world) {
    world.Accessor.ClearReceivedCalls();
    world.AdvanceBlockEntityTime(1000);
    world.AdvanceHours(GlowHold.Hours + 0.01);
    world.AdvanceBlockEntityTime(1000);
  }

  // Fails when the ladle's block gives no light for its bath (mutant: the GetLightHsv override of BlockLadle removed) or the light does
  // not follow the bath's heat in the canal's steps (mutant: the UpdateGlow calls of BlockEntityLadle commented out).
  [Theory]
  [InlineData(1580f, 24)]
  [InlineData(1259f, 24)]
  [InlineData(900f, 16)]
  [InlineData(400f, 0)]
  public void A_bath_lights_its_block_by_its_heat(float temperature, int glow) {
    TestWorld world = Stand();

    Fill(world, temperature);

    Assert.Equal((byte)glow, Ladle(world).LitGlow);
    Assert.Equal((byte)glow, LightOf(world, LadlePos));
  }

  // Fails when a cooling bath keeps the light of its hot step (mutant: the UpdateGlow calls of BlockEntityLadle commented out).
  [Fact]
  public void A_bath_that_cools_lowers_its_light() {
    TestWorld world = Stand();
    Fill(world, 1580f);
    Assert.Equal(24, Ladle(world).LitGlow);

    MoltenMetal.SetTemperature(world.World, Ladle(world).Metal!, 900f);
    LetGlowFall(world);

    Assert.InRange(Ladle(world).LitGlow, 4, 20);
    GlowRelightTests.ReceivedRemoval(world.Accessor, 25, LadlePos.NorthCopy());
  }

  // Fails when an emptied bath keeps its light (mutant: the UpdateGlow calls of BlockEntityLadle commented out).
  [Fact]
  public void An_emptied_bath_puts_its_light_out() {
    TestWorld world = Stand();
    Fill(world, 1580f);
    PourOut(world);
    Assert.Equal(0, Ladle(world).Held);

    LetGlowFall(world);

    Assert.Equal(0, Ladle(world).LitGlow);
    Assert.Equal(0, LightOf(world, LadlePos));
    GlowRelightTests.ReceivedRemoval(world.Accessor, 24, LadlePos);
  }

  // Fails when a reload takes the light the bath last published from its live heat instead of its saved level, which
  // a cooling bath still holds for a while (mutant: the glow load of BlockEntityLadle.FromTreeAttributes removed).
  [Fact]
  public void A_cooling_bath_keeps_its_light_across_a_reload() {
    TestWorld world = Stand();
    Fill(world, 1580f);
    MoltenMetal.SetTemperature(world.World, Ladle(world).Metal!, 900f);
    world.AdvanceBlockEntityTime(1000);
    Assert.Equal(24, Ladle(world).LitGlow);

    world.UnloadChunkAt(LadlePos, true);
    world.LoadChunkAt(LadlePos);

    Assert.Equal(24, Ladle(world).LitGlow);
    Assert.Equal(24, LightOf(world, LadlePos));
  }

  // Fails when the launder's metal gives no light (mutant: the GetLightHsv override of BlockLadleSupport removed), or
  // the light stays when the launder is drawn empty (mutant: the UpdateGlow of BlockEntityLadleSupport.Tick commented out).
  [Fact]
  public void A_launder_lights_its_block_while_it_holds_hot_metal() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    BlockEntityLadleSupport support = Support(world, BlockFacing.WEST);
    FillLaunder(world, 1580f);

    support.Tick();

    Assert.Equal(24, support.LitGlow);
    Assert.Equal(24, LightOf(world, Column(BlockFacing.WEST)));

    support.Launder!.DrainMetal(support.Launder.CellAmount);
    world.Accessor.ClearReceivedCalls();
    support.Tick();
    world.AdvanceHours(GlowHold.Hours + 0.01);
    support.Tick();

    Assert.Equal(0, support.LitGlow);
    Assert.Equal(0, LightOf(world, Column(BlockFacing.WEST)));
    GlowRelightTests.ReceivedRemoval(
      world.Accessor,
      24,
      Column(BlockFacing.WEST)
    );
  }

  // Fails when a reload takes the light a launder last published from its live metal, which a launder just drawn empty still holds,
  // instead of its saved level (mutant: the glow load of FromTreeAttributes removed).
  [Fact]
  public void A_launder_drawn_empty_keeps_its_light_across_a_reload() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    FillLaunder(world, 1580f);
    Support(world, BlockFacing.WEST).Tick();
    Support(world, BlockFacing.WEST).Launder!.DrainMetal(50);
    Support(world, BlockFacing.WEST).Tick();
    Assert.Equal(24, Support(world, BlockFacing.WEST).LitGlow);

    world.UnloadChunkAt(Column(BlockFacing.WEST), true);
    world.LoadChunkAt(Column(BlockFacing.WEST));

    Assert.Equal(24, Support(world, BlockFacing.WEST).LitGlow);
    Assert.Equal(24, LightOf(world, Column(BlockFacing.WEST)));
  }

  // Fails when the nozzle's stream runs with the stopper shut or the bath dry (mutant: BlockEntityLadle.Pour updates
  // the stream only on a pour that moved metal).
  [Fact]
  public void The_nozzle_streams_only_while_metal_moves() {
    TestWorld world = Stand();
    BlockEntityLadle ladle = Ladle(world);
    PlaceStartBelow(world, BlockFacing.EAST);
    Fill(world, 1580f);
    Assert.False(ladle.Pouring);

    OpenStopper(world);
    Assert.True(ladle.Pour(1f) > 0);
    Assert.True(ladle.Pouring);

    Assert.True(world.Player().UseControl(LadlePos.EastCopy(), "stopper"));
    Assert.Equal(0, ladle.Pour(1f));
    Assert.False(ladle.Pouring);

    OpenStopper(world);
    while (ladle.Held > 0) {
      Assert.True(ladle.Pour(1f) > 0);
      (
        (BlockEntityMoltenCanalStart)world.GetBlockEntity(LadlePos.DownCopy())!
      ).DrainMetal(1000);
    }
    Assert.True(ladle.Pouring);
    Assert.Equal(0, ladle.Pour(1f));
    Assert.False(ladle.Pouring);
  }

  // Fails when a stream saved as pouring is drawn again after a reload (mutant: the server branch of
  // BlockEntityLadle.Initialize without its stream reset).
  [Fact]
  public void The_nozzle_does_not_stream_after_a_reload() {
    TestWorld world = Stand();
    PlaceStartBelow(world, BlockFacing.EAST);
    Fill(world, 1580f);
    OpenStopper(world);
    Assert.True(Ladle(world).Pour(1f) > 0);
    Assert.True(Ladle(world).Pouring);

    world.UnloadChunkAt(LadlePos, true);
    world.LoadChunkAt(LadlePos);

    Assert.False(Ladle(world).Pouring);
  }

  // Fails when a launder's lip streams with an empty launder or a full bath (mutants: SettleDrawn updates the
  // stream only on metal drawn; the stream follows the launder's metal and not the units taken).
  [Fact]
  public void A_lip_streams_only_while_the_ladle_draws_the_launder() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    BlockEntityLadleSupport support = Support(world, BlockFacing.WEST);
    BEBehaviorMoltenCell launder = support.Launder!;
    launder.PushMetalRaw(40, Iron, 1600f, world.World);
    Assert.False(support.Pouring);

    support.Tick();
    Assert.True(support.Pouring);
    Ladle(world).Pull();
    Assert.True(support.Pouring);

    support.Tick();
    Assert.False(support.Pouring);

    Fill(world, 1600f, BlockEntityLadle.Capacity);
    launder.PushMetalRaw(40, Iron, 1600f, world.World);
    support.Tick();
    Assert.Equal(40, launder.CellAmount);
    Assert.False(support.Pouring);
  }

  // Fails when only one of two supports on a ladle streams (mutant: Pull walks the first support only).
  [Fact]
  public void Two_supports_stream_into_one_ladle_each_while_its_launder_runs() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    Attach(world, BlockFacing.NORTH);
    BlockEntityLadleSupport west = Support(world, BlockFacing.WEST);
    BlockEntityLadleSupport north = Support(world, BlockFacing.NORTH);
    west.Launder!.PushMetalRaw(20, Iron, 1600f, world.World);
    north.Launder!.PushMetalRaw(20, Iron, 1600f, world.World);

    west.Tick();
    north.Tick();

    Assert.True(west.Pouring);
    Assert.True(north.Pouring);
    Assert.Equal(40, Ladle(world).Units);

    west.Launder.PushMetalRaw(20, Iron, 1600f, world.World);
    west.Tick();
    north.Tick();

    Assert.True(west.Pouring);
    Assert.False(north.Pouring);
  }

  // Fails when a lip keeps streaming once its ladle is gone (mutant: the ladle test of BlockEntityLadleSupport.Tick removed) or after a
  // reload (mutant: the server branch of Initialize without its stream reset).
  [Fact]
  public void A_lip_stops_when_its_ladle_goes_and_when_its_chunk_reloads() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    BlockEntityLadleSupport support = Support(world, BlockFacing.WEST);
    support.Launder!.PushMetalRaw(40, Iron, 1600f, world.World);
    support.Tick();
    Assert.True(support.Pouring);

    world.UnloadChunkAt(Column(BlockFacing.WEST), true);
    world.LoadChunkAt(Column(BlockFacing.WEST));
    Assert.False(Support(world, BlockFacing.WEST).Pouring);

    support = Support(world, BlockFacing.WEST);
    support.Launder!.PushMetalRaw(40, Iron, 1600f, world.World);
    support.Tick();
    Assert.True(support.Pouring);
    world.Unload(LadlePos);
    support.Tick();
    Assert.False(Support(world, BlockFacing.WEST).Pouring);
  }

  // Fails when the launder's surface stops short of the lip's stream box or is narrower than it (mutant: Groove ends at
  // the bed's end, x 30, or takes the old 2-voxel walls narrowed to 1).
  [Fact]
  public void The_launders_surface_covers_the_whole_top_of_the_lips_stream() {
    MoltenSpout lip = LipAt(0f);
    Cuboidf top = StreamRenderer.StreamBox(
      lip.Lip,
      lip.Lip.Y,
      lip.Width,
      lip.Depth,
      0f
    );
    Cuboidf groove = BlockEntityLadleSupport.Groove;

    Assert.Equal(30.75f, groove.X2);
    Assert.True(groove.X1 <= top.X1 && groove.X2 >= top.X2);
    Assert.True(groove.Z1 <= top.Z1 && groove.Z2 >= top.Z2);
    Assert.True(groove.Z2 - groove.Z1 >= top.Z2 - top.Z1);
  }

  // Fails when the lip's stream top is not just under the surface at a fill (mutants: LipSpoutAt keeps the lowest lip; StreamSink 0;
  // SurfaceY drops the 0.05 over the bed; the rise differs from the renderer's 1.49).
  [Theory]
  [InlineData(1, 14.0636f)]
  [InlineData(500, 14.795f)]
  [InlineData(1000, 15.54f)]
  public void The_lips_stream_top_meets_the_surface_at_low_half_and_full_fill(
    int permille,
    float surface
  ) {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    BlockEntityLadleSupport support = Support(world, BlockFacing.WEST);
    BEBehaviorMoltenCell launder = support.Launder!;
    launder.PushMetalRaw(
      Math.Max(1, launder.MaxUnitCapacity * permille / 1000),
      Iron,
      1600f,
      world.World
    );
    float fill = (float)launder.CellAmount / launder.MaxUnitCapacity;

    MoltenSpout lip = LipAt(support);

    float top = BlockEntityLadleSupport.SurfaceY(fill);
    Assert.Equal(surface, top, 0.005f);
    Assert.InRange(top - lip.Lip.Y, 0.02f, 0.04f);
    Assert.True(lip.Lip.Y > 14f);
    Assert.Same(lip, LipAt(support));
  }

  private static MoltenSpout LipAt(float fill) =>
    new BlockEntityLadleSupport().LipSpoutAt(fill);

  private static MoltenSpout LipAt(BlockEntityLadleSupport support) =>
    ((MoltenStream)ReflectionHelpers.GetField(support, "_stream")!).Spout!()!;

  #endregion

  // Fails when a broken ladle leaves its light (mutant: the GlowRelight.Clear call of BlockEntityLadle.OnBlockRemoved
  // removed).
  [Fact]
  public void A_broken_ladle_takes_its_light_out() {
    TestWorld world = Stand();
    Fill(world, 1580f);
    Assert.Equal(24, Ladle(world).LitGlow);
    world.Accessor.ClearReceivedCalls();

    Ladle(world).OnBlockRemoved();

    GlowRelightTests.ReceivedRemoval(world.Accessor, 24, LadlePos);
    Assert.Equal(0, Ladle(world).LitGlow);
  }

  // Fails when a broken launder leaves its light (mutant: the GlowRelight.Clear call of
  // BlockEntityLadleSupport.OnBlockRemoved removed).
  [Fact]
  public void A_broken_launder_takes_its_light_out() {
    TestWorld world = Stand();
    Attach(world, BlockFacing.WEST);
    BlockEntityLadleSupport support = Support(world, BlockFacing.WEST);
    FillLaunder(world, 1580f);
    support.Tick();
    Assert.Equal(24, support.LitGlow);
    world.Accessor.ClearReceivedCalls();

    support.OnBlockRemoved();

    GlowRelightTests.ReceivedRemoval(world.Accessor, 24, support.Pos);
    Assert.Equal(0, support.LitGlow);
  }
}

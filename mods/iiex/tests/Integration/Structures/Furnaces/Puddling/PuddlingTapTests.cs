using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Networks.Molten.Puddles;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Newtonsoft.Json;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling furnace's cinder tap on the hearth's tap control: stopped with fire clay, broken out once
/// the last ball is drawn, running the bath's cinder into the ladle at the spout; the bed's clearing and the shank
/// ladle that takes its cinder.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingTapTests {
  #region Harness

  private const string SandCode = "game:sand-granite";

  private const string FireClayCode = "game:clay-fire";

  internal sealed record Rig(
    BlockEntityPuddlingFurnace Furnace,
    TestWorld World
  ) {
    public PuddlingHearth Bed => Furnace.Hearth;
  }

  /// <summary>A bare puddling furnace facing <paramref name="side"/> on a server, its tap stopped as built, with
  /// the items its bed, its tap and a ladle hand out registered.</summary>
  internal static Rig Stood(string side = "north") {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    BlockEntityPuddlingFurnace furnace = PuddlingBed.Furnace(world, side);
    Register(world);
    world.Initialize(furnace);
    return new Rig(furnace, world);
  }

  /// <summary><see cref="Stood"/> on its whole hearth layout, complete by the machine's own completion.</summary>
  internal static Rig StoodComplete(
    string side = "north",
    BlockPos? anchor = null
  ) {
    BlockEntityPuddlingFurnace furnace = PuddlingBed.Completed(
      out TestWorld world,
      side,
      anchor
    );
    Register(world);
    return new Rig(furnace, world);
  }

  private static void Register(TestWorld world) {
    world.RegisterItem(SandCode);
    world.RegisterItem(FireClayCode);
    world.RegisterItem(SlagItemDefinitions.MoltenCode, 1200f);
    CinderMetal.Register(world);
    world.RegisterItem("game:ingot-iron", 1500f);
    world.RegisterItem("iiex:" + PuddlingToolItemDefinitions.RabbleCode);
    world.RegisterItem("iiex:" + PuddlingToolItemDefinitions.PaddleCode);
    world.RegisterItem("iiex:" + ItemPig.Code);
  }

  internal static BlockEntityShankLadle StandLadle(
    Rig rig,
    string daub = "dried"
  ) {
    var ladle = new BlockEntityShankLadle {
      Pos = rig.Furnace.ReceiverPos.Copy(),
    };
    ladle.Block = TestBlocks.Configure(
      new Block(),
      $"iiex:molten-shankladle-riveted-{daub}-n",
      902,
      ("construction", "riveted"),
      ("daub", daub),
      ("side", "n")
    );
    rig.World.Place(ladle.Pos, ladle.Block, ladle);
    rig.World.Attach(ladle);
    return ladle;
  }

  private static ItemStack Held(Rig rig, string path, int count = 1) =>
    new(rig.World.RegisterItem("iiex:" + path), count);

  /// <summary>Charges, melts down and works the bath until only the cinder is left: every ball gathered and drawn.</summary>
  internal static void WorkedOut(PuddlingHearth bed) {
    Assert.True(bed.TryFettle());
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        Assert.True(bed.TryChargePig(row));
    Assert.True(bed.MeltDown(1f));
    PuddlingBoil.ToNature(bed);
    while (bed.BallsRemaining > 0) {
      Assert.True(bed.TryRabble());
      Assert.True(bed.TryDrawBall());
    }
  }

  internal static IServerPlayer Player(ItemStack? held = null) {
    var slot = new DummySlot(held);
    var player = Substitute.For<IServerPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    entity.RightHandItemSlot.Returns(slot);
    player.Entity.Returns(entity);
    player.InventoryManager.ActiveHotbarSlot.Returns(slot);
    player.WorldData.CurrentGameMode.Returns(EnumGameMode.Survival);
    return player;
  }

  /// <summary>Clicks the tap's control, or <paramref name="box"/> when given (null is the principal's body),
  /// with <paramref name="player"/>'s hand.</summary>
  private static bool Click(
    Rig rig,
    IPlayer player,
    string? box = BlockPuddlingHearth.TapControl
  ) =>
    rig.Furnace.Block.OnBlockInteractStart(
      rig.World.World,
      player,
      new BlockSelection {
        Position = rig.Furnace.Pos.Copy(),
        SelectionBoxId = box,
      }
    );

  internal static bool ClickRabble(Rig rig) =>
    Click(rig, Player(Held(rig, PuddlingToolItemDefinitions.RabbleCode)));

  private static void AssertRefused(Rig rig, string error) {
    IServerPlayer player = Player(
      Held(rig, PuddlingToolItemDefinitions.RabbleCode)
    );

    Assert.True(Click(rig, player));

    Assert.True(rig.Furnace.IsPlugged);
    player.Received(1).SendIngameError(error);
  }

  private static ItemStack Sand(Rig rig, int count) =>
    new(rig.World.World.GetItem(new AssetLocation(SandCode))!, count);

  private static ItemStack Clay(Rig rig, int count) =>
    new(rig.World.World.GetItem(new AssetLocation(FireClayCode))!, count);

  private static ItemStack Cinder(Rig rig, int units, bool tagged = true) {
    ItemStack stack = MoltenMetal.CreateStack(
      rig.World.World,
      tagged ? CinderMetal.Code : SlagItemDefinitions.MoltenCode,
      300f
    )!;
    stack.StackSize = units;
    return stack;
  }

  /// <summary>A melted charge cut to one whole ball and every ball drawn: the bath holds no cinder.</summary>
  private static void WorkedOutWithoutCinder(BlockEntityPuddlingFurnace furnace) {
    PuddlingHearth bed = furnace.Hearth;
    Assert.True(bed.TryFettle());
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        Assert.True(bed.TryChargePig(row));
    Assert.True(bed.MeltDown(1f));
    PuddlingBoil.ToNature(bed);
    var tree = new TreeAttribute();
    furnace.ToTreeAttributes(tree);
    tree.SetInt("meltedUnits", 2 * WroughtBallItemDefinitions.BallUnits);
    tree.SetInt("cinderRun", PuddlingHearthLayout.HeatCinderUnits);
    furnace.FromTreeAttributes(tree, furnace.Api.World);
    while (bed.BallsRemaining > 0) {
      Assert.True(bed.TryRabble());
      Assert.True(bed.TryDrawBall());
    }
  }

  /// <summary>Clicks the bed control with <paramref name="player"/>'s hand.</summary>
  internal static bool ClickBed(Rig rig, IPlayer player) =>
    ((IFillerInteractionTarget)rig.Furnace.Block).OnFillerInteractStart(
      rig.World.World,
      player,
      new BlockSelection {
        Position = rig.Furnace.Pos.Copy(),
        SelectionBoxId = BlockPuddlingHearth.BedControl,
      },
      rig.Furnace.BedCell
    );

  internal static Shape HearthShape() =>
    JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "furnace",
          "puddlinghearth.json"
        )
      )
    )!;

  /// <summary>The texture keys of every face drawn under <paramref name="root"/>, its own included.</summary>
  private static HashSet<string> TexturesUnder(Shape shape, string root) {
    var found = new HashSet<string>();
    void Walk(IEnumerable<ShapeElement>? elements, bool inside) {
      foreach (ShapeElement el in elements ?? []) {
        bool here = inside || el.Name == root;
        if (here && HasSize(el))
          foreach (ShapeElementFace? face in el.FacesResolved ?? [])
            if (face is { Enabled: true })
              found.Add(face.Texture.TrimStart('#'));
        Walk(el.Children, here);
      }
    }
    Walk(shape.Elements, false);
    return found;
  }

  // The group elements are points with faces; they draw nothing.
  private static bool HasSize(ShapeElement el) => !el.From.SequenceEqual(el.To);

  private static bool Draws(Shape shape, string name) =>
    ExShapeElements.AllPaths(shape).Contains(name);

  #endregion

  #region The plug

  // Fails when the clay check is ignored: any held stack stops the tap, or sand still does.
  [Fact]
  public void Fire_clay_stops_the_tap_and_costs_the_plug_count() {
    Rig rig = Stood();
    rig.Furnace.SetPlugged(false);

    foreach (
      ItemStack wrong in new[]
      {
        new ItemStack(
          rig.World.World.GetItem(new AssetLocation("game:ingot-iron"))!,
          IiexValues.TapPlugClayCost
        ),
        Sand(rig, IiexValues.TapPlugClayCost),
      }
    ) {
      IServerPlayer refused = Player(wrong);
      Click(rig, refused);
      Assert.False(rig.Furnace.IsPlugged);
      Assert.Equal(
        IiexValues.TapPlugClayCost,
        refused.InventoryManager.ActiveHotbarSlot.StackSize
      );
    }

    IServerPlayer player = Player(Clay(rig, IiexValues.TapPlugClayCost + 3));
    Assert.True(Click(rig, player));

    Assert.True(rig.Furnace.IsPlugged);
    Assert.Equal(3, player.InventoryManager.ActiveHotbarSlot.StackSize);
  }

  // Fails when the count is not checked (mutant: the guard dropped): a short stack stops the tap, or goes
  // unanswered (mutant: the error dropped).
  [Fact]
  public void Too_little_clay_leaves_the_tap_open_and_says_so() {
    Rig rig = Stood();
    rig.Furnace.SetPlugged(false);
    int few = IiexValues.TapPlugClayCost - 1;
    IServerPlayer player = Player(Clay(rig, few));

    Click(rig, player);

    Assert.False(rig.Furnace.IsPlugged);
    Assert.Equal(few, player.InventoryManager.ActiveHotbarSlot.StackSize);
    player.Received(1).SendIngameError("iiex-tapnotenoughclay");
  }

  // Fails when creative play consumes the clay.
  [Fact]
  public void A_creative_player_keeps_the_clay() {
    Rig rig = Stood();
    rig.Furnace.SetPlugged(false);
    IServerPlayer player = Player(Clay(rig, IiexValues.TapPlugClayCost));
    player.WorldData.CurrentGameMode.Returns(EnumGameMode.Creative);

    Click(rig, player);

    Assert.True(rig.Furnace.IsPlugged);
    Assert.Equal(
      IiexValues.TapPlugClayCost,
      player.InventoryManager.ActiveHotbarSlot.StackSize
    );
  }

  // Fails when the tap is routed by the principal cell and not its control id: clay on the body box stops it.
  [Fact]
  public void Clay_on_the_principals_body_box_does_not_stop_the_tap() {
    Rig rig = Stood();
    rig.Furnace.SetPlugged(false);
    IServerPlayer player = Player(Clay(rig, IiexValues.TapPlugClayCost));

    Click(rig, player, box: null);

    Assert.False(rig.Furnace.IsPlugged);
    Assert.Equal(
      IiexValues.TapPlugClayCost,
      player.InventoryManager.ActiveHotbarSlot.StackSize
    );
  }

  // Fails when the plug is drawn in another material than the other taps' fire clay.
  [Fact]
  public void The_drawn_plug_is_fire_clay() {
    Rig rig = Stood();
    Shape drawn = rig.Furnace.DrawnShape(HearthShape());

    List<string> textures = [];
    void Walk(IEnumerable<ShapeElement>? els, bool inside) {
      foreach (ShapeElement el in els ?? []) {
        bool in_ = inside || el.Name == PuddlingHearthLayout.ClayPlugElement;
        if (in_)
          textures.AddRange(
            el.FacesResolved.Where(f => f != null).Select(f => f.Texture)
          );
        Walk(el.Children, in_);
      }
    }
    Walk(drawn.Elements, false);

    Assert.NotEmpty(textures);
    Assert.All(textures, t => Assert.Equal("fireclay", t.TrimStart('#')));
  }

  #endregion

  #region Breaking it out

  // Fails when a bare hand breaks the plug out (mutant: the empty hand takes the rabble's branch), or the refusal
  // line is dropped (mutant: no SendIngameError for the bare hand).
  [Fact]
  public void Bare_hand_is_refused_at_the_clay_plug() {
    Rig rig = Stood();
    WorkedOut(rig.Bed);
    StandLadle(rig);
    IServerPlayer player = Player();

    Assert.True(Click(rig, player));

    Assert.True(rig.Furnace.IsPlugged);
    player.Received(1).SendIngameError("iiex-tap-plugneedsrabble");
  }

  // Fails when the rabble's click leaves a ready tap stopped (mutant: SetPlugged(false) skipped).
  [Fact]
  public void Clay_plug_breaks_out_with_the_rabble() {
    Rig rig = Stood();
    WorkedOut(rig.Bed);
    StandLadle(rig);

    Assert.Null(rig.Furnace.BreakOutRefusal());
    Assert.True(ClickRabble(rig));

    Assert.False(rig.Furnace.IsPlugged);
    Assert.True(rig.Bed.TapOpen);
  }

  // Fails when the tap refuses with no ladle in front: the plug cannot be broken out and the cinder never runs.
  [Fact]
  public void Tap_with_no_ladle_breaks_out() {
    Rig rig = Stood();
    WorkedOut(rig.Bed);

    Assert.Null(rig.Furnace.BreakOutRefusal());
    Assert.True(ClickRabble(rig));

    Assert.False(rig.Furnace.IsPlugged);
  }

  // Fails when the wet check is dropped: the wet ladle's own refusal then answers with iiex-puddlingtap-noroom.
  [Fact]
  public void Tap_refuses_a_wet_ladle() {
    Rig rig = Stood();
    WorkedOut(rig.Bed);
    StandLadle(rig, "wet");

    AssertRefused(rig, "iiex-ladlewet");
  }

  // Fails when BreakOutRefusal is skipped for the rabble: a ball still on the bed is cast out with the cinder.
  [Fact]
  public void Tap_with_a_ball_left_refuses_the_rabble() {
    Rig rig = Stood();
    WorkedOutLeavingABall(rig.Bed);
    StandLadle(rig);

    Assert.Equal(TapReadiness.BallStands, rig.Bed.TapState);
    AssertRefused(rig, "iiex-puddlingtap-ballstands");
  }

  private static void WorkedOutLeavingABall(PuddlingHearth bed) {
    Assert.True(bed.TryFettle());
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        Assert.True(bed.TryChargePig(row));
    Assert.True(bed.MeltDown(1f));
    PuddlingBoil.ToNature(bed);
    while (bed.BallsRemaining > 0)
      Assert.True(bed.TryRabble());
    for (int i = 1; i < bed.BallsOnBed; i++)
      Assert.True(bed.TryDrawBall());
  }

  // Fails when the frozen check is dropped: a set bath is run off like a molten one.
  [Fact]
  public void Tap_refuses_a_frozen_bath() {
    Rig rig = Stood();
    WorkedOut(rig.Bed);
    StandLadle(rig);
    rig.Bed.FreezeBath();

    Assert.Equal(TapReadiness.Frozen, rig.Bed.TapState);
    AssertRefused(rig, "iiex-puddlingtap-frozen");
  }

  // Fails when the bath check is dropped: a bare bed opens the tap and runs nothing.
  [Fact]
  public void Tap_refuses_a_bare_bed() {
    Rig rig = Stood();
    StandLadle(rig);

    AssertRefused(rig, "iiex-puddlingtap-nobath");
  }

  // Fails when the balls-left check is dropped: the tap runs off a bath that still holds balls.
  [Fact]
  public void Tap_refuses_while_the_bath_still_holds_balls() {
    Rig rig = Stood();
    rig.Bed.TryFettle();
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        rig.Bed.TryChargePig(row);
    rig.Bed.MeltDown(1f);
    PuddlingBoil.ToNature(rig.Bed);
    StandLadle(rig);

    AssertRefused(rig, "iiex-puddlingtap-ballsleft");
  }

  // Fails when TapState drops the Boiling case: a bath still boiling reads Ready and the tap opens.
  [Fact]
  public void Tap_refuses_a_boiling_bath() {
    Rig rig = Stood();
    rig.Bed.TryFettle();
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        rig.Bed.TryChargePig(row);
    rig.Bed.MeltDown(1f);
    StandLadle(rig);

    Assert.Equal(TapReadiness.Boiling, rig.Bed.TapState);
    AssertRefused(rig, "iiex-puddlingtap-boiling");
  }

  // Fails when the room check is dropped to what the ladle fits: the bath runs off part of its cinder.
  [Fact]
  public void Tap_refuses_a_ladle_without_room() {
    Rig rig = Stood();
    WorkedOut(rig.Bed);
    BlockEntityShankLadle ladle = StandLadle(rig);
    ladle.MetalContent = Cinder(rig, 1);
    ladle.CurrentUnitAmount = ladle.MaxUnitAmount - rig.Bed.CinderUnits + 1;

    AssertRefused(rig, "iiex-puddlingtap-noroom");
  }

  // Fails when the receive check is dropped: the cinder runs onto another metal in the ladle.
  [Fact]
  public void Tap_refuses_a_ladle_holding_another_metal() {
    Rig rig = Stood();
    WorkedOut(rig.Bed);
    BlockEntityShankLadle ladle = StandLadle(rig);
    int iron = 10;
    ladle.BeginFill(new Vec3d(0.5, 0.5, 0.5));
    ladle.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(rig.World.World, "game:ingot-iron", 1400f)!,
      ref iron,
      1400f
    );
    Assert.Equal(10, ladle.CurrentUnitAmount);

    AssertRefused(rig, "iiex-puddlingtap-noroom");
  }

  // Fails when the ladle's attribute comparison is code-only: a ladle of blast slag takes the tap's cinder.
  [Fact]
  public void Tap_refuses_a_ladle_holding_plain_slag() {
    Rig rig = Stood();
    WorkedOut(rig.Bed);
    BlockEntityShankLadle ladle = StandLadle(rig);
    ladle.MetalContent = Cinder(rig, 10, tagged: false);
    ladle.CurrentUnitAmount = 10;

    AssertRefused(rig, "iiex-puddlingtap-noroom");
  }

  // Fails when ReceiverPos turns the offset the wrong way or takes another step: the spout reaches a wall cell or
  // the bed's side, not the cell in front of the tap.
  [Theory]
  [InlineData("north", 0, 1)]
  [InlineData("east", -1, 0)]
  [InlineData("south", 0, -1)]
  [InlineData("west", 1, 0)]
  public void The_receiver_is_the_cell_in_front_of_the_wall(
    string side,
    int dx,
    int dz
  ) {
    Rig rig = Stood(side);
    BlockPos pos = rig.Furnace.Pos;
    BlockPos bed = rig.Furnace.BedCell;

    Assert.Equal(pos.AddCopy(dx, 0, dz), rig.Furnace.ReceiverPos);
    Assert.True(
      (bed.X - pos.X) * dx + (bed.Z - pos.Z) * dz < 0,
      $"bed {bed} receiver {rig.Furnace.ReceiverPos}"
    );
  }

  // Fails when BreakOutRefusal asks a ladle of a bath with no cinder: the only way to clear the bed is refused.
  [Fact]
  public void A_bath_with_no_cinder_is_cleared_with_no_ladle_and_nothing_poured() {
    Rig rig = Stood();
    WorkedOutWithoutCinder(rig.Furnace);
    Assert.Equal(0, rig.Bed.CinderUnits);
    Assert.True(rig.Bed.HasBath);

    Assert.Null(rig.Furnace.BreakOutRefusal());
    Assert.True(ClickRabble(rig));
    int run = rig.Furnace.RunTap(1f);

    Assert.Equal(0, run);
    Assert.False(rig.Bed.HasBath);
    Assert.False(rig.Furnace.IsPlugged);
  }

  #endregion

  #region Running

  // Fails when the run is taken from the whole bath: the full charge's PigCount x 75 units run, not its cinder.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void A_full_charge_runs_its_cinder_into_the_ladle(string side) {
    Rig rig = Stood(side);
    WorkedOut(rig.Bed);
    BlockEntityShankLadle ladle = StandLadle(rig);
    Assert.Equal(PuddlingHearthLayout.HeatCinderUnits, rig.Bed.CinderUnits);

    Assert.True(ClickRabble(rig));
    int run = rig.Furnace.RunTap(60f);

    Assert.Equal(PuddlingHearthLayout.HeatCinderUnits, run);
    Assert.Equal(PuddlingHearthLayout.HeatCinderUnits, ladle.CurrentUnitAmount);
    Assert.True(
      ladle.MetalContent!.Collectible.Code.ToString() == CinderMetal.Code
    );
    Assert.Equal(0, rig.Bed.PigCount);
    Assert.False(rig.Bed.HasBath);
    Assert.False(rig.Furnace.IsPlugged);
  }

  // Fails when the run is not capped at the canal's speed: a second of tap runs the whole heat.
  [Fact]
  public void The_cinder_runs_at_the_canal_speed_and_the_bed_keeps_the_rest_until_it_is_gone() {
    Rig rig = Stood();
    WorkedOut(rig.Bed);
    BlockEntityShankLadle ladle = StandLadle(rig);
    Assert.True(ClickRabble(rig));

    int first = rig.Furnace.RunTap(1f);

    Assert.Equal((int)IiexValues.CanalDefaultDrainSpeed, first);
    Assert.Equal(
      PuddlingHearthLayout.HeatCinderUnits - first,
      rig.Bed.CinderUnits
    );
    Assert.True(rig.Bed.HasBath);
    Assert.Equal(first, ladle.CurrentUnitAmount);
  }

  private static BlockEntityMoltenPuddle? PuddleAt(Rig rig, BlockPos pos) =>
    rig.World.Accessor.GetBlockEntity(pos) as BlockEntityMoltenPuddle;

  private static void LayFloorInFront(Rig rig) {
    SpillRig.Register(rig.World);
    rig.World.Place(
      rig.Furnace.ReceiverPos.DownCopy(),
      SpillRig.CastFloor(961)
    );
  }

  // Fails when an open tap with no ladle runs nothing, or runs less than the heat's cinder: no puddle or heap of its amount lies on the floor in front.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void With_no_ladle_the_cinder_runs_to_a_heap_on_the_floor_in_front(
    string side
  ) {
    Rig rig = Stood(side);
    LayFloorInFront(rig);
    WorkedOut(rig.Bed);
    Assert.True(ClickRabble(rig));
    BlockPos front = rig.Furnace.ReceiverPos;

    int run = rig.Furnace.RunTap(60f);

    Assert.Equal(PuddlingHearthLayout.HeatCinderUnits, run);
    Assert.IsType<BlockMoltenPuddle>(rig.World.GetBlock(front));
    Assert.Equal(
      PuddlingHearthLayout.HeatCinderUnits,
      PuddleAt(rig, front)!.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount
    );
    Assert.Equal(0, rig.Bed.CinderUnits);
    Assert.False(rig.Bed.HasBath);
  }

  // Fails when the uid is lost between the click and the fire of the cinder on a wooden floor (mutants:
  // BlockPuddlingHearth opens for nobody; the furnace's floor spill passes nobody).
  [Fact]
  public void Cinder_let_out_with_the_rabble_burns_in_the_clickers_name() {
    Rig rig = Stood();
    SpillRig.LayPlanks(rig.World, rig.Furnace.ReceiverPos);
    WorkedOut(rig.Bed);
    IServerPlayer opener = Player(
      Held(rig, PuddlingToolItemDefinitions.RabbleCode)
    );
    opener.PlayerUID.Returns("opener");

    Assert.True(Click(rig, opener));
    rig.Furnace.RunTap(60f);

    Assert.Equal(
      "opener",
      SpillRig.FireStarter(rig.World, rig.Furnace.ReceiverPos)
    );
  }

  // Fails when the bed is emptied though no floor took the cinder: it is spent over a drop with nothing under it.
  [Fact]
  public void With_no_ladle_and_no_floor_the_bed_keeps_its_cinder() {
    Rig rig = Stood();
    SpillRig.Register(rig.World);
    WorkedOut(rig.Bed);
    Assert.True(ClickRabble(rig));

    Assert.Equal(0, rig.Furnace.RunTap(60f));

    Assert.Equal(PuddlingHearthLayout.HeatCinderUnits, rig.Bed.CinderUnits);
  }

  // Fails when a stopped tap runs: the cinder leaves the bath through the plug.
  [Fact]
  public void A_stopped_tap_runs_nothing() {
    Rig rig = Stood();
    WorkedOut(rig.Bed);
    BlockEntityShankLadle ladle = StandLadle(rig);

    Assert.Equal(0, rig.Furnace.RunTap(60f));
    Assert.Equal(0, ladle.CurrentUnitAmount);
    Assert.Equal(PuddlingHearthLayout.HeatCinderUnits, rig.Bed.CinderUnits);
  }

  // Fails when the hearth registers no server tick for the tap: an open tap never runs.
  [Fact]
  public void The_server_tick_runs_the_open_tap() {
    Rig rig = Stood();
    WorkedOut(rig.Bed);
    BlockEntityShankLadle ladle = StandLadle(rig);
    Assert.True(ClickRabble(rig));
    ReflectionHelpers.SetProperty(rig.Furnace, "_internalTemp", 2000f);

    rig.World.FireBlockEntityTicks(1f);

    Assert.Equal(
      (int)IiexValues.CanalDefaultDrainSpeed,
      ladle.CurrentUnitAmount
    );
  }

  // Fails when the tap runs a heat's cinder at 25 u (HeatCinderUnits) or the run is not the spent fettling.
  [Fact]
  public void Tap_runs_the_heats_75_units_into_the_ladle() {
    Rig rig = Stood();
    WorkedOut(rig.Bed);
    BlockEntityShankLadle ladle = StandLadle(rig);
    Assert.True(ClickRabble(rig));

    int run = rig.Furnace.RunTap(60f);

    Assert.Equal(75, run);
    Assert.Equal(75, ladle.CurrentUnitAmount);
    Assert.False(rig.Bed.HasBath);
  }

  /// <summary>Charges <paramref name="pigs"/> pigs, melts them and gathers every ball.</summary>
  private static void WorkedOutHeat(PuddlingHearth bed, int pigs) {
    Assert.True(bed.TryFettle());
    for (int n = 0; n < pigs; n++)
      Assert.True(bed.TryChargePig(n % PuddlingHearthLayout.Rows));
    Assert.True(bed.MeltDown(1f));
    PuddlingBoil.ToNature(bed);
    while (bed.BallsRemaining > 0) {
      Assert.True(bed.TryRabble());
      Assert.True(bed.TryDrawBall());
    }
  }

  // Fails when the remainder is left out of the cinder: 75 u run, not the 25 u of the short charge with it.
  [Fact]
  public void Short_heat_of_three_pigs_gives_four_balls_and_one_tap_cinder() {
    Rig rig = Stood();
    WorkedOutHeat(rig.Bed, 3);
    Assert.Equal(3 * ItemPig.PigUnits, rig.Bed.BathUnits);
    BlockEntityShankLadle ladle = StandLadle(rig);
    Assert.True(ClickRabble(rig));

    int run = rig.Furnace.RunTap(60f);

    Assert.Equal(100, run);
    Assert.Equal(100, ladle.CurrentUnitAmount);
    ItemStack? cinder = ladle.ChiselOut();
    Assert.Equal(1, cinder!.StackSize);
    Assert.Equal(0, rig.Bed.PigCount);
    Assert.False(rig.Bed.HasBath);
  }

  // Fails when the under-ball remainder of a chunk charge returns as a ball: 4 balls gather, not 3.
  [Fact]
  public void Chunk_remainder_runs_off_with_the_cinder() {
    Rig rig = Stood();
    Assert.True(rig.Bed.TryFettle());
    for (int n = 0; n < 7; n++)
      Assert.True(rig.Bed.TryChargeChunk(n % PuddlingHearthLayout.Rows));
    Assert.True(rig.Bed.MeltDown(1f));
    PuddlingBoil.ToNature(rig.Bed);
    Assert.Equal(175, rig.Bed.BathUnits);
    int gathered = 0;
    while (rig.Bed.TryRabble()) {
      gathered++;
      Assert.True(rig.Bed.TryDrawBall());
    }
    Assert.Equal(3, gathered);
    BlockEntityShankLadle ladle = StandLadle(rig);
    Assert.True(ClickRabble(rig));

    int run = rig.Furnace.RunTap(60f);

    Assert.Equal(100, run);
    Assert.Equal(1, ladle.ChiselOut()!.StackSize);
  }

  #endregion

  #region The bed

  // Fails when the open check is dropped: the bed is fettled for a new heat while the tap still runs.
  [Fact]
  public void An_open_tap_refuses_fettle() {
    Rig rig = Stood();
    rig.Furnace.SetPlugged(false);

    Assert.False(rig.Bed.TryFettle());
    Assert.True(rig.Bed.NeedsFettle);

    rig.Furnace.SetPlugged(true);
    Assert.True(rig.Bed.TryFettle());
  }

  // Fails when cinderRun is not saved: the reloaded bath holds the cinder the tap already ran.
  [Fact]
  public void The_cinder_run_survives_a_tree_round_trip() {
    Rig rig = Stood();
    WorkedOut(rig.Bed);
    StandLadle(rig);
    Assert.True(ClickRabble(rig));
    int run = rig.Furnace.RunTap(1f);
    Assert.InRange(run, 1, PuddlingHearthLayout.HeatCinderUnits - 1);

    var tree = new TreeAttribute();
    rig.Furnace.ToTreeAttributes(tree);
    Rig other = Stood();
    other.Furnace.FromTreeAttributes(tree, other.World.World);

    Assert.Equal(
      PuddlingHearthLayout.HeatCinderUnits - run,
      other.Bed.CinderUnits
    );
  }

  // Fails when the open tap's state is not saved: an open tap reloads stopped, and a stopped one reloads open.
  [Fact]
  public void The_tap_state_survives_a_tree_round_trip() {
    Rig open = Stood();
    open.Furnace.SetPlugged(false);
    var openTree = new TreeAttribute();
    open.Furnace.ToTreeAttributes(openTree);
    Rig stopped = Stood();
    stopped.Furnace.FromTreeAttributes(openTree, stopped.World.World);
    Assert.False(stopped.Furnace.IsPlugged);

    var stoppedTree = new TreeAttribute();
    Stood().Furnace.ToTreeAttributes(stoppedTree);
    open.Furnace.FromTreeAttributes(stoppedTree, open.World.World);
    Assert.True(open.Furnace.IsPlugged);
  }

  // Fails when the click path picks the wrong refusal: an open tap answers with the live-bath code.
  [Fact]
  public void Fettle_on_a_bed_with_an_open_tap_answers_tapopen() {
    Rig rig = Stood();
    rig.Furnace.ToggleMain();
    rig.Furnace.SetPlugged(false);
    IServerPlayer player = Player(
      Held(rig, FettleItemDefinitions.Code, FettleItemDefinitions.PerBed)
    );

    Assert.True(ClickBed(rig, player));

    player.Received(1).SendIngameError("iiex-hearth-tapopen");
    Assert.True(rig.Bed.NeedsFettle);
  }

  // Fails when a short stack on a fettled bed answers fettlefew: the bed is already fettled, whatever the stack.
  [Fact]
  public void A_short_fettle_stack_on_a_fettled_bed_answers_fettled() {
    Rig rig = Stood();
    rig.Furnace.ToggleMain();
    Assert.True(rig.Bed.TryFettle());
    IServerPlayer player = Player(
      Held(rig, FettleItemDefinitions.Code, FettleItemDefinitions.PerBed - 1)
    );

    Assert.True(ClickBed(rig, player));

    player.Received(1).SendIngameError("iiex-hearth-fettled");
  }

  // Fails when the refusal of a heat under way is the fettled bed's line (mutant: the MeltProgress branch dropped):
  // a bed whose charge has begun to melt is fettled too, and its click must say the heat is why.
  [Fact]
  public void Fettle_on_a_bed_with_a_heat_under_way_answers_fettleheat() {
    Rig rig = LaidBed();
    rig.Furnace.ToggleMain();
    rig.Bed.MeltDown(0.5f);
    Assert.True(rig.Bed.MeltProgress > 0f && !rig.Bed.HasBath);
    IServerPlayer player = Player(
      Held(rig, FettleItemDefinitions.Code, FettleItemDefinitions.PerBed)
    );

    Assert.True(ClickBed(rig, player));

    player.Received(1).SendIngameError("iiex-hearth-fettleheat");
  }

  // Fails when a fettled bed with its tap open answers tapopen (mutant: the fettled branch after the tap's): the
  // bed is fettled already, which is the truth the click has to give.
  [Fact]
  public void Fettle_on_a_fettled_bed_with_an_open_tap_answers_fettled() {
    Rig rig = Stood();
    rig.Furnace.ToggleMain();
    Assert.True(rig.Bed.TryFettle());
    rig.Furnace.SetPlugged(false);
    IServerPlayer player = Player(
      Held(rig, FettleItemDefinitions.Code, FettleItemDefinitions.PerBed)
    );

    Assert.True(ClickBed(rig, player));

    player.Received(1).SendIngameError("iiex-hearth-fettled");
  }

  #endregion

  #region Verbs and readout

  // Fails when the tap cell shows the door's or the bed's verbs, or the stop verb does not follow the open tap.
  [Fact]
  public void The_tap_cell_offers_breakout_while_stopped_and_clay_while_open() {
    Rig rig = StoodComplete();
    WorkedOut(rig.Bed);
    StandLadle(rig);
    var selection = new BlockSelection {
      Position = rig.Furnace.Pos.Copy(),
      SelectionBoxId = BlockPuddlingHearth.TapControl,
    };

    WorldInteraction[] stopped =
      rig.Furnace.Block.GetPlacedBlockInteractionHelp(
        rig.World.World,
        selection,
        null!
      );
    rig.Furnace.SetPlugged(false);
    WorldInteraction[] open = rig.Furnace.Block.GetPlacedBlockInteractionHelp(
      rig.World.World,
      selection,
      null!
    );

    Assert.Equal(
      [IiexLang.BlockhelpPuddlingtapBreakout],
      stopped.Select(w => w.ActionLangCode)
    );
    Assert.Equal(
      [IiexLang.BlockhelpPuddlingtapStop],
      open.Select(w => w.ActionLangCode)
    );
    ItemStack shown = Assert.Single(Assert.Single(open).Itemstacks);
    Assert.Equal(FireClayCode, shown.Collectible.Code.ToString());
    Assert.Equal(IiexValues.TapPlugClayCost, shown.StackSize);
  }

  // Fails when the breakout line stands over a bed that is not worked out.
  [Fact]
  public void The_breakout_line_waits_for_a_bath_the_tap_can_run() {
    Rig rig = StoodComplete();
    var selection = new BlockSelection {
      Position = rig.Furnace.Pos.Copy(),
      SelectionBoxId = BlockPuddlingHearth.TapControl,
    };
    string[] Help() =>
      [
        .. rig
          .Furnace.Block.GetPlacedBlockInteractionHelp(
            rig.World.World,
            selection,
            null!
          )
          .Select(w => w.ActionLangCode),
      ];

    Assert.Empty(Help());
    WorkedOut(rig.Bed);
    Assert.Equal([IiexLang.BlockhelpPuddlingtapBreakout], Help());
  }

  #endregion

  #region The drawing

  // Fails when the canal is drawn in a fixed texture (mutant: CanalTexture returns the fettle key): a bare bed's
  // canal reads as fettling.
  [Fact]
  public void CinderTap_DrawsBedMaterial() {
    Rig rig = Stood();
    Shape shape = HearthShape();

    HashSet<string> bare = TexturesUnder(
      rig.Furnace.DrawnShape(shape),
      PuddlingHearthLayout.TapCanalElement
    );
    Assert.True(rig.Bed.TryFettle());
    HashSet<string> fettled = TexturesUnder(
      rig.Furnace.DrawnShape(shape),
      PuddlingHearthLayout.TapCanalElement
    );

    Assert.Equal([PuddlingHearthLayout.SoleTexture], bare);
    Assert.Equal([PuddlingHearthLayout.FettleTexture], fettled);
  }

  /// <summary>Sets the chamber to <paramref name="t"/> and soaks the charge to it.</summary>
  internal static void Heat(Rig rig, float t) {
    ReflectionHelpers.SetProperty(rig.Furnace, "_internalTemp", t);
    rig.Furnace.SourceShape = HearthShape();
    rig.Bed.Soak(1000f);
  }

  private static Rig LaidBed(bool pig = true, bool chunk = false) {
    Rig rig = Stood();
    Assert.True(rig.Bed.TryFettle());
    if (pig)
      Assert.True(rig.Bed.TryChargePig(0));
    if (chunk)
      Assert.True(rig.Bed.TryChargeChunk(1));
    return rig;
  }

  /// <summary>The Glow values of the enabled faces under the group at <paramref name="group"/>, top-level or a '/' path.</summary>
  private static HashSet<int> GlowsUnder(Shape shape, string group) {
    var found = new HashSet<int>();
    void Walk(IEnumerable<ShapeElement>? elements) {
      foreach (ShapeElement el in elements ?? []) {
        foreach (
          ShapeElementFace? face in HasSize(el) ? el.FacesResolved ?? [] : []
        )
          if (face is { Enabled: true })
            found.Add(face.Glow);
        Walk(el.Children);
      }
    }
    IEnumerable<ShapeElement>? at = shape.Elements;
    string[] path = group.Split('/');
    for (int i = 0; i < path.Length; i++) {
      at = at?.Where(e => e.Name == path[i]).ToList();
      if (i < path.Length - 1)
        at = at?.SelectMany(e => e.Children ?? []).ToList();
    }
    Walk(at);
    return found;
  }

  // Fails when MeshKey leaves out the heat band (mutant: MeshKey without "|g" + HeatKey): a laid bed keeps its
  // cold mesh across 600 C.
  [Fact]
  public void A_band_crossing_rekeys_a_laid_bed() {
    Rig rig = LaidBed();
    Heat(rig, 640f);
    string warm = rig.Furnace.MeshKey;
    Heat(rig, 660f);

    Assert.NotEqual(warm, rig.Furnace.MeshKey);
  }

  // Fails when the key follows the exact temperature (mutant: HeatShape.Key of HeatOf in place of its band):
  // every degree rebuilds the mesh.
  [Fact]
  public void Heat_within_a_band_keeps_the_key() {
    Rig rig = LaidBed();
    Heat(rig, 610f);
    string low = rig.Furnace.MeshKey;
    Heat(rig, 640f);

    Assert.Equal(low, rig.Furnace.MeshKey);
  }

  // Fails when a bed with nothing glowing keys the heat (mutant: the Stage groups declared in heatGlow): a bare
  // bed rebuilds its mesh as the chamber heats.
  [Fact]
  public void A_bare_bed_keys_no_heat() {
    Rig rig = Stood();
    Heat(rig, 300f);
    string cold = rig.Furnace.MeshKey;
    Heat(rig, 1200f);

    Assert.Equal(cold, rig.Furnace.MeshKey);
  }

  // Fails when the declaration drops "Fettle" (the fettle stays dull) or every drawn top-level element glows (the
  // stages glow).
  [Fact]
  public void A_hot_bed_glows_its_pigs_chunks_and_fettle() {
    Rig rig = LaidBed(chunk: true);
    Heat(rig, 1100f);
    Shape source = HearthShape();
    Shape drawn = rig.Furnace.DrawnShape(source);

    Assert.Equal([255], GlowsUnder(drawn, "Pigs"));
    Assert.Equal([255], GlowsUnder(drawn, "Chunks"));
    Assert.Equal([255], GlowsUnder(drawn, "Fettle"));
    Assert.Equal(GlowsUnder(source, "Stage0"), GlowsUnder(drawn, "Stage0"));
  }

  // Fails when the declaration drops "TapCanal", when HeatOf has no TapCanal case (the canal takes the chamber's
  // 300 C beside fettling at 1100 C), or when a bare sole glows.
  [Fact]
  public void The_tap_canal_glows_and_skins_with_the_fettling() {
    Rig rig = LaidBed();
    Heat(rig, 1100f);
    ReflectionHelpers.SetProperty(rig.Furnace, "_internalTemp", 300f);
    Shape source = HearthShape();
    Shape drawn = rig.Furnace.DrawnShape(source);

    Assert.Equal([255], GlowsUnder(drawn, "TapCanal"));
    Assert.All(
      TexturesUnder(drawn, "TapCanal"),
      code => Assert.StartsWith("heat~s12~", code)
    );

    Rig bare = Stood();
    Heat(bare, 1100f);
    Shape cold = bare.Furnace.DrawnShape(source);
    Assert.Equal([0], GlowsUnder(cold, "TapCanal"));
    Assert.All(
      TexturesUnder(cold, "TapCanal"),
      code => Assert.DoesNotContain("heat~", code)
    );
  }

  // Fails when the declaration drops "Balls" (the drawn balls stay grey) or "Nature" (the cinder and grains do), or
  // when the balls are baked as a surface or the cinder as metal.
  [Fact]
  public void A_hot_bath_glows_its_balls_grains_and_cinder() {
    Rig rig = Stood();
    Assert.True(rig.Bed.TryFettle());
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        Assert.True(rig.Bed.TryChargePig(row));
    Assert.True(rig.Bed.MeltDown(1f));
    PuddlingBoil.ToNature(rig.Bed);
    Assert.True(rig.Bed.TryRabble());
    Assert.True(rig.Bed.BallsOnBed > 0 && rig.Bed.BallsRemaining > 0);
    Heat(rig, 1400f);
    Shape source = HearthShape();
    Shape drawn = rig.Furnace.DrawnShape(source);

    Assert.Equal([255], GlowsUnder(drawn, "Balls"));
    Assert.Equal([255], GlowsUnder(drawn, "Nature/Grains1"));
    Assert.Equal([255], GlowsUnder(drawn, "Nature/Cinder"));
    Assert.Equal([0], GlowsUnder(source, "Balls"));
    HashSet<string> balls = TexturesUnder(drawn, "Balls");
    Assert.Equal(["heat~16~ironbloom"], balls);
    Assert.All(
      TexturesUnder(drawn, "Nature"),
      code => Assert.StartsWith("heat~s16~", code)
    );
  }

  // Fails when the hot bed draws by glow bits only (mutant: the texture code left unmarked), tints the stages
  // (mutant: the marking reaches every top-level element), or tints a cold bed (mutant: band 0 marked).
  [Fact]
  public void A_hot_bed_retextures_its_pigs_chunks_and_fettle_to_the_heated_skin() {
    Rig rig = LaidBed(chunk: true);
    Heat(rig, 1100f);
    Shape source = HearthShape();
    Shape drawn = rig.Furnace.DrawnShape(source);

    foreach (string group in new[] { "Pigs", "Chunks" })
      Assert.All(
        TexturesUnder(drawn, group),
        code => Assert.StartsWith("heat~12~", code)
      );
    Assert.All(
      TexturesUnder(drawn, "Fettle"),
      code => Assert.StartsWith("heat~s12~", code)
    );
    Assert.All(
      TexturesUnder(drawn, "Stage0"),
      code => Assert.DoesNotContain("heat~", code)
    );
    Assert.DoesNotContain(
      "heat~",
      string.Concat(TexturesUnder(source, "Pigs"))
    );

    Heat(rig, 400f);
    Assert.All(
      TexturesUnder(rig.Furnace.DrawnShape(source), "Pigs"),
      code => Assert.DoesNotContain("heat~", code)
    );
  }

  // Fails when the bands stop at the end of the glow ramp: a bed above 1060 C keeps its 1100 C texture while the
  // glow bits stay at 255.
  [Fact]
  public void The_skin_climbing_above_the_glow_ramp_rekeys_the_bed() {
    Rig rig = LaidBed();
    Heat(rig, 1100f);
    string low = rig.Furnace.MeshKey;
    Heat(rig, 1300f);

    Assert.NotEqual(low, rig.Furnace.MeshKey);
  }

  // Fails when a pig is drawn at the chamber's heat or at its neighbour's (mutant: HeatOf returns BathTemperature).
  [Fact]
  public void A_cold_pig_lies_dull_beside_a_hot_one() {
    Rig rig = LaidBed();
    Heat(rig, 1100f);
    Assert.True(rig.Bed.TryChargePig(0, 20f));
    Shape drawn = rig.Furnace.DrawnShape(HearthShape());

    Assert.Equal([255], GlowsUnder(drawn, "Pigs/Pig1"));
    Assert.Equal([0], GlowsUnder(drawn, "Pigs/Pig2"));
    Assert.Equal([255], GlowsUnder(drawn, "Fettle"));
  }

  // Fails when a part under 550 C takes the first band.
  [Fact]
  public void A_cool_bed_draws_unlit() {
    Rig rig = LaidBed();
    Heat(rig, 540f);
    Shape drawn = rig.Furnace.DrawnShape(HearthShape());

    Assert.Equal([0], GlowsUnder(drawn, "Pigs"));
    Assert.Equal([0], GlowsUnder(drawn, "Fettle"));
  }

  // Fails when a face is glowed in place (mutant: the face written in place): the cached source shape stays
  // lit for every furnace and every later draw.
  [Fact]
  public void DrawnShape_leaves_the_source_shape_cold() {
    Rig rig = LaidBed();
    Heat(rig, 1100f);
    Shape source = HearthShape();

    rig.Furnace.DrawnShape(source);

    Assert.Equal([0], GlowsUnder(source, "Pigs"));
  }

  // Fails when the open tap still draws its clay plug, or its mesh is cached under the stopped tap's key.
  [Fact]
  public void An_open_tap_draws_no_clay_plug() {
    Rig rig = Stood();
    Shape shape = HearthShape();
    string stoppedKey = rig.Furnace.MeshKey;
    Assert.True(
      Draws(rig.Furnace.DrawnShape(shape), PuddlingHearthLayout.ClayPlugElement)
    );

    rig.Furnace.SetPlugged(false);

    Assert.False(
      Draws(rig.Furnace.DrawnShape(shape), PuddlingHearthLayout.ClayPlugElement)
    );
    Assert.True(
      Draws(rig.Furnace.DrawnShape(shape), PuddlingHearthLayout.TapCanalElement)
    );
    Assert.NotEqual(stoppedKey, rig.Furnace.MeshKey);
  }

  // Fails when the canal or the plug drops its stage gate, or the plug its plugged gate: a hearth short of its
  // fifth stage draws the canal, one short of its sixth draws the plug, or an open tap draws it.
  [Theory]
  [InlineData(PuddlinghearthLayout.Stages.ThirdCourse, true, false, false)]
  [InlineData(PuddlinghearthLayout.Stages.TapFront, true, true, false)]
  [InlineData(PuddlinghearthLayout.Stages.FrontCasing, true, true, true)]
  [InlineData(PuddlinghearthLayout.Stages.FrontCasing, false, true, false)]
  public void The_canal_and_plug_follow_the_built_stage(
    string stage,
    bool plugged,
    bool canal,
    bool plug
  ) {
    const int places =
      PuddlingHearthLayout.Rows * PuddlingHearthLayout.PigsPerRow;
    string[] els = PuddlingHearthLayout.ElementsFor(
      new bool[places],
      new int[places],
      fettled: false,
      stage: DefinitionStages.Index(BlockPuddlingHearth.Definitions, stage),
      plugged: plugged
    );

    Assert.Equal(
      canal,
      els.Contains(PuddlingHearthLayout.TapCanalElement + "/*")
    );
    Assert.Equal(
      plug,
      els.Contains(PuddlingHearthLayout.ClayPlugElement + "/*")
    );
  }

  #endregion

  #region The ladle

  // Fails when the ladle's attribute comparison is code-only: a ladle of tap cinder takes blast slag.
  [Fact]
  public void A_cinder_ladle_refuses_plain_slag() {
    Rig rig = Stood();
    BlockEntityShankLadle ladle = StandLadle(rig);
    ladle.MetalContent = Cinder(rig, 10);
    ladle.CurrentUnitAmount = 10;

    Assert.False(ladle.CanReceive(Cinder(rig, 10, tagged: false)));
    Assert.True(ladle.CanReceive(Cinder(rig, 10)));
  }

  // Fails when ReceiveLiquidMetal takes a 0-unit pour: the ladle shows empty but holds a metal and refuses iron.
  [Fact]
  public void A_ladle_takes_no_pour_of_nothing() {
    Rig rig = Stood();
    BlockEntityShankLadle ladle = StandLadle(rig);
    int none = 0;

    ladle.ReceiveLiquidMetal(Cinder(rig, 0), ref none, 1200f);

    Assert.Null(ladle.MetalContent);
    Assert.Equal(0, ladle.CurrentUnitAmount);
  }

  #endregion

  #region The ladle's cinder

  private static BlockEntityShankLadle SetCinderLadle(Rig rig, int units) {
    BlockEntityShankLadle ladle = StandLadle(rig);
    ladle.MetalContent = Cinder(rig, units);
    ladle.CurrentUnitAmount = units;
    return ladle;
  }

  // Fails when the cinder chisels out as 10-unit bits, or at a divisor of 25: 75 u is 1 tap cinder, not 7 bits or 3 items.
  [Fact]
  public void Set_cinder_gives_one_tap_cinder() {
    Rig rig = Stood();
    BlockEntityShankLadle ladle = SetCinderLadle(rig, 75);

    ItemStack? out_ = ladle.ChiselOut();

    Assert.Equal(
      "iiex:" + FettleItemDefinitions.TapCinderCode,
      out_!.Collectible.Code.ToString()
    );
    Assert.Equal(1, out_.StackSize);
    Assert.Equal(0, ladle.CurrentUnitAmount);
  }

  // Fails when the count is fixed at a heat's: two heats' cinder in the ladle chisels out as one.
  [Fact]
  public void The_tapcinder_count_follows_the_units_held() {
    Rig rig = Stood();
    BlockEntityShankLadle ladle = SetCinderLadle(
      rig,
      2 * PuddlingHearthLayout.HeatCinderUnits
    );

    ItemStack? out_ = ladle.ChiselOut();

    Assert.Equal(2 * IiexValues.PuddlingCinderPerHeat, out_!.StackSize);
  }

  // Fails when GetMetalDrops ignores the cinder tag: breaking a set heat drops 5 blast slag, not 1 tap cinder.
  [Fact]
  public void A_broken_cinder_ladle_drops_tap_cinder() {
    Rig rig = Stood();
    BlockEntityShankLadle ladle = SetCinderLadle(
      rig,
      PuddlingHearthLayout.HeatCinderUnits
    );

    ItemStack[] drops = ladle.GetMetalDrops();

    ItemStack drop = Assert.Single(drops);
    Assert.Equal(
      "iiex:" + FettleItemDefinitions.TapCinderCode,
      drop.Collectible.Code.ToString()
    );
    Assert.Equal(IiexValues.PuddlingCinderPerHeat, drop.StackSize);
  }

  #endregion
}

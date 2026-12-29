using System;
using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// A carried shank ladle pours into the flasks and the bed's basin through <c>ILiquidMetalSink</c>: metered by
/// elapsed time, only while the metal runs, only into the cup, and on the launder's terms.
/// </summary>
public class LadlePourInTests {
  private const float Melting = 950f;

  // A piece in a corner, clear of every cup and every point a test here aims at.
  private const string Corner =
    """{ "x1": 1, "y1": 1, "z1": 1, "x2": 3, "y2": 4, "z2": 3 }""";

  // North frame: the launder on +z, so the small flask's cup is the opening beside the spout, x 9-12 and z 10.5-12 sixteenths.
  private static readonly Vec3d InCup = new(0.65, 0.9, 0.7);

  internal sealed class Hand {
    private readonly TestWorld _world;
    private readonly IPlayer _player;
    private readonly BlockSelection _selection;

    public Hand(
      CastingCellScenes rig,
      int units,
      float temperature,
      Vec3d hit,
      BlockPos? at = null,
      string? metal = null
    )
      : this(
        rig.World,
        rig.Player,
        units,
        temperature,
        hit,
        at ?? rig.Cell.Pos,
        metal ?? CastingCellScenes.Metal
      ) { }

    public Hand(
      TestWorld world,
      IPlayer player,
      int units,
      float temperature,
      Vec3d hit,
      BlockPos at,
      string metal
    ) {
      _world = world;
      _player = player;
      player.Entity.World = world.World;
      player.Entity.WatchedAttributes.SetString("playerUID", "ladle");
      world.World.PlayerByUid("ladle").Returns(player);
      Block block = TestBlocks.Configure(
        new BlockShankLadle(),
        "iiex:molten-shankladle-riveted-dried-n",
        160,
        ("construction", "riveted"),
        ("daub", "dried"),
        ("side", "n")
      );
      var stack = new ItemStack(block);
      MoltenContents.Write(
        stack,
        MoltenContents.BarrelUnitsKey,
        MoltenMetal.CreateStack(world.World, metal, temperature)!,
        units
      );
      Slot = new DummySlot(stack);
      _selection = new BlockSelection {
        Position = at.Copy(),
        HitPosition = hit,
      };
    }

    public DummySlot Slot { get; }

    public int Units =>
      MoltenContents
        .Read(Slot.Itemstack!, MoltenContents.BarrelUnitsKey, _world.World)
        .units;

    public void Start() {
      var handling = EnumHandHandling.NotHandled;
      Slot.Itemstack!.Collectible.OnHeldInteractStart(
        Slot,
        _player.Entity,
        _selection,
        null,
        true,
        ref handling
      );
    }

    public void Stop(BlockPos aimedAt) =>
      Slot.Itemstack!.Collectible.OnHeldInteractStop(
        1f,
        Slot,
        _player.Entity,
        new BlockSelection { Position = aimedAt.Copy() },
        null
      );

    public bool Step(float seconds) =>
      Slot.Itemstack!.Collectible.OnHeldInteractStep(
        seconds,
        Slot,
        _player.Entity,
        _selection,
        null
      );
  }

  private static int Filled(CastingCellScenes rig) =>
    rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount;

  private static CastingCellScenes Impressed(int capacity, string side = "n") {
    var rig = CastingCellScenes.RammedFull(side);
    rig.Interact(rig.PatternStack("plate", capacity: capacity, box: Corner));
    return rig;
  }

  #region Aim

  // Fails when two typed boxes of one pattern share a filling name, so the box pressed first stands for both.
  [Fact]
  public void A_typed_filling_keeps_its_own_box() {
    Impressed(600);
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(rig.PatternStack("plate", capacity: 600));
    int amount = 2;

    rig.Cell.BeginFill(new Vec3d(0.5, 0.9, 0.5));
    rig.Cell.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(rig.World.World, CastingCellScenes.Metal, 1300f)!,
      ref amount,
      1300f
    );

    Assert.Equal(2, Filled(rig));
  }

  // Fails when the ladle claims no aim over a sink (the preview draws a ghost where the click pours) or claims
  // one over a cell that is no sink (no ghost where it would place).
  [Fact]
  public void The_ladle_claims_the_aim_over_a_sink_only() {
    var rig = Impressed(600);
    var hand = new Hand(rig, 100, 1300f, InCup);
    var ladle = (BlockShankLadle)hand.Slot.Itemstack!.Block;
    BlockPos beside = rig.Cell.Pos.AddCopy(0, 5, 0);

    Assert.True(
      ladle.ClaimsAim(
        rig.World.World,
        rig.Player,
        new BlockSelection { Position = rig.Cell.Pos.Copy() }
      )
    );
    Assert.False(
      ladle.ClaimsAim(
        rig.World.World,
        rig.Player,
        new BlockSelection { Position = beside }
      )
    );
  }

  #endregion

  #region Effects

  // The particle spawns the step at seconds asked of the world, as (low corner, downward speed).
  private static List<(Vec3d Min, float Fall)> Spawns(
    CastingCellScenes rig,
    Hand hand,
    float seconds,
    out bool going
  ) {
    var spawns = new List<(Vec3d, float)>();
    rig.World.World.When(w =>
        w.SpawnParticles(
          Arg.Any<IParticlePropertiesProvider>(),
          Arg.Any<IPlayer>()
        )
      )
      .Do(c => {
        if (c[0] is SimpleParticleProperties p)
          spawns.Add((p.MinPos.Clone(), p.MinVelocity.Y));
      });
    going = hand.Step(seconds);
    return spawns;
  }

  // Fails when the pour spawns nothing (mutant: PourEffects not called), runs before the lead (mutant: the call moved
  // above the lead check), or falls anywhere but onto the aimed point (mutant: HitPosition left out of the landing).
  [Fact]
  public void Metal_falls_at_the_aimed_point_after_the_lead() {
    var rig = Impressed(600);
    var hand = new Hand(rig, 600, 1300f, InCup);
    hand.Start();

    Assert.Empty(Spawns(rig, hand, 0.5f, out bool early));
    Assert.True(early);

    Vec3d aim = rig.Cell.Pos.ToVec3d().Add(InCup);
    var spawns = Spawns(rig, hand, 1.67f, out _);
    Assert.Contains(
      spawns,
      s =>
        s.Fall < 0f
        && Math.Abs(s.Min.X - (aim.X - 0.02)) < 0.001
        && Math.Abs(s.Min.Y - (aim.Y + 0.45)) < 0.001
        && Math.Abs(s.Min.Z - (aim.Z - 0.02)) < 0.001
    );
  }

  // Fails when a refused pour still drops metal (mutant: PourEffects called before TryAim).
  [Fact]
  public void No_metal_falls_once_the_pour_is_refused() {
    var rig = Impressed(30);
    var hand = new Hand(rig, 600, 1300f, InCup);
    hand.Start();
    hand.Step(1.67f);

    Assert.Empty(Spawns(rig, hand, 2.67f, out bool going));
    Assert.False(going);
  }

  #endregion

  #region Cover

  // Fails when a pour that empties the ladle leaves its cover on the stack, or one that leaves metal in it takes the cover.
  [Fact]
  public void The_cover_goes_with_the_last_of_the_metal() {
    var rig = Impressed(600);
    var hand = new Hand(rig, 50, 1300f, InCup);
    LadleCover.Set(hand.Slot.Itemstack!, LadleCover.Charcoal);
    hand.Start();

    hand.Step(1.67f);
    Assert.Equal(0, hand.Units);
    Assert.Null(LadleCover.Of(hand.Slot.Itemstack!));
  }

  // Fails when a part pour drops the cover from the stack it rewrites.
  [Fact]
  public void A_part_pour_keeps_the_cover() {
    var rig = Impressed(600);
    var hand = new Hand(rig, 600, 1300f, InCup);
    LadleCover.Set(hand.Slot.Itemstack!, LadleCover.Coke);
    hand.Start();

    hand.Step(1.67f);

    Assert.Equal(550, hand.Units);
    Assert.Equal(LadleCover.Coke, LadleCover.Of(hand.Slot.Itemstack!));
  }

  #endregion

  #region Rate and lead

  // Fails when the lead is dropped (a pour at 0.5 s moves metal), or the rate is not 50 u/s, or the pour is
  // metered per interact step (a repeated step at one time moves metal again).
  [Fact]
  public void A_held_pour_runs_at_50_units_a_second_after_the_lead() {
    var rig = Impressed(600);
    var hand = new Hand(rig, 600, 1300f, InCup);
    hand.Start();

    Assert.True(hand.Step(0.5f));
    Assert.Equal(0, Filled(rig));
    Assert.Equal(600, hand.Units);

    Assert.True(hand.Step(1.67f));
    Assert.Equal(50, Filled(rig));
    Assert.Equal(550, hand.Units);

    hand.Step(2.67f);
    hand.Step(2.67f);
    Assert.Equal(100, Filled(rig));
    Assert.Equal(500, hand.Units);

    hand.Step(4.67f);
    Assert.Equal(200, Filled(rig));
    Assert.Equal(400, hand.Units);
  }

  // Fails when the empty ladle keeps its contents tree or the step keeps returning true after the last unit.
  [Fact]
  public void A_ladle_that_runs_dry_ends_the_pour_and_carries_nothing() {
    var rig = Impressed(600);
    var hand = new Hand(rig, 30, 1300f, InCup);
    hand.Start();

    bool going = hand.Step(5f);

    Assert.False(going);
    Assert.Equal(30, Filled(rig));
    Assert.Equal(0, hand.Units);
    Assert.Null(hand.Slot.Itemstack!.Attributes["blockEntityAttributes"]);
  }

  #endregion

  #region Set metal

  // Fails when the melting point check is dropped (949 pours) or made strict (950 refuses).
  [Theory]
  [InlineData(Melting - 1f, false)]
  [InlineData(Melting, true)]
  public void A_ladle_pours_only_at_or_above_the_melting_point(
    float temperature,
    bool pours
  ) {
    var rig = Impressed(600);
    var hand = new Hand(rig, 600, temperature, InCup);
    hand.Start();

    bool going = hand.Step(2.67f);

    Assert.Equal(pours, going);
    Assert.Equal(pours ? 100 : 0, Filled(rig));
    Assert.Equal(pours ? 500 : 600, hand.Units);
  }

  #endregion

  #region The cup

  // Fails when BeginFill takes any hit (the far edge pours) or the cup is not turned with the flask (a side other
  // than north misses the launder edge).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_small_flask_takes_a_pour_only_where_the_hit_lands_in_its_cup(
    string side
  ) {
    var rig = Impressed(600, side);
    Cuboidf cup = ExOrientation.RotateBoxes(
      [BlockEntitySandCastingCell.SmallFlaskCup],
      ExOrientation.AngleFromSide(side)
    )[0];
    Vec3d edge = new(cup.MidX, 0.9, cup.MidZ);
    Vec3d far = new(1 - cup.MidX, 0.9, 1 - cup.MidZ);

    var miss = new Hand(rig, 600, 1300f, far);
    miss.Start();
    miss.Step(2.67f);
    Assert.Equal(0, Filled(rig));
    Assert.Equal(600, miss.Units);

    var hit = new Hand(rig, 600, 1300f, edge);
    hit.Start();
    hit.Step(2.67f);
    Assert.Equal(100, Filled(rig));
    Assert.Equal(500, hit.Units);
  }

  // Fails when the north tap's cup is left out of the long flask: a pour into the far end takes nothing. Fails when
  // the cups are widened to the span between the taps.
  [Theory]
  [InlineData(0.9, 50)]
  [InlineData(-3.9, 50)]
  [InlineData(-2.0, 0)]
  public void The_long_flask_takes_a_pour_in_either_tap_and_not_between_them(
    double z,
    int taken
  ) {
    var rig = CastingCellScenes.RammedFullLongFlask();
    rig.Interact(
      rig.PatternStack("castslab", size: "longflask", capacity: 3000)
    );
    FlaskTapTests.ServeDrawn(rig, "longflask-filling-castslab");
    int amount = 50;

    rig.Cell.BeginFill(new Vec3d(0.5, LongFlaskLayout.Rim / 16.0, z));
    rig.Cell.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(rig.World.World, CastingCellScenes.Metal, 1500f)!,
      ref amount,
      1500f
    );

    Assert.Equal(taken, Filled(rig));
  }

  private static CastingCellScenes ClosedLongFlask() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    ReflectionHelpers.SetField(rig.Cell, "_copeFitted", true);
    ReflectionHelpers.SetField(rig.Cell, "_copeOpen", true);
    rig.Interact(
      rig.PatternStack(
        "castbellyhelvehelve",
        size: "longflask",
        capacity: 1200,
        outputQuantity: 2,
        mould: "closed"
      )
    );
    ReflectionHelpers.SetField(rig.Cell, "_copeOpen", false);
    ReflectionHelpers.SetField(rig.Cell, "_copeSand", SandLevel.Full);
    return rig;
  }

  // Fails when the mould-state check is dropped from the long flask's ExtraCupBoxes: a closed pattern under a shut,
  // rammed cope then takes a pour at the north tap.
  [Theory]
  [InlineData(0.9, 50)]
  [InlineData(-3.9, 0)]
  public void The_long_flask_takes_no_pour_at_the_north_cup_under_a_closed_pattern(
    double z,
    int taken
  ) {
    var rig = ClosedLongFlask();
    FlaskTapTests.ServeDrawn(rig, "longflask-filling-castslab");
    int amount = 50;

    rig.Cell.BeginFill(new Vec3d(0.5, LongFlaskLayout.Rim / 16.0, z));
    rig.Cell.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(rig.World.World, CastingCellScenes.Metal, 1500f)!,
      ref amount,
      1500f
    );

    Assert.Equal(taken, Filled(rig));
  }

  private static void PourInTheCup(CastingCellScenes rig, int units) {
    rig.Cell.BeginFill(new Vec3d(0.5, LongFlaskLayout.Rim / 16.0, 0.9));
    rig.Cell.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(rig.World.World, CastingCellScenes.Metal, 1500f)!,
      ref units,
      1500f
    );
    rig.Cell.OnPourOver();
  }

  // Fails when the long flask sets its run-out on the canal pull alone: the ladle's pour then casts sound.
  [Fact]
  public void A_ladle_pour_under_an_unwedged_cope_runs_out_and_gives_scrap() {
    var rig = ClosedLongFlask();
    ReflectionHelpers.SetField(rig.Cell, "_wedged1", true);

    PourInTheCup(
      rig,
      rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.MaxUnitCapacity
    );

    Assert.True(((BlockEntitySandCastingLongFlask)rig.Cell).RunOut);
    rig.CoolToHardened();
    ReflectionHelpers.SetField(rig.Cell, "_copeOpen", true);
    rig.InteractEmptyHanded();
    Assert.NotEmpty(rig.Harvested);
    Assert.All(
      rig.Harvested,
      s => Assert.Equal(rig.ScrapCode, s.Collectible.Code.ToString())
    );
  }

  // Fails when CanReceiveAny asks SandStationLogic.CanIntake and not IntakeAllowed.
  [Theory]
  [InlineData(true, SandLevel.Empty)]
  [InlineData(false, SandLevel.Empty)]
  public void A_ladle_pours_nothing_into_a_closed_pattern_whose_cope_is_not_ready(
    bool open,
    SandLevel copeSand
  ) {
    var rig = ClosedLongFlask();
    ReflectionHelpers.SetField(rig.Cell, "_copeOpen", open);
    ReflectionHelpers.SetField(rig.Cell, "_copeSand", copeSand);

    PourInTheCup(rig, 50);

    Assert.Equal(0, Filled(rig));
  }

  // Fails when a wedged cope runs out, or a ready one takes no pour.
  [Fact]
  public void A_ladle_pour_under_a_wedged_cope_goes_in_and_stays() {
    var rig = ClosedLongFlask();
    ReflectionHelpers.SetField(rig.Cell, "_wedged1", true);
    ReflectionHelpers.SetField(rig.Cell, "_wedged2", true);

    PourInTheCup(rig, 50);

    Assert.Equal(50, Filled(rig));
    Assert.False(((BlockEntitySandCastingLongFlask)rig.Cell).RunOut);
  }

  // Fails when the mould-state check is dropped from the long flask's LaunderFaces: a closed pattern then drains
  // the north face too.
  [Fact]
  public void The_long_flask_drains_its_north_face_only_under_an_open_pattern() {
    var open = CastingCellScenes.RammedFullLongFlask();
    open.Interact(
      open.PatternStack("castslab", size: "longflask", capacity: 3000)
    );

    Assert.Single(ClosedLongFlask().Cell.LaunderFaces);
    Assert.Equal(2, open.Cell.LaunderFaces.Count);
  }

  // Fails when the west tap's cup is left out of the pit flask: a pour into it takes nothing. Fails when the cups
  // are widened to the span between the taps.
  [Theory]
  [InlineData(0.19, 0.95, 0.5, 50)]
  [InlineData(0.5, 0.95, 0.8, 50)]
  [InlineData(0.5, 0.95, 0.5, 0)]
  public void The_pit_flask_takes_a_pour_in_either_tap_and_not_between_them(
    double x,
    double y,
    double z,
    int taken
  ) {
    var rig = CastingCellScenes.RammedFullPitFlask();
    rig.Interact(
      rig.PatternStack(
        "rollerblanks",
        size: "pitflask",
        capacity: 200,
        box: Corner
      )
    );
    FlaskTapTests.ServeDrawn(rig, "pitflask-filling-rollerblanks");
    int amount = 50;

    rig.Cell.BeginFill(new Vec3d(x, y, z));
    rig.Cell.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(rig.World.World, CastingCellScenes.Metal, 1500f)!,
      ref amount,
      1500f
    );

    Assert.Equal(taken, Filled(rig));
  }

  // Fails when the floor flask keeps the small flask's narrower cup: x 0.5, z 0.8 lies in the tap only.
  [Fact]
  public void The_floor_flask_cup_is_its_tap() {
    var rig = CastingCellScenes.RammedFullFloorFlask();
    rig.Interact(
      rig.PatternStack(
        "castchequerplates",
        size: "floorflask",
        capacity: 600,
        box: Corner
      )
    );
    FlaskTapTests.ServeDrawn(rig, "floorflask-filling-castchequerplates");
    var over = new Hand(rig, 600, 1300f, new Vec3d(0.5, 0.9, 0.8));
    over.Start();
    over.Step(2.67f);
    Assert.Equal(100, Filled(rig));

    var beside = new Hand(rig, 600, 1300f, new Vec3d(0.65, 0.9, 0.7));
    beside.Start();
    beside.Step(2.67f);
    Assert.Equal(100, Filled(rig));
    Assert.Equal(600, beside.Units);
  }

  // The calls vanilla's BlockSmeltedContainer makes on a sink: BeginFill at the hit, then 2 units a step. Fails
  // when BeginFill takes any hit (the off-cup crucible pours too) or ReceiveLiquidMetal stops taking the 2-unit step.
  [Theory]
  [InlineData(true, 6)]
  [InlineData(false, 0)]
  public void A_vanilla_crucible_pours_into_the_cup_two_units_a_step(
    bool inCup,
    int expected
  ) {
    var rig = Impressed(600);
    ItemStack metal = MoltenMetal.CreateStack(
      rig.World.World,
      CastingCellScenes.Metal,
      1300f
    )!;
    ILiquidMetalSink sink = rig.Cell;
    Assert.True(sink.CanReceiveAny);
    Assert.True(sink.CanReceive(metal));
    sink.BeginFill(inCup ? InCup : new Vec3d(0.2, 0.9, 0.2));

    for (int step = 0; step < 3; step++) {
      int amount = 2;
      sink.ReceiveLiquidMetal(metal, ref amount, 1300f);
    }
    sink.OnPourOver();

    Assert.Equal(expected, Filled(rig));
  }

  // The slug's own pattern, as shipped. Fails when the crucible's pour at the cup does not fill the cell with the
  // slug's 269 u, the slug's pour minimum is above a crucible's brass, or the cavity gives back anything but the slug.
  [Fact]
  public void A_crucible_pour_at_the_cup_fills_the_slug() {
    var rig = CastingCellScenes.RammedFull();
    rig.World.RegisterItem("game:ingot-brass", 920f);
    rig.Interact(rig.ShippedPatternStack("bushblankbrass"));
    ItemStack metal = MoltenMetal.CreateStack(
      rig.World.World,
      "game:ingot-brass",
      1050f
    )!;
    ILiquidMetalSink sink = rig.Cell;
    sink.BeginFill(InCup);

    for (int step = 0; step < 200; step++) {
      int amount = 2;
      sink.ReceiveLiquidMetal(metal, ref amount, 1050f);
    }
    sink.OnPourOver();

    Assert.Equal(269, Filled(rig));
    rig.CoolToHardened().InteractEmptyHanded();
    ItemStack slug = Assert.Single(rig.Harvested);
    Assert.Equal("iiex:bushblank-brass", slug.Collectible.Code.ToString());
    Assert.Equal(1, slug.StackSize);
  }

  // Fails when the small flask's box is the stand-in over the spout: its east third (x 11.5 sixteenths) is refused and the spout channel (z 13) takes the pour.
  [Theory]
  [InlineData(0.72, 0.7, 100)]
  [InlineData(0.5, 0.82, 0)]
  public void The_small_flask_cup_is_the_drawn_opening(
    double x,
    double z,
    int expected
  ) {
    var rig = Impressed(600);
    var hand = new Hand(rig, 600, 1300f, new Vec3d(x, 0.9, z));
    hand.Start();
    hand.Step(2.67f);

    Assert.Equal(expected, Filled(rig));
  }

  // Fails when MoltenSinks.SinkAt stops at a filler cell, the hit is not offset into the principal's frame, or the cup of the right tap is cut off at 16 sixteenths.
  [Fact]
  public void The_floor_flask_right_tap_takes_a_pour_aimed_at_its_filler_cell() {
    var rig = CastingCellScenes.RammedFullFloorFlask();
    rig.Interact(
      rig.PatternStack(
        "castchequerplates",
        size: "floorflask",
        capacity: 600,
        box: Corner
      )
    );
    BlockPos fillerAt = rig.Cell.Pos.EastCopy();
    var filler = new BlockEntityStructureFiller {
      Pos = fillerAt.Copy(),
      Principal = rig.Cell.Pos.Copy(),
    };
    Block fillerBlock = TestBlocks.Configure(new Block(), "iiex:filler", 144);
    rig.World.Place(fillerAt, fillerBlock, filler);
    rig.World.Attach(filler);

    FlaskTapTests.ServeDrawn(rig, "floorflask-filling-castchequerplates-right");
    var inTap = new Hand(rig, 600, 1300f, new Vec3d(0.5, 0.9, 0.8), fillerAt);
    inTap.Start();
    inTap.Step(2.67f);
    Assert.Equal(100, Filled(rig));
    Assert.Equal(500, inTap.Units);

    var pastTap = new Hand(rig, 600, 1300f, new Vec3d(0.1, 0.9, 0.8), fillerAt);
    pastTap.Start();
    pastTap.Step(2.67f);
    Assert.Equal(100, Filled(rig));
    Assert.Equal(600, pastTap.Units);
  }

  // Fails when the stop tells the sink under the final aim instead of the one the pour began on: the flask the
  // pour began on keeps its cup flag and takes the next pour from anywhere.
  [Fact]
  public void A_pour_that_ends_aimed_elsewhere_still_closes_the_cup_it_began_on() {
    var rig = Impressed(600);
    var hand = new Hand(rig, 600, 1300f, InCup);
    hand.Start();

    hand.Stop(rig.Cell.Pos.UpCopy(3));

    int amount = 10;
    rig.Cell.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(rig.World.World, CastingCellScenes.Metal, 1300f)!,
      ref amount,
      1300f
    );
    Assert.Equal(10, amount);
    Assert.Equal(0, Filled(rig));
  }

  // Fails when the long flask keeps the small flask's narrower cup.
  [Fact]
  public void The_long_flask_cup_is_its_tap() {
    var rig = CastingCellScenes.RammedFullLongFlask();
    rig.Interact(
      rig.PatternStack(
        "castshaft",
        size: "longflask",
        capacity: 600,
        outputQuantity: 1
      )
    );
    FlaskTapTests.ServeDrawn(rig, "longflask-filling-castslab");
    var over = new Hand(
      rig,
      600,
      1300f,
      new Vec3d(0.5, LongFlaskLayout.Rim / 16.0, 0.9)
    );
    over.Start();
    over.Step(2.67f);

    Assert.Equal(100, Filled(rig));
  }

  #endregion

  #region The launder's terms

  private static void AssertRefused(
    CastingCellScenes rig,
    int before,
    string error,
    int units = 600,
    float temperature = 1300f,
    string? metal = null
  ) {
    var hand = new Hand(rig, units, temperature, InCup, null, metal);
    hand.Start();
    bool going = hand.Step(2.67f);

    Assert.False(going);
    Assert.Equal(before, Filled(rig));
    Assert.Equal(units, hand.Units);
    Assert.Equal(error, rig.LastError);
  }

  // Fails when the impression guard is dropped from CanIntake, or the refusal is not sent as the sink's
  // (mutant: the AimNoRoomError pick dropped from TryAim).
  [Fact]
  public void A_flask_with_no_impression_takes_no_pour() {
    var rig = CastingCellScenes.RammedFull();

    AssertRefused(rig, 0, BlockShankLadle.AimNoRoomError);
  }

  // Fails when the full-cavity guard is dropped from CanIntake.
  [Fact]
  public void A_full_cavity_takes_no_pour() {
    var rig = Impressed(100);
    rig.Pour(100, 1300f);

    AssertRefused(rig, 100, BlockShankLadle.AimNoRoomError);
  }

  // Fails when the solidified guard is dropped from CanIntake.
  [Fact]
  public void A_set_cavity_takes_no_pour() {
    var rig = Impressed(100);
    rig.Pour(50, 1300f).CoolToHardened();

    AssertRefused(rig, 50, BlockShankLadle.AimNoRoomError);
  }

  // Fails when the metal match is dropped from CanReceive, or the other metal is named as a full sink (mutant:
  // the AimOtherMetalError pick dropped from TryAim).
  [Fact]
  public void A_cavity_holding_another_metal_takes_no_pour() {
    var rig = Impressed(600);
    rig.World.RegisterItem("game:ingot-copper", 1084f);
    rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!
      .PushMetalRaw(50, "game:ingot-copper", 1300f, rig.World.World);

    AssertRefused(rig, 50, BlockShankLadle.AimOtherMetalError);
  }

  // Fails when a clay mold's heat gate is told as another refusal, or judged by one of its two terms alone (mutant: the
  // AimClayError pick dropped from TryAim).
  [Theory]
  [InlineData("iiex:ingot-pigiron", 1200f, BlockShankLadle.AimClayError)]
  [InlineData("game:ingot-copper", 1341f, BlockShankLadle.AimClayError)]
  [InlineData("game:ingot-copper", 1300f, null)]
  public void A_small_clay_mold_refuses_metal_that_would_shatter_it_by_name(
    string metal,
    float temperature,
    string? error
  ) {
    var rig = Impressed(600);
    rig.World.RegisterItem(metal, 1084f);
    var mold = new BlockEntityToolMold();
    var at = new BlockPos(20, 0, 0);
    Block block = TestBlocks.Configure(
      new BlockToolMold(),
      "game:toolmold-burned-ingot-north",
      900,
      ("materialtype", "fired"),
      ("tooltype", "ingot")
    );
    block.Attributes = new JsonObject(
      new JObject {
        ["drop"] = new JObject {
          ["type"] = "item",
          ["code"] = "game:ingot-{metal}",
        },
      }
    );
    rig.World.Place(at, block, mold);
    rig.World.Initialize(mold);
    var hand = new Hand(rig, 100, temperature, InCup, at, metal);

    hand.Start();

    Assert.Equal(error, rig.LastError);
  }

  // Fails when a ladle of slag is let pour onto the iron in a cavity (mutant: CanReceive true by Displaces).
  [Fact]
  public void Slag_poured_by_hand_on_the_iron_in_a_cavity_is_refused_by_name() {
    var rig = Impressed(600);
    rig.Pour(50, 1300f);
    string slag = MetalRegistry.MoltenItemOf("slag").ToString();
    rig.World.RegisterItem(slag, 720f);

    AssertRefused(
      rig,
      50,
      BlockShankLadle.AimSlagOnMetalError,
      units: 40,
      metal: slag
    );
  }

  // Fails when a ladle below its metal's melting point aims silently or is told the sink is full (mutant: the
  // AimColdError pick dropped from TryAim).
  [Fact]
  public void A_cold_ladle_is_told_its_metal_will_not_run() {
    var rig = Impressed(600);

    AssertRefused(
      rig,
      0,
      BlockShankLadle.AimColdError,
      temperature: Melting - 1f
    );
  }

  // Fails when an empty ladle aims silently (mutant: the AimEmptyError pick dropped from TryAim).
  [Fact]
  public void An_empty_ladle_is_told_it_holds_no_metal() {
    var rig = Impressed(600);

    AssertRefused(rig, 0, BlockShankLadle.AimEmptyError, units: 0);
  }

  #endregion

  #region Pour temperature

  // Fails when ReceiveLiquidMetal does not keep the pour temperature.
  [Theory]
  [InlineData(1000f, true)]
  [InlineData(1300f, false)]
  public void A_cold_pour_from_the_ladle_is_a_misrun(
    float temperature,
    bool misrun
  ) {
    var rig = Impressed(100);
    var hand = new Hand(rig, 200, temperature, InCup);
    hand.Start();
    hand.Step(4.67f);
    Assert.Equal(100, Filled(rig));

    rig.CoolToHardened();
    rig.InteractEmptyHanded();

    if (misrun) {
      ItemStack scrap = Assert.Single(rig.Harvested);
      Assert.Equal(rig.ScrapCode, scrap.Collectible.Code.ToString());
    } else {
      Assert.Equal(
        "iiex:cast-plate",
        Assert.Single(rig.Harvested).Collectible.Code.ToString()
      );
    }
  }

  #endregion

  #region The bed's basin

  private static BlockEntitySandCastingBed Bed(TestWorld world) {
    var bed = new BlockEntitySandCastingBed {
      Pos = new BlockPos(32, 8, 32, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:casting-bed-fire-n", 161),
    };
    world.Attach(bed);
    var basin = new BEBehaviorMoltenCell(bed);
    bed.Behaviors.Add(basin);
    basin.ConfigureFromFiller(null, null, new JsonObject(JToken.Parse("{}")));
    basin.SetCapacity(500);
    return bed;
  }

  // Fails when the basin takes a foreign metal, takes past its capacity, or leaves the amount untouched.
  [Fact]
  public void The_basin_takes_the_pour_to_its_capacity_and_one_metal() {
    var world = new TestWorld();
    world.RegisterItem(CastingCellScenes.Metal, Melting);
    world.RegisterItem("game:ingot-copper", 1084f);
    var bed = Bed(world);
    ItemStack iron = MoltenMetal.CreateStack(
      world.World,
      CastingCellScenes.Metal,
      1300f
    )!;
    ItemStack copper = MoltenMetal.CreateStack(
      world.World,
      "game:ingot-copper",
      1300f
    )!;
    var basin = bed.GetBehavior<BEBehaviorMoltenCell>()!;

    bed.BeginFill(new Vec3d(0.5, 0.5, 0.5));
    int amount = 300;
    bed.ReceiveLiquidMetal(iron, ref amount, 1300f);
    Assert.Equal(0, amount);
    Assert.Equal(300, basin.CellAmount);
    Assert.True(bed.CanReceive(iron));
    Assert.False(bed.CanReceive(copper));

    amount = 300;
    bed.ReceiveLiquidMetal(iron, ref amount, 1300f);
    Assert.Equal(100, amount);
    Assert.Equal(500, basin.CellAmount);
    Assert.False(bed.CanReceiveAny);
  }

  // Fails when the bed pulls 50 a tick from an adjacent canal: only 50 of the 200 the canal holds reach the basin.
  [Fact]
  public void The_bed_pulls_a_hundred_units_a_tick_from_an_adjacent_canal() {
    var world = new TestWorld();
    world.RegisterItem(CastingCellScenes.Metal, Melting);
    var bed = Bed(world);
    BlockPos pos = bed.Pos.EastCopy();
    var block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      "iiex:molten-canal-straight-ew",
      143,
      ("type", "straight"),
      ("orientation", "ew")
    );
    block.SetNetworkTypeForTest("straight");
    block.ApplyOrientationForTest("ew");
    var canal = new BlockEntityMoltenCanal { Pos = pos.Copy(), Block = block };
    world.Place(pos, block, canal);
    world.Attach(canal);
    int capacity = IiexValues.CanalDefaultUnitCapacity;
    IiexValues.Edit(c => c.CanalDefaultUnitCapacity = 200);
    try {
      canal.PushMetalRaw(200, CastingCellScenes.Metal, 1500f, world.World);

      ReflectionHelpers.Invoke(bed, "OnServerTick", 1f);
    } finally {
      IiexValues.Edit(c => c.CanalDefaultUnitCapacity = capacity);
    }

    Assert.Equal(100, bed.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount);
  }

  #endregion
}

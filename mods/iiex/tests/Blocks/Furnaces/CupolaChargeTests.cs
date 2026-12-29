using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

public class CupolaChargeTests(ITestOutputHelper output) {
  private const string Coke = "game:coke";
  private const string Pig = "iiex:pig";
  private const int GameHour = GameTime.MachineSecondsPerHour;

  private static ChargeColumn ColumnOf(CupolaRig rig) =>
    rig.Furnace.ShaftColumns.Values.Single();

  private static int MetalUnits(CupolaRig rig) =>
    ColumnOf(rig)
      .Segments.Where(s => !BlockEntityFurnaceCore.IsFuelCode(s.Material))
      .Sum(s => s.Units);

  /// <summary>For <see cref="Lit"/>: the coke over the well the board calls for.</summary>
  private const int AtCall = -1;

  /// <summary>A lit cupola on <paramref name="bed"/> units of coke (<see cref="AtCall"/> for the board's call) over its well's coke; <paramref name="well"/> false is a well
  /// already burned down.</summary>
  private static CupolaRig Lit(float ambient, int bed, bool well = true) {
    var rig = new CupolaRig(charge: -1)
      .WithTunnelDoor()
      .FeedBlast()
      .WithCastIronTapAndCanal();
    rig.Stock(Coke);
    rig.Stock(Pig, materialUnits: ItemPig.PigUnits);
    rig.World.Accessor.GetClimateAt(
        Arg.Any<BlockPos>(),
        Arg.Any<EnumGetClimateMode>(),
        Arg.Any<double>()
      )
      .Returns(_ => new ClimateCondition { Temperature = ambient });
    rig.World.Accessor.GetClimateAt(
        Arg.Any<BlockPos>(),
        Arg.Any<EnumGetClimateMode>()
      )
      .Returns(_ => new ClimateCondition { Temperature = ambient });
    ChargeColumn column = ColumnOf(rig);
    int crucible = rig.Furnace.CrucibleUnits(
      rig.Furnace.ShaftColumns.Keys.Single().X,
      rig.Furnace.ShaftColumns.Keys.Single().Z
    );
    if (bed == AtCall)
      bed = rig.Furnace.BedCallUnits - crucible;
    if (well)
      column.Push(
        Coke,
        crucible,
        rig.Furnace.ChargeTemperature,
        default,
        BlockEntityShaftFurnace.CrucibleRound
      );
    column.Push(
      Coke,
      bed,
      rig.Furnace.ChargeTemperature,
      default,
      rig.Furnace.RoundFor(Coke)
    );
    rig.BlowIn();
    return rig;
  }

  private static bool Tip(CupolaRig rig, CupolaBox box) {
    if (box == CupolaBox.None || rig.Door!.TankCount > 0)
      return false;
    string code = box == CupolaBox.Coke ? Coke : Pig;
    int count =
      box == CupolaBox.Coke
        ? ItemChargingBox.ItemMeasure
        : ItemChargingBox.MetalMeasure / ItemPig.PigUnits;
    return rig.Door.TryDeposit(
      new DummySlot(
        new ItemStack(rig.World.GetItem(new AssetLocation(code)), count)
      ),
      wholeStack: true
    );
  }

  /// <param name="FirstIron">Second of the first iron at the tap, -1 for none.</param>
  /// <param name="Idle">Second the furnace went Idle, -1 for never.</param>
  /// <param name="MetalLeft">Metal units still in the column when the run ended.</param>
  /// <param name="Coke">Coke boxes tipped; <param name="Tipped"/> counts the metal boxes.</param>
  private sealed record Heat(
    int FirstIron,
    int Idle,
    int MetalLeft,
    int Coke,
    bool EverDeep,
    int Tipped,
    int End
  );

  // Tips every ten seconds what the board names with an empty tank, metal only while the supply lasts, the first
  // `earlyCoke` coke boxes and `offBoard` metal boxes ahead of it. Each second the canal is emptied when `drain` is set.
  private static Heat Run(
    CupolaRig rig,
    int supply,
    int seconds,
    bool drain = true,
    int earlyCoke = 0,
    int offBoard = 0
  ) {
    int first = -1,
      idle = -1,
      end = -1,
      coke = 0,
      tipped = 0;
    bool deep = false;
    for (int s = 0; s < seconds; s++) {
      if (s % 10 == 0 && rig.Door!.TankCount == 0) {
        CupolaBox due = rig.Furnace.BoxDue(rig.Door.TankLoads);
        if (offBoard > 0) {
          offBoard--;
          due = CupolaBox.Metal;
        } else if (earlyCoke > 0) {
          earlyCoke--;
          due = CupolaBox.Coke;
        } else if (due == CupolaBox.Metal && tipped >= supply)
          due = CupolaBox.None;
        if (Tip(rig, due)) {
          if (due == CupolaBox.Coke)
            coke++;
          else
            tipped++;
        }
      }
      rig.Tick(1);
      deep |= rig.Furnace.BedBurningOff;
      if (first < 0 && rig.CastIronCanalUnits > 0)
        first = s;
      if (drain && rig.CastIronCanalUnits > 0)
        ReflectionHelpers.SetProperty(rig.CastIronCanal!, "CellAmount", 0);
      if (rig.State == FurnaceState.Idle) {
        idle = s;
        break;
      }
      if (tipped >= supply && rig.Door!.TankCount == 0 && MetalUnits(rig) == 0) {
        end = s;
        break;
      }
    }
    return new Heat(first, idle, MetalUnits(rig), coke, deep, tipped, end);
  }

  /// <summary>The board followed literally through the door from a lit bed at its call over the well, with the canal drained as the tap
  /// runs: the furnace never goes Idle with metal in the column, every box melts, and the coke the board calls reaches
  /// the bed. The runs complete at every supply up to the 140 boxes tried, at 20 C and at -10 C on one tub set.</summary>
  // Fails when the board's deep-bed call has no melt limit (mutant: BoxDue of fe3d654ea) or names metal over standing
  // coke (mutant: BoxDue of 23d038320), or counts a lit cupola's well in the call (mutant: the BlownIn test out of BedCallUnits).
  [Theory]
  [InlineData(20f, 20, 0)]
  [InlineData(20f, 60, 0)]
  [InlineData(20f, 140, 1)]
  [InlineData(-10f, 20, 0)]
  [InlineData(-10f, 60, 0)]
  [InlineData(-10f, 140, 1)]
  public void The_board_followed_to_the_letter_melts_every_box(
    float ambient,
    int supply,
    int coke
  ) {
    var rig = Lit(ambient, AtCall);

    Heat heat = Run(rig, supply, 40 * GameHour * 10);

    output.WriteLine(
      $"{ambient} C, {supply} boxes: first iron {heat.FirstIron} s, done {heat.End} s, coke boxes {heat.Coke}"
    );
    Assert.Equal(-1, heat.Idle);
    Assert.Equal(supply, heat.Tipped);
    Assert.Equal(0, heat.MetalLeft);
    Assert.Equal(coke, heat.Coke);
    Assert.False(heat.EverDeep);
  }

  /// <summary>With the iron tap plugged the pool rises to the tuyere band (about 8700 u) and the flooded tuyeres put
  /// the furnace out, about 389 s into the heat on one coke box over the well, with metal still in the column.</summary>
  // Fails when the flooded tuyeres no longer chill the furnace (mutant: ChillFloodedTuyeres returns at once).
  [Fact]
  public void An_undrained_pool_floods_the_tuyeres_and_puts_the_furnace_out() {
    var rig = Lit(20f, 2256);
    Heat heat = Run(rig, 40, 4 * GameHour * 10, drain: false);

    output.WriteLine(
      $"idle at {heat.Idle} s, {heat.MetalLeft} u of metal left, pool {rig.MoltenCastIron:F0} u"
    );
    Assert.InRange(heat.Idle, 300, 500);
    Assert.True(heat.MetalLeft > 0);
  }

  /// <summary>Twelve metal boxes on a lit bed of one coke box over the well, called by the board: no Idle, every box melts, at 20 C and -10 C.</summary>
  // Fails when the board calls coke on the deep bed (mutant: the deep-bed branch of BoxDue returns Coke): the box
  // stands over the metal and the iron is held out.
  [Theory]
  [InlineData(20f)]
  [InlineData(-10f)]
  public void Twelve_boxes_on_a_lit_bed_all_melt(float ambient) {
    var rig = Lit(ambient, 2256);

    Heat heat = Run(rig, 12, 4 * GameHour * 10, drain: false);

    output.WriteLine(
      $"{ambient} C: first iron {heat.FirstIron} s, done {heat.End} s"
    );
    Assert.Equal(-1, heat.Idle);
    Assert.Equal(12, heat.Tipped);
    Assert.Equal(0, heat.Coke);
    Assert.Equal(0, heat.MetalLeft);
  }

  /// <summary>A lit bed and seven metal boxes called by the board come to iron at the tap inside two game hours of the
  /// first charge, 173 s at 20 C (1.44 game hours), and the board calls no coke on it.</summary>
  // Fails when the board calls coke on the deep bed (mutant: the deep-bed branch of BoxDue returns Coke).
  [Fact]
  public void A_bed_and_seven_boxes_come_to_iron_inside_two_game_hours() {
    var rig = Lit(20f, AtCall);

    Heat heat = Run(rig, 7, 4 * GameHour, drain: false);

    output.WriteLine(
      $"first iron at {heat.FirstIron} s ({heat.FirstIron / (float)GameHour:F2} game hours)"
    );
    Assert.Equal(0, heat.Coke);
    Assert.False(heat.EverDeep);
    Assert.InRange(heat.FirstIron, 1, 2 * GameHour);
  }

  /// <summary>A coke box tipped against the board on the deep bed stands over the melting block and burns off at twelve
  /// times the bed's rate: the iron comes inside one game hour of the board's own.</summary>
  // Fails when the burn-off is removed (mutant: BurnPastZone's `left` is 0): the box holds the iron out for hours.
  [Fact]
  public void A_coke_box_tipped_against_the_board_on_a_deep_bed_costs_under_an_hour() {
    Heat called = Run(Lit(20f, 2256), 7, 4 * GameHour, drain: false);

    Heat early = Run(
      Lit(20f, 2256),
      7,
      4 * GameHour,
      drain: false,
      earlyCoke: 1
    );

    output.WriteLine(
      $"called {called.FirstIron} s, early coke {early.FirstIron} s"
    );
    Assert.True(early.EverDeep);
    Assert.InRange(
      early.FirstIron,
      called.FirstIron,
      called.FirstIron + GameHour
    );
  }

  /// <summary>Sixteen metal boxes tipped against the board on a 300 u bed leave the board naming no box and the
  /// door's block info showing the run-down line; ten metal boxes and then a coke box tipped against the board strand
  /// the furnace Idle with metal in the column, and the info says the coke has to come down first.</summary>
  // Fails when the door leaves out the info lines (mutant: BoardWaitLine returns null).
  [Fact]
  public void Coke_tipped_against_the_board_over_cold_metal_on_a_low_bed_strands() {
    var loaded = Lit(20f, 300, well: false);
    Run(loaded, 0, 170, drain: false, offBoard: 16);
    string loadedInfo = InfoOf(loaded);
    var rig = Lit(20f, 300, well: false);

    Heat heat = Run(
      rig,
      0,
      4 * GameHour * 10,
      drain: false,
      earlyCoke: 1,
      offBoard: 10
    );

    output.WriteLine($"idle at {heat.Idle} s with {heat.MetalLeft} u of metal");
    Assert.Equal(CupolaBox.None, loaded.Furnace.BoxDue([]));
    Assert.Contains(IiexLang.CupolaInfoRundown, loadedInfo);
    Assert.DoesNotContain(IiexLang.CupolaInfoCokedown, loadedInfo);
    Assert.True(heat.Idle > 0);
    Assert.True(heat.MetalLeft > 0);
    Assert.Equal(CupolaBox.None, rig.Furnace.BoxDue([]));
    Assert.Contains(IiexLang.CupolaInfoMetalattuyeres, InfoOf(rig));
  }

  /// <summary>A cupola gone out with coke stranded over cold metal still reads the light-it line at its door, and a
  /// flame held on its open iron tap is refused by name: no coke at the tuyeres, the furnace stays out and the door's
  /// line is unchanged.</summary>
  // Fails when TryIgniteCharge lights a charge whose lowest band is metal (the held flame then blows the furnace in).
  [Fact]
  public void A_flame_held_on_the_open_tap_of_a_stranded_cupola_names_the_coke_it_lacks() {
    var rig = Lit(20f, 300, well: false);
    Run(rig, 0, 4 * GameHour * 10, drain: false, earlyCoke: 1, offBoard: 10);
    Assert.Equal(FurnaceState.Idle, rig.State);
    Assert.False(rig.Furnace.BlownIn);
    rig.Furnace.IronHole.SetPlugged(false);
    TestPlayer player = rig.World.Player();
    player.Hold(BlowInRig.LitTorch(rig.World));
    player.Player.CurrentBlockSelection.Returns(
      new BlockSelection {
        Position = rig.Furnace.IronHole.Pos.Copy(),
        Face = BlockFacing.NORTH,
      }
    );

    EnumIgniteState state = FurnaceTapVerbs.TryIgnite(
      player.Entity,
      rig.Furnace.Pos,
      0f
    );
    EnumHandling handling = EnumHandling.PassThrough;
    FurnaceTapVerbs.IgniteOver(
      player.Entity,
      rig.Furnace.Pos,
      FurnaceTapVerbs.IgniteHoldSeconds,
      ref handling
    );

    Assert.Equal(EnumIgniteState.NotIgnitablePreventDefault, state);
    Assert.False(rig.Furnace.BlownIn);
    player
      .ServerPlayer!.Received()
      .SendIngameError(
        "iiex-tapnocoke",
        Arg.Any<string>(),
        Arg.Any<object[]>()
      );
    Assert.Contains(IiexLang.CupolaInfoMetalattuyeres, InfoOf(rig));
  }

  // Fails when a furnace never lit stands at 20 C whatever the air is, and reads as cooling in colder air.
  [Theory]
  [InlineData(-10f)]
  [InlineData(35f)]
  public void A_furnace_never_lit_reads_unlit_in_any_air(float ambient) {
    var rig = new CupolaRig(charge: -1).WithTunnelDoor();
    rig.World.Accessor.GetClimateAt(
        Arg.Any<BlockPos>(),
        Arg.Any<EnumGetClimateMode>(),
        Arg.Any<double>()
      )
      .Returns(_ => new ClimateCondition { Temperature = ambient });
    rig.World.Accessor.GetClimateAt(
        Arg.Any<BlockPos>(),
        Arg.Any<EnumGetClimateMode>()
      )
      .Returns(_ => new ClimateCondition { Temperature = ambient });
    FurnaceClock.Jump(rig.Furnace, 1.0);

    Assert.Contains(IiexLang.BfStateUnlit, InfoOf(rig));
    Assert.DoesNotContain("cooling", InfoOf(rig));
  }

  // Fails when a saved temperature does not load.
  [Fact]
  public void A_heated_furnace_still_says_cooling_after_a_load() {
    var rig = new CupolaRig(charge: -1).WithTunnelDoor();
    ReflectionHelpers.SetProperty(rig.Furnace, "_internalTemp", 500f);
    var tree = new TreeAttribute();
    rig.Furnace.ToTreeAttributes(tree);
    ReflectionHelpers.SetProperty(rig.Furnace, "_internalTemp", -50f);

    rig.Furnace.FromTreeAttributes(tree, rig.World.World);

    Assert.Contains("cooling", InfoOf(rig));
    Assert.DoesNotContain(IiexLang.BfStateUnlit, InfoOf(rig));
  }

  private static string InfoOf(CupolaRig rig) {
    var sb = new System.Text.StringBuilder();
    rig.Door!.GetBlockInfo(Substitute.For<IPlayer>(), sb);
    return sb.ToString();
  }
}

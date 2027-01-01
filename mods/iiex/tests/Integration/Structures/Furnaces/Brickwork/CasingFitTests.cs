using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The casing irons' click behaviour as the loaded game attaches it.</summary>
public class CasingFitTests {
  private static PuddlingCasingLayout.Row RowAt(int x, int y, int z) =>
    PuddlingCasingLayout.Rows.Single(r => r.Cell.Equals(new Vec3i(x, y, z)));

  private static IEnumerable<(string Code, int Count)> Dropped(
    TestWorld world
  ) =>
    world
      .Spawns.GroupBy(s => s.Stack.Collectible.Code.ToString())
      .Select(g => (g.Key, g.Sum(s => s.Stack.StackSize)))
      .OrderBy(d => d.Key);

  // Fails when a held button cases again or says its refusal again (mutant: no HeldPress.Repeats in
  // CollectibleBehaviorCasingIron).
  [Fact]
  public void CasingFit_AHeldButtonCasesNothingAndSaysNoSecondLine() {
    CasingRig rig = CasingRig.Stand();
    var behavior = new CollectibleBehaviorCasingIron(rig.Plates);
    TestPlayer player = rig.Player;
    (EnumHandHandling, EnumHandling) Press(bool firstEvent) {
      var handHandling = EnumHandHandling.NotHandled;
      var handling = EnumHandling.PassThrough;
      behavior.OnHeldInteractStart(
        player.ActiveSlot,
        player.Entity,
        new BlockSelection { Position = rig.At(new Vec3i(-3, 1, 0)) },
        null!,
        firstEvent,
        ref handHandling,
        ref handling
      );
      return (handHandling, handling);
    }
    var repeat = (
      EnumHandHandling.PreventDefault,
      EnumHandling.PreventSubsequent
    );
    player.ActiveSlot.Itemstack = new ItemStack(rig.Plates, 10);

    Assert.Equal(repeat, Press(false));
    Assert.Equal(10, player.ActiveSlot.StackSize);
    Assert.Equal(0, rig.Fitted);

    // One plate is too few: the press is refused aloud.
    player.ActiveSlot.Itemstack = new ItemStack(rig.Plates, 1);
    using var ear = new HeldPressEar(rig.World, player);
    Press(true);
    Assert.Equal(1, ear.Lines);

    Assert.Equal(repeat, Press(false));
    Assert.Equal(1, ear.Lines);
  }

  // Fails when an arg of the too-few refusal is dropped or swapped: the counts the player is told are not the piece's
  // needs against the hand and the pack.
  [Fact]
  public void CasingFit_TooFewNamesTheNeedsAgainstWhatIsInHand() {
    CasingRig rig = CasingRig.Stand(bolts: 0);

    Assert.False(
      rig.Click(rig.Plates, 1, new Vec3i(-3, 1, 0), out _, out object[] args)
    );
    Assert.Equal(new object[] { 4L, 1L, 1L, 0L }, args);

    CasingRig plated = CasingRig.Stand();
    FitTo(plated, FurnaceCasing.PlatesFit);
    Assert.False(
      plated.Click(
        plated.Stay,
        2,
        new Vec3i(-2, 1, -2),
        out _,
        out object[] stayArgs
      )
    );
    Assert.Equal(2L, stayArgs[2]);
    Assert.Equal(200L, stayArgs[3]);
    Assert.True((long)stayArgs[0] > 2L);
  }

  // Fails when the plates-first refusal drops the wall or its count of bare cells.
  [Fact]
  public void CasingFit_PlatesFirstNamesTheWallAndItsBareCells() {
    CasingRig rig = CasingRig.Stand();
    PuddlingCasingLayout.Row clicked = RowAt(-2, 1, -2);
    int bare = PuddlingCasingLayout.Rows.Count(r =>
      r.Part == clicked.Part
      && r.Side == clicked.Side
      && FurnaceCasing.KindOf(r.Kind).ReachableFits[0]
        == FurnaceCasing.PlatesFit
    );

    Assert.False(
      rig.Click(
        rig.Stay,
        20,
        new Vec3i(-2, 1, -2),
        out string failure,
        out object[] args
      )
    );

    Assert.Equal(CasingFit.PlatesFirstCode, failure);
    Assert.Equal(2, args.Length);
    Assert.Contains("north", (string)args[0]);
    Assert.Equal(bare, args[1]);
  }

  // Fails when a corner's bolt take is removed: the course fits for plates alone.
  [Fact]
  public void CasingFit_APlatedCornerPaysABundle() {
    CasingRig rig = CasingRig.Stand(bolts: 20);

    Assert.True(rig.Click(rig.Plates, 10, new Vec3i(-3, 1, 0), out _));

    PartCasing fire = rig.FirePart.Casing;
    Assert.Equal(FurnaceCasing.PlatesFit, fire.FitOf(RowAt(-3, 1, 0)));
    Assert.Equal(FurnaceCasing.PlatesFit, fire.FitOf(RowAt(-1, 1, 0)));
    Assert.Equal(2, rig.Fitted);
    Assert.Equal(4, rig.Count(rig.Plates));
    Assert.Equal(19, rig.Count(rig.Bolt));
  }

  // Fails when a plain casing plate takes a bolt: casing's plate bolts set to 4, the course pays 2.
  [Fact]
  public void CasingFit_PlainPlatesPayNoBolts() {
    CasingRig rig = CasingRig.Stand(bolts: 20);

    Assert.True(rig.Click(rig.Plates, 10, new Vec3i(0, 1, -2), out _));

    PartCasing hearth = rig.Furnace.Casing;
    Assert.Equal(FurnaceCasing.PlatesFit, hearth.FitOf(RowAt(0, 1, -2)));
    Assert.Equal(FurnaceCasing.PlatesFit, hearth.FitOf(RowAt(1, 1, -2)));
    Assert.Equal(2, rig.Fitted);
    Assert.Equal(6, rig.Count(rig.Plates));
    Assert.Equal(20, rig.Count(rig.Bolt));
  }

  // Fails when the plates are paid before the bolts are checked: a corner with no bolt to pay is plated anyway.
  [Fact]
  public void CasingFit_ACornerShortOfBoltsStaysBare() {
    CasingRig rig = CasingRig.Stand(bolts: 0);

    Assert.True(rig.Click(rig.Plates, 10, new Vec3i(-3, 1, 0), out _));

    PartCasing fire = rig.FirePart.Casing;
    Assert.Equal("", fire.FitOf(RowAt(-3, 1, 0)));
    Assert.Equal(FurnaceCasing.PlatesFit, fire.FitOf(RowAt(-1, 1, 0)));
    Assert.Equal(1, rig.Fitted);
    Assert.Equal(8, rig.Count(rig.Plates));
    Assert.Equal(0, rig.Count(rig.Bolt));
  }

  // Fails when the off-hand check is dropped: a hammer fits.
  [Fact]
  public void CasingFit_NeedsOffhandWrench() {
    CasingRig rig = CasingRig.Stand();
    Item hammer = rig.World.RegisterItem("game:hammer-iron");
    hammer.StorageFlags =
      EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand;
    rig.Player.HoldOffHand(new ItemStack(hammer));

    Assert.False(
      rig.Click(rig.Plates, 10, new Vec3i(0, 1, -2), out string failure)
    );
    Assert.Equal(CasingFit.WrenchCode, failure);
    Assert.Equal(0, rig.Fitted);

    rig.Player.HoldOffHand(new ItemStack(rig.Wrench));
    Assert.True(rig.Click(rig.Plates, 10, new Vec3i(0, 1, -2), out _));
  }

  private static List<string> ErrorsSaidTo(TestPlayer player) {
    var errors = new List<string>();
    ((IServerPlayer)player.Player)
      .When(p =>
        p.SendIngameError(
          Arg.Any<string>(),
          Arg.Any<string>(),
          Arg.Any<object[]>()
        )
      )
      .Do(ci => errors.Add(ci.ArgAt<string>(0)));
    return errors;
  }

  // Fails when the firebox takes a click with a casing iron in hand: it answers true and calls the iron no fuel.
  [Theory]
  [InlineData(EnumAppSide.Server)]
  [InlineData(EnumAppSide.Client)]
  public void The_firebox_leaves_a_casing_iron_click_to_the_iron(
    EnumAppSide side
  ) {
    CasingRig rig = CasingRig.Stand();
    rig.World.World.Side.Returns(side);
    List<string> errors = ErrorsSaidTo(rig.Player);
    BlockPos filler = rig.FirePart.CellPos(RowAt(-1, 0, -2));
    bool Click(Block block, BlockPos at) =>
      block.OnBlockInteractStart(
        rig.World.World,
        rig.Player.Player,
        new BlockSelection {
          Position = at.Copy(),
          SelectionBoxId = BlockPuddlingFirebox.MouthControl,
        }
      );

    foreach (Item iron in new[] { rig.Plates, rig.Stay, rig.Band }) {
      rig.Player.Hold(new ItemStack(iron));
      Assert.False(Click(rig.Fire.Block, rig.Fire.Pos));
      Assert.False(Click(rig.World.Filler, filler));
    }
    Assert.Empty(errors);

    rig.Player.Hold(new ItemStack(rig.World.RegisterItem("game:ingot-iron")));
    Assert.True(Click(rig.Fire.Block, rig.Fire.Pos));
    Assert.True(Click(rig.World.Filler, filler));
    Assert.Equal(
      side == EnumAppSide.Server
        ? ["iiex-firebox-notfuel", "iiex-firebox-notfuel"]
        : [],
      errors
    );
  }

  // Fails when the hearth swallows a click with a casing iron or an item it has no use for on a cell with no bed
  // row or door, or lets a casing iron on a bed or door cell through (mutant: IronOf dropped from its answer).
  [Theory]
  [InlineData(EnumAppSide.Server)]
  [InlineData(EnumAppSide.Client)]
  public void The_hearth_leaves_a_casing_iron_click_to_the_iron_off_the_bed_and_door(
    EnumAppSide side
  ) {
    CasingRig rig = CasingRig.Stand();
    rig.World.World.Side.Returns(side);
    BlockPos casing = rig.Furnace.CellPos(RowAt(0, 1, -2));
    bool Through(BlockPos at) =>
      rig.World.Filler.OnBlockInteractStart(
        rig.World.World,
        rig.Player.Player,
        new BlockSelection { Position = at.Copy() }
      );
    bool At(int x, int y, int z, string? box = null) =>
      ((IFillerInteractionTarget)rig.Furnace.Block).OnFillerInteractStart(
        rig.World.World,
        rig.Player.Player,
        new BlockSelection {
          Position = rig.Furnace.Pos.Copy(),
          SelectionBoxId = box,
        },
        rig.Furnace.Pos.AddCopy(x, y, z)
      );

    foreach (Item iron in new[] { rig.Plates, rig.Stay, rig.Band }) {
      rig.Player.Hold(new ItemStack(iron));
      Assert.False(Through(casing));
      Assert.True(At(0, 0, -1, BlockPuddlingHearth.BedControl));
      Assert.True(At(0, 2, 0));
    }

    rig.Player.Hold(new ItemStack(rig.World.RegisterItem("game:ingot-iron")));
    Assert.False(Through(casing));
  }

  // Fails when the built gate is dropped: a part with construction left takes plates.
  [Fact]
  public void CasingFit_NeedsBuiltPart() {
    CasingRig rig = CasingRig.Stand(fireBuilt: false);

    Assert.False(
      rig.Click(rig.Plates, 10, new Vec3i(-2, 0, -2), out string failure)
    );

    Assert.Equal(CasingFit.UnbuiltCode, failure);
    Assert.Equal(0, rig.Fitted);
    Assert.Equal(10, rig.Count(rig.Plates));
  }

  // Fails when the course filter on y is removed: the click on the lower course fits the upper one too.
  [Fact]
  public void CasingFit_OneCourse() {
    CasingRig rig = CasingRig.Stand();

    Assert.True(rig.Click(rig.Plates, 20, new Vec3i(0, 0, -2), out _));

    PartCasing hearth = rig.Furnace.Casing;
    Assert.Equal(FurnaceCasing.PlatesFit, hearth.FitOf(RowAt(0, 0, -2)));
    Assert.Equal(FurnaceCasing.PlatesFit, hearth.FitOf(RowAt(1, 0, -2)));
    Assert.Equal("", hearth.FitOf(RowAt(0, 1, -2)));
    Assert.Equal("", hearth.FitOf(RowAt(1, 1, -2)));
    Assert.Equal(2, rig.Fitted);
  }

  // Fails when the part filter is removed: the fire end's course also pays the hearth's cells of its wall and level.
  [Fact]
  public void CasingFit_StaysInItsPart() {
    CasingRig rig = CasingRig.Stand();

    Assert.True(rig.Click(rig.Plates, 20, new Vec3i(-1, 0, -2), out _));

    Assert.Equal(
      0,
      rig.Furnace.Casing.Rows.Count(r => rig.Furnace.Casing.FitOf(r) != "")
    );
    Assert.Equal(
      3,
      rig.FirePart.Casing.Rows.Count(r => rig.FirePart.Casing.FitOf(r) != "")
    );
    Assert.Equal(12, rig.Count(rig.Plates));
  }

  // Fails when the band's code stays rod-iron in IronOf: the rod-only cell takes no band, or when the rod pays a bundle at each end cell: 3 bolts left.
  [Fact]
  public void CasingFit_RodPaysBand() {
    CasingRig rig = CasingRig.Stand(bolts: 5);
    FitTo(rig, FurnaceCasing.StayFit);

    Assert.True(rig.Click(rig.Band, 3, new Vec3i(1, 2, 0), out _));

    Assert.Equal(
      FurnaceCasing.RodFit,
      rig.Furnace.Casing.FitOf(RowAt(1, 2, 0))
    );
    Assert.Equal(
      FurnaceCasing.RodFit,
      rig.Furnace.Casing.FitOf(RowAt(1, 2, -2))
    );
    Assert.Equal(1, rig.Count(rig.Band));
    Assert.Equal(4, rig.Count(rig.Bolt));
  }

  private static IEnumerable<(
    ICasingPart Part,
    PuddlingCasingLayout.Row Row
  )> Cased(CasingRig rig) =>
    new[] { (ICasingPart)rig.Furnace, rig.FirePart }.SelectMany(p =>
      p.Casing.Rows.Select(r => (p, r))
    );

  private static void FitTo(CasingRig rig, string fit) {
    int goal = System.Array.IndexOf(FurnaceCasing.Fits, fit);
    foreach (var (part, row) in Cased(rig)) {
      string[] reach = FurnaceCasing
        .KindOf(row.Kind)
        .ReachableFits.Where(f =>
          System.Array.IndexOf(FurnaceCasing.Fits, f) <= goal
        )
        .ToArray();
      if (reach.Length > 0)
        part.Casing.Set(row, reach[^1]);
    }
  }

  private static BlockPos[] Held(CasingRig rig, string fit) =>
    [
      .. Cased(rig)
        .Where(c => c.Part.Casing.FitOf(c.Row) == fit)
        .Select(c => c.Part.CellPos(c.Row)),
    ];

  // Fails when the stay's filter is the course: the click on a plated cell fits the wall's level and not its column.
  [Fact]
  public void CasingFit_StayFitsItsBuckstay() {
    CasingRig rig = CasingRig.Stand();
    FitTo(rig, FurnaceCasing.PlatesFit);

    Assert.True(rig.Click(rig.Stay, 20, new Vec3i(-2, 1, -2), out _));

    Assert.Equal(
      new[] { new Vec3i(-2, 0, -2), new Vec3i(-2, 1, -2), new Vec3i(-2, 2, -2) }
        .Select(rig.At)
        .OrderBy(p => p.Y),
      Held(rig, FurnaceCasing.StayFit).OrderBy(p => p.Y)
    );
    Assert.Equal(17, rig.Count(rig.Stay));
    Assert.Equal(200, rig.Count(rig.Bolt));
  }

  // Fails when the rod's filter is the course: the click on the west end fits the north wall's level and not the rod across.
  [Fact]
  public void CasingFit_RodFitsOneTieRod() {
    CasingRig rig = CasingRig.Stand();
    FitTo(rig, FurnaceCasing.StayFit);

    Assert.True(rig.Click(rig.Band, 10, new Vec3i(-3, 2, -1), out _));

    Assert.Equal(
      new[] { new Vec3i(-3, 2, -2), new Vec3i(-3, 2, -1), new Vec3i(-3, 2, 0) }
        .Select(rig.At)
        .OrderBy(p => p.Z),
      Held(rig, FurnaceCasing.RodFit).OrderBy(p => p.Z)
    );
    Assert.Equal(7, rig.Count(rig.Band));
  }

  // Fails when the preview plots the course whatever the iron: the stay and rod previews name the wall's level.
  [Theory]
  [InlineData("plates", "", 0, 0, -2)]
  [InlineData("stay", "plates", -2, 1, -2)]
  [InlineData("rod", "stay", -3, 2, -1)]
  public void CasingFit_PreviewNamesTheCellsTheClickFits(
    string iron,
    string before,
    int x,
    int y,
    int z
  ) {
    CasingRig rig = CasingRig.Stand();
    if (before != "")
      FitTo(rig, before);
    CasingIron held = iron switch {
      "plates" => CasingIron.Plates,
      "stay" => CasingIron.Stay,
      _ => CasingIron.Rod,
    };
    Item item = iron switch {
      "plates" => rig.Plates,
      "stay" => rig.Stay,
      _ => rig.Band,
    };
    var cell = new Vec3i(x, y, z);
    BlockPos[] was = Held(rig, iron);

    var (change, refuse) = rig.Preview(held, cell);
    Assert.True(rig.Click(item, 40, cell, out _));

    BlockPos[] fitted = [.. Held(rig, iron).Except(was)];
    Assert.NotEmpty(fitted);
    Assert.Equal(
      fitted.OrderBy(p => (p.X, p.Y, p.Z)),
      change.OrderBy(p => (p.X, p.Y, p.Z))
    );
    Assert.Empty(refuse);
  }

  // Fails when a filler that is no cased row reads no part, or when the nearest cell lacking the iron is not the one named: the fire-hole cell tints nothing or a done course.
  [Fact]
  public void CasingFit_PreviewFromACellThatTakesNoCasingNamesTheNextFit() {
    CasingRig rig = CasingRig.Stand();
    var fireHole = new Vec3i(-2, 1, 0);
    rig.World.Place(
      rig.At(fireHole),
      rig.World.Filler,
      new BlockEntityStructureFiller { Principal = rig.Fire.Pos.Copy() }
    );

    var (change, refuse) = rig.Preview(CasingIron.Plates, fireHole);

    Assert.Equal(
      new[] { new Vec3i(-3, 1, 0), new Vec3i(-1, 1, 0) }
        .Select(rig.At)
        .OrderBy(p => p.X),
      change.OrderBy(p => p.X)
    );
    Assert.Empty(refuse);

    foreach (Vec3i done in new[] { new Vec3i(-3, 1, 0), new Vec3i(-1, 1, 0) })
      rig.FirePart.Casing.Set(
        RowAt(done.X, done.Y, done.Z),
        FurnaceCasing.PlatesFit
      );
    var (next, _) = rig.Preview(CasingIron.Plates, fireHole);
    Assert.Equal(
      new[] { new Vec3i(-3, 0, 0), new Vec3i(-2, 0, 0), new Vec3i(-1, 0, 0) }
        .Select(rig.At)
        .OrderBy(p => p.X),
      next.OrderBy(p => p.X)
    );

    FitTo(rig, FurnaceCasing.PlatesFit);
    var (stays, _) = rig.Preview(CasingIron.Stay, fireHole);
    Assert.Equal(
      new[] { new Vec3i(-3, 0, 0), new Vec3i(-3, 1, 0), new Vec3i(-3, 2, 0) }
        .Select(rig.At)
        .OrderBy(p => p.Y),
      stays.OrderBy(p => p.Y)
    );
  }

  // Fails when a fitted cell is neither left out of the nearest search nor skipped by the plot: a fully fitted part still tints.
  [Fact]
  public void CasingFit_PreviewFromACellWithNothingLeftShowsNothing() {
    CasingRig rig = CasingRig.Stand();
    var fireHole = new Vec3i(-2, 1, 0);
    rig.World.Place(
      rig.At(fireHole),
      rig.World.Filler,
      new BlockEntityStructureFiller { Principal = rig.Fire.Pos.Copy() }
    );
    CasingRig.FitParts(rig.Furnace, rig.FirePart);

    foreach (CasingIron iron in System.Enum.GetValues<CasingIron>()) {
      var (change, refuse) = rig.Preview(iron, fireHole);
      Assert.Empty(change);
      Assert.Empty(refuse);
    }
    var (farChange, farRefuse) = rig.Preview(
      CasingIron.Plates,
      new Vec3i(20, 0, 20)
    );
    Assert.Empty(farChange);
    Assert.Empty(farRefuse);
  }

  private static CasingRig StandWithFireHole(
    out Vec3i fireHole,
    int bolts = 200
  ) {
    CasingRig rig = CasingRig.Stand(bolts: bolts);
    fireHole = new Vec3i(-2, 1, 0);
    rig.World.Place(
      rig.At(fireHole),
      rig.World.Filler,
      new BlockEntityStructureFiller { Principal = rig.Fire.Pos.Copy() }
    );
    return rig;
  }

  // Fails when a click on a cell that takes no casing is left to vanilla: the tinted cells stay unfitted, or the
  // click on a fitted part is passed on instead of refused.
  [Fact]
  public void CasingFit_ClickFromACellThatTakesNoCasingFitsTheNextSet() {
    CasingRig rig = StandWithFireHole(out Vec3i fireHole);
    BlockPos at = rig.At(fireHole);
    var (change, _) = rig.Preview(CasingIron.Plates, fireHole);

    Assert.True(CasingFit.IsCasingCell(rig.World.World, at));
    Assert.True(
      rig.Click(rig.Plates, 20, fireHole, out string failure),
      failure
    );

    Assert.Equal(
      change.OrderBy(p => p.X),
      Held(rig, FurnaceCasing.PlatesFit).OrderBy(p => p.X)
    );
    int paid = Cased(rig)
      .Where(c => c.Part.Casing.FitOf(c.Row) == FurnaceCasing.PlatesFit)
      .Sum(c => FurnaceCasing.KindOf(c.Row.Kind).Plates);
    Assert.True(paid > 0);
    Assert.Equal(20 - paid, rig.Count(rig.Plates));

    CasingRig.FitParts(rig.Furnace, rig.FirePart);
    Assert.False(rig.Click(rig.Plates, 20, fireHole, out failure));
    Assert.Equal(CasingFit.DoneCode, failure);
  }

  // Fails when the wrench or the bolts are not asked of a click on a cell that takes no casing: it fits, or falls
  // through to vanilla with no reason.
  [Fact]
  public void CasingFit_ClickFromACellThatTakesNoCasingNeedsTheWrenchAndBolts() {
    CasingRig rig = StandWithFireHole(out Vec3i fireHole);
    Item hammer = rig.World.RegisterItem("game:hammer-iron");
    hammer.StorageFlags =
      EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand;
    rig.Player.HoldOffHand(new ItemStack(hammer));

    Assert.False(rig.Click(rig.Plates, 20, fireHole, out string failure));
    Assert.Equal(CasingFit.WrenchCode, failure);
    Assert.Equal(0, rig.Fitted);
    Assert.Equal(20, rig.Count(rig.Plates));

    CasingRig unbolted = StandWithFireHole(out _, bolts: 0);
    Assert.True(unbolted.Click(unbolted.Plates, 20, fireHole, out _));
    Assert.True(unbolted.Fitted > 0);
    Assert.All(
      Cased(unbolted).Where(c => unbolted.FirePart.Casing.FitOf(c.Row) != ""),
      c => Assert.DoesNotContain("corner", c.Row.Kind)
    );
  }

  // Fails when the skip of a cell at its goal is removed: a buckstay click refits a rodded cell as a stay.
  [Fact]
  public void CasingFit_FittedSetRefusesAndChargesNothing() {
    CasingRig rig = CasingRig.Stand();
    CasingRig.FitParts(rig.Furnace, rig.FirePart);
    int bolts = rig.Count(rig.Bolt);

    Assert.False(
      rig.Click(rig.Stay, 20, new Vec3i(-3, 2, -1), out string failure)
    );

    Assert.Equal(CasingFit.DoneCode, failure);
    Assert.Equal(20, rig.Count(rig.Stay));
    Assert.Equal(bolts, rig.Count(rig.Bolt));
    Assert.Equal(
      FurnaceCasing.RodFit,
      rig.FirePart.Casing.FitOf(RowAt(-3, 2, -1))
    );
  }

  // Fails when a buckstay or band is paid per cell: one band or two lengths fit part of the run and are charged.
  [Fact]
  public void CasingFit_AShortStackFitsNoPartOfAnIron() {
    CasingRig rig = CasingRig.Stand();
    FitTo(rig, FurnaceCasing.StayFit);
    int bolts = rig.Count(rig.Bolt);

    Assert.False(
      rig.Click(rig.Band, 1, new Vec3i(-3, 2, -1), out string failure)
    );

    Assert.Equal(CasingFit.TooFewCode, failure);
    Assert.Empty(Held(rig, FurnaceCasing.RodFit));
    Assert.Equal(1, rig.Count(rig.Band));
    Assert.Equal(bolts, rig.Count(rig.Bolt));

    CasingRig plated = CasingRig.Stand();
    FitTo(plated, FurnaceCasing.PlatesFit);
    Assert.False(
      plated.Click(plated.Stay, 2, new Vec3i(-2, 1, -2), out failure)
    );
    Assert.Equal(CasingFit.TooFewCode, failure);
    Assert.Empty(Held(plated, FurnaceCasing.StayFit));
    Assert.Equal(2, plated.Count(plated.Stay));
  }

  // Fails when a run with a cell short of an earlier iron fits the cells that are ready: the band goes on two cells
  // of a run whose third lacks its buckstay.
  [Fact]
  public void CasingFit_AnIronWaitsForEveryCellOfItsRun() {
    CasingRig rig = CasingRig.Stand();
    FitTo(rig, FurnaceCasing.StayFit);
    rig.FirePart.Casing.Set(RowAt(-3, 2, 0), FurnaceCasing.PlatesFit);
    int bolts = rig.Count(rig.Bolt);

    Assert.False(
      rig.Click(rig.Band, 10, new Vec3i(-3, 2, -1), out string failure)
    );

    Assert.Equal(CasingFit.StaysFirstCode, failure);
    Assert.Empty(Held(rig, FurnaceCasing.RodFit));
    Assert.Equal(10, rig.Count(rig.Band));
    Assert.Equal(bolts, rig.Count(rig.Bolt));
  }

  // Fails when CasingCells stops after the hearth's rows: the fire end's cells are missing at the rotated places.
  [Fact]
  public void CasingCells_ResolveFromParts() {
    CasingRig rig = CasingRig.Stand("east");

    var cells = rig.Furnace.CasingCells().ToList();

    Assert.Equal(
      7,
      cells.Count(c => c.Row.Part == PuddlingCasingLayout.HearthPart)
    );
    Assert.Equal(
      19,
      cells.Count(c => c.Row.Part == PuddlingCasingLayout.FirePart)
    );
    foreach (var (row, cell, _) in cells) {
      ICasingPart part =
        row.Part == PuddlingCasingLayout.FirePart ? rig.FirePart : rig.Furnace;
      Assert.Equal(part.CellPos(row), cell);
      Assert.Equal(row, rig.Furnace.CasingCellAt(cell)!.Value.Row);
    }
    Assert.Equal(
      new BlockPos(2, 16, 0),
      rig.Furnace.CasingCells().First(c => c.Row == RowAt(0, 0, -2)).Cell
    );
  }

  // Fails when the bolts are left out of the drop: the stays and plates come back and the bolts do not.
  [Fact]
  public void BreakReturnsPaidIrons() {
    CasingRig rig = CasingRig.Stand();
    foreach (
      PuddlingCasingLayout.Row row in rig
        .FirePart.Casing.Rows.Where(r => r.Kind == "casing")
        .Take(2)
    )
      rig.FirePart.Casing.Set(row, FurnaceCasing.StayFit);
    rig.FirePart.Casing.Set(RowAt(-3, 0, -2), FurnaceCasing.PlatesFit);

    rig.Fire.Block.OnBlockBroken(
      rig.World.World,
      rig.Fire.Pos,
      rig.Player.Player
    );

    Assert.Equal(
      [
        (CasingFit.BoltCode, 1),
        ("iiex:castbuckstay", 2),
        ("iiex:castplate-casing", 8),
      ],
      Dropped(rig.World)
    );
  }

  // Fails when the hearth's break leaves its casing out: the cells' irons vanish with the hearth; or the two ends of a tie-rod give back a bundle each.
  [Fact]
  public void BreakReturnsPaidIrons_Hearth() {
    CasingRig rig = CasingRig.Stand();
    rig.Furnace.Casing.Set(RowAt(0, 1, -2), FurnaceCasing.StayFit);
    rig.Furnace.Casing.Set(RowAt(1, 2, -2), FurnaceCasing.RodFit);
    rig.Furnace.Casing.Set(RowAt(1, 2, 0), FurnaceCasing.RodFit);

    rig.Furnace.OnBlockBroken(rig.Player.Player);

    Assert.Equal(
      [
        ("iiex:band", 2),
        (CasingFit.BoltCode, 1),
        ("iiex:castbuckstay", 2),
        ("iiex:castplate-casing", 4),
      ],
      Dropped(rig.World)
        .Where(d => d.Code.StartsWith("iiex:"))
        .OrderBy(d => d.Code)
    );
  }

  // Fails when the casing term is removed from the furnace's light: it catches over a cell still plain brick.
  [Fact]
  public void Run_waits_for_casing() {
    CasingRig rig = CasingRig.Stand();
    Item coke = rig.World.RegisterItem("game:coke");
    var box = new BlockEntityFirebox { Pos = new BlockPos(0, 17, 0) };
    var bed = new BEBehaviorFuelBed(box);
    bed.TryAdd(new ItemStack(coke, 4), 4);
    object handle = new List<(BlockPos pos, BEBehaviorFuelBed bed)>
    {
      (box.Pos, bed),
    };
    bool Lights() =>
      (bool)ReflectionHelpers.Invoke(rig.Furnace, "TryIgniteCharge", handle)!;

    Assert.False(Lights());
    CasingRig.Complete(rig.World, rig.Furnace, rig.FirePart);
    Assert.True(Lights());
    rig.FirePart.Casing.Set(RowAt(-3, 0, -2), FurnaceCasing.PlatesFit);
    Assert.False(Lights());
    rig.FirePart.Casing.Set(
      RowAt(-3, 0, -2),
      FurnaceCasing.KindOf("casingcornerw").LastFit
    );
    Assert.True(Lights());
  }

  // Fails when the board reads the heat's steps over an unfinished casing (mutant: StepOf ignores cased) or keeps
  // naming the casing once every cell is fitted (mutant: the cased test inverted).
  [Fact]
  public void The_heat_board_reads_fit_the_casing_until_the_casing_is_complete() {
    CasingRig rig = CasingRig.Stand();
    PuddlingHearth bed = rig.Furnace.Hearth;

    Assert.Equal(
      PuddlingHeatBoard.Step.Casing,
      PuddlingHeatBoard.StepOf(bed, false, false)
    );
    Assert.Equal(
      PuddlingHeatBoard.Step.Fettle,
      PuddlingHeatBoard.StepOf(bed, false, true)
    );

    var board = new StringBuilder();
    PuddlingHeatBoard.Append(board, PuddlingHeatBoard.Step.Casing, false);
    Assert.Contains(IiexLang.PuddlingboardCasing, board.ToString());
  }

  // Fails when the work lines stop naming the unfinished casing.
  [Fact]
  public void The_hud_names_an_unfinished_casing() {
    CasingRig rig = CasingRig.Stand();
    var hud = new StringBuilder();
    ReflectionHelpers.Invoke(rig.Furnace, "AppendWorkInfo", hud);
    Assert.Contains(IiexLang.PuddlingCasingunfinished, hud.ToString());

    CasingRig.Complete(rig.World, rig.Furnace, rig.FirePart);
    hud.Clear();
    ReflectionHelpers.Invoke(rig.Furnace, "AppendWorkInfo", hud);
    Assert.DoesNotContain(IiexLang.PuddlingCasingunfinished, hud.ToString());
  }

  // Fails when the hearth's mesh key leaves the fit map out: a fitted cell redraws from a stale mesh.
  [Fact]
  public void The_hearth_mesh_key_follows_the_fit_map() {
    CasingRig rig = CasingRig.Stand();
    string bare = rig.Furnace.MeshKey;

    rig.Furnace.Casing.Set(RowAt(0, 1, -2), FurnaceCasing.PlatesFit);

    Assert.NotEqual(bare, rig.Furnace.MeshKey);
  }

  // Fails when the fire end's mesh key leaves the fit map out.
  [Fact]
  public void The_firebox_mesh_key_follows_the_fit_map() {
    PartCasing a = new(PuddlingCasingLayout.FirePart);
    PartCasing b = new(PuddlingCasingLayout.FirePart);
    b.Set(RowAt(-2, 0, -2), FurnaceCasing.PlatesFit);

    Assert.NotEqual(
      BlockEntityPuddlingFirebox.MeshKeyOf(true, 6, 0, 0, 0, "t", a.Key),
      BlockEntityPuddlingFirebox.MeshKeyOf(true, 6, 0, 0, 0, "t", b.Key)
    );
  }

  // Fails when the fits are left out of the saved state: a reloaded furnace is plain brick again.
  [Fact]
  public void Casing_survives_a_reload() {
    CasingRig rig = CasingRig.Stand();
    rig.Furnace.Casing.Set(RowAt(0, 1, -2), FurnaceCasing.PlatesFit);
    rig.Furnace.Casing.Set(RowAt(1, 0, -2), FurnaceCasing.StayFit);
    var tree = new TreeAttribute();
    rig.Furnace.ToTreeAttributes(tree);

    BlockEntityPuddlingFurnace loaded = PuddlingBed.Furnace();
    loaded.FromTreeAttributes(tree, loaded.Api.World);

    Assert.Equal(rig.Furnace.Casing.Key, loaded.Casing.Key);
    Assert.Equal(FurnaceCasing.StayFit, loaded.Casing.FitOf(RowAt(1, 0, -2)));
  }

  private static StackFoot.Row FootAt(int x, int y, int z) =>
    StackFoot.Rows.Single(r => r.Cell.Equals(new Vec3i(x, y, z)));

  private static string FitAt(CasingRig rig, StackFoot.Row row) {
    string code = rig
      .World.GetBlock(rig.Furnace.FootCellPos(row))
      .Code.ToString();
    if (StackFoot.Bricks.Any(b => code == BandedBrick.PlacedCode(b)))
      return "laid";
    return StackFoot
        .KindOf(row.Kind)
        .ReachableFits.FirstOrDefault(f =>
          StackFoot.Bricks.Any(b =>
            code == StackFoot.CodeFor(row.Kind, rig.Furnace.FootSide(row), f, b)
          )
        )
      ?? code;
  }

  private static Dictionary<StackFoot.Row, string> Foot(CasingRig rig) =>
    StackFoot.Rows.ToDictionary(r => r, r => FitAt(rig, r));

  private static void ClickFoot(CasingRig rig, Item iron, int count, Vec3i cell) {
    Assert.True(rig.Click(iron, count, cell, out string failure), failure);
  }

  private static readonly Vec3i[] PlateCourses =
  [
    new(3, 2, -2),
    new(4, 2, -1),
    new(3, 2, 0),
  ];

  private static readonly Vec3i[] Buckstays =
  [
    new(2, 0, -2),
    new(4, 0, -2),
    new(2, 0, 0),
    new(4, 0, 0),
  ];

  private static void PlateFoot(CasingRig rig) {
    foreach (Vec3i cell in PlateCourses)
      ClickFoot(rig, rig.Plates, 9, cell);
  }

  // Fails when the order gate is removed: a stay on the bare foot turns the lowest course before the head course.
  [Fact]
  public void StackFoot_StayWaitsForTheFrame() {
    CasingRig rig = CasingRig.Stand();

    Assert.False(
      rig.Click(rig.Stay, 4, new Vec3i(2, 0, -2), out string failure)
    );

    Assert.Equal(CasingFit.PlatesFirstCode, failure);
    Assert.All(Foot(rig).Values, fit => Assert.Equal("laid", fit));
    Assert.Equal(4, rig.Count(rig.Stay));
  }

  // Fails when the wall filter is removed from the foot's plate course: the click turns the east and south courses too.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void StackFoot_PlateClickTurnsOneCourse(string side) {
    CasingRig rig = CasingRig.Stand(side);

    ClickFoot(rig, rig.Plates, 9, new Vec3i(3, 2, -2));

    Dictionary<StackFoot.Row, string> foot = Foot(rig);
    Assert.Equal(5, foot.Values.Count(f => f != "laid"));
    Assert.All(
      foot.Where(f => f.Value != "laid"),
      f => Assert.Equal(("n", "plates"), (f.Key.Side, f.Value))
    );
    Assert.Equal(
      3,
      foot.Count(f => f.Key.Kind != "stackfoot" && f.Value == "plates")
    );
    Assert.Equal("laid", foot[FootAt(2, 0, -1)]);
    Assert.Equal("plates", foot[FootAt(3, 1, -2)]);
    Assert.Equal("laid", foot[FootAt(4, 2, -1)]);
    Assert.Equal("laid", foot[FootAt(3, 2, 0)]);
    Assert.Equal(5, rig.Count(rig.Plates));
    Assert.Equal(197, rig.Count(rig.Bolt));
    ItemStack wrench = rig.Player.Player.Entity.LeftHandItemSlot.Itemstack;
    Assert.Equal(99, wrench.Collectible.GetRemainingDurability(wrench));
  }

  // Fails when an arg of the foot's too-few refusal is dropped: the course's plates and bolts, and the hand and pack, are told.
  [Fact]
  public void StackFoot_TooFewNamesTheCoursesNeedsAgainstWhatIsInHand() {
    CasingRig rig = CasingRig.Stand(bolts: 15);

    Assert.False(
      rig.Click(rig.Plates, 3, new Vec3i(3, 2, -2), out _, out object[] args)
    );

    Assert.Equal(new object[] { 4L, 3L, 3L, 15L }, args);
  }

  // Fails when the foot's plates-first refusal drops the wall or the count of its cells without plates.
  [Fact]
  public void StackFoot_PlatesFirstNamesTheWallAndItsBareCells() {
    CasingRig rig = CasingRig.Stand();

    Assert.False(
      rig.Click(
        rig.Stay,
        4,
        new Vec3i(2, 0, -2),
        out string failure,
        out object[] args
      )
    );

    Assert.Equal(CasingFit.PlatesFirstCode, failure);
    Assert.Contains("north", (string)args[0]);
    Assert.Equal(
      StackFoot.Rows.Count(r =>
        r is { Side: "n", Floor: false }
        && StackFoot.KindOf(r.Kind).ReachableFits[0] == FurnaceCasing.PlatesFit
      ),
      args[1]
    );
  }

  // Fails when the course is paid by the piece: three plates, or 2 bolts, turn some of the course.
  [Theory]
  [InlineData(3, 200)]
  [InlineData(4, 2)]
  public void StackFoot_CourseIsPaidWhole(int plates, int bolts) {
    CasingRig rig = CasingRig.Stand(bolts: bolts);

    Assert.False(
      rig.Click(rig.Plates, plates, new Vec3i(3, 2, -2), out string failure)
    );

    Assert.Equal(CasingFit.TooFewCode, failure);
    Assert.All(Foot(rig).Values, fit => Assert.Equal("laid", fit));
    Assert.Equal(bolts, rig.Count(rig.Bolt));
  }

  // Fails when the plate course is filtered by the clicked level as well as the wall: a click below the head course
  // is refused as none of the iron.
  [Fact]
  public void StackFoot_PlateClickOnALowerCellTurnsItsWall() {
    CasingRig rig = CasingRig.Stand();

    ClickFoot(rig, rig.Plates, 9, new Vec3i(3, 0, -2));

    Dictionary<StackFoot.Row, string> foot = Foot(rig);
    Assert.Equal("plates", foot[FootAt(3, 2, -2)]);
    Assert.Equal("plates", foot[FootAt(3, 1, -2)]);
    Assert.Equal(5, rig.Count(rig.Plates));
  }

  // Fails when the stay's column filter is replaced by the level: the click turns the other columns' cells at its level.
  [Fact]
  public void StackFoot_StayClickTurnsOneBuckstayForNoBolts() {
    CasingRig rig = CasingRig.Stand();
    PlateFoot(rig);
    int bolts = rig.Count(rig.Bolt);

    ClickFoot(rig, rig.Stay, 4, new Vec3i(2, 1, -2));

    Dictionary<StackFoot.Row, string> foot = Foot(rig);
    Assert.Equal(
      new[] { FootAt(2, 0, -2), FootAt(2, 1, -2), FootAt(2, 2, -2) },
      foot.Where(f => f.Value == "stay").Select(f => f.Key).ToArray()
    );
    Assert.Equal(1, rig.Count(rig.Stay));
    Assert.Equal(bolts, rig.Count(rig.Bolt));
    Assert.Equal("laid", foot[FootAt(4, 0, -2)]);
    Assert.Equal("laid", foot[FootAt(2, 0, 0)]);
  }

  // Fails when the plates gate leaves the column: the lengths go on a column whose top cell is unplated.
  [Fact]
  public void StackFoot_StayWaitsForItsOwnPlates() {
    CasingRig rig = CasingRig.Stand();
    ClickFoot(rig, rig.Plates, 9, new Vec3i(3, 2, 0));

    Assert.False(
      rig.Click(rig.Stay, 4, new Vec3i(2, 0, -2), out string failure)
    );
    Assert.Equal(CasingFit.PlatesFirstCode, failure);

    ClickFoot(rig, rig.Stay, 4, new Vec3i(2, 0, 0));
    Assert.Equal("stay", Foot(rig)[FootAt(2, 1, 0)]);
  }

  // Fails when the foot preview plots every course: the course and the buckstay it names are not the ones the click turns.
  [Fact]
  public void StackFoot_PreviewNamesTheCellsTheClickTurns() {
    CasingRig rig = CasingRig.Stand();

    void Match(CasingIron iron, Item item, Vec3i cell) {
      Dictionary<StackFoot.Row, string> was = Foot(rig);
      var (change, _) = rig.Preview(iron, cell);
      ClickFoot(rig, item, 40, cell);
      BlockPos[] turned =
      [
        .. Foot(rig)
          .Where(f => f.Value != was[f.Key])
          .Select(f => rig.Furnace.FootCellPos(f.Key)),
      ];
      Assert.NotEmpty(turned);
      Assert.Equal(
        turned.OrderBy(p => (p.X, p.Y, p.Z)),
        change.OrderBy(p => (p.X, p.Y, p.Z))
      );
    }

    Match(CasingIron.Plates, rig.Plates, new Vec3i(3, 2, -2));
    Match(CasingIron.Stay, rig.Stay, new Vec3i(2, 1, -2));
  }

  // Fails when the brick-first gate is removed: a cell of the wall missing and its head course still turns.
  [Fact]
  public void StackFoot_UnbuiltFootRefuses() {
    CasingRig rig = CasingRig.Stand();
    rig.World.Place(rig.Furnace.FootCellPos(FootAt(4, 1, -1)), rig.World.Air);

    Assert.False(
      rig.Click(rig.Plates, 9, new Vec3i(4, 2, -1), out string failure)
    );

    Assert.Equal(CasingFit.UnbuiltCode, failure);
    Assert.Equal(9, rig.Count(rig.Plates));
    Assert.DoesNotContain("plates", Foot(rig).Values);
  }

  private static void Lay(CasingRig rig, StackFoot.Row row, string brick) =>
    rig.World.Place(
      rig.Furnace.FootCellPos(row),
      rig.World.World.GetBlock(new AssetLocation(BandedBrick.PlacedCode(brick)))
    );

  // Fails when a tier 2 brick in a cell is refused as missing, or the frame click turns it into a block of another brick: StackFootFit's cell brick back to the row's.
  [Fact]
  public void StackFoot_BetterBrickInACellIsFittedAndKept() {
    CasingRig rig = CasingRig.Stand();
    StackFoot.Row row = FootAt(3, 0, -2);
    Lay(rig, row, "tier2");

    ClickFoot(rig, rig.Plates, 9, new Vec3i(3, 0, -2));

    Assert.Equal(
      StackFoot.CodeFor(row.Kind, rig.Furnace.FootSide(row), "plates", "tier2"),
      rig.World.GetBlock(rig.Furnace.FootCellPos(row)).Code.ToString()
    );
  }

  // Fails when a floor cell or another wall holds a wall's irons back (mutant: Judge asks every cell for Missing).
  [Theory]
  [InlineData(3, 0, -1, "filler")]
  [InlineData(3, 0, -1, "")]
  [InlineData(4, 1, -1, "")]
  public void StackFoot_AWallWaitsOnItsOwnCellsAlone(
    int x,
    int y,
    int z,
    string held
  ) {
    CasingRig rig = CasingRig.Stand();
    rig.World.Place(
      rig.Furnace.FootCellPos(FootAt(x, y, z)),
      held == "" ? rig.World.Air : rig.World.Filler
    );

    Assert.Equal("", rig.Agree(rig.Plates, 9, new Vec3i(3, 2, -2)));
    Assert.Equal("", rig.Agree(rig.Stay, 4, new Vec3i(2, 0, -2)));
  }

  private static void Unwrench(CasingRig rig) {
    Item hammer = rig.World.RegisterItem("game:hammer-iron");
    hammer.StorageFlags =
      EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand;
    rig.Player.HoldOffHand(new ItemStack(hammer));
  }

  // Fails when the preview tints a foot click that is refused (mutant: the Missing check dropped from Preview).
  // Fails when the preview shows green where the click is refused (mutant: UnbuiltCode previewed as a fit).
  [Theory]
  [InlineData("missing", CasingFit.UnbuiltCode)]
  [InlineData("missing stay", CasingFit.UnbuiltCode)]
  [InlineData("two bricks", CasingFit.TwoBricksCode)]
  [InlineData("wrench", CasingFit.WrenchCode)]
  [InlineData("plates", CasingFit.TooFewCode)]
  [InlineData("bolts", CasingFit.TooFewCode)]
  [InlineData("order", CasingFit.PlatesFirstCode)]
  [InlineData("done", CasingFit.DoneCode)]
  [InlineData("none", CasingFit.NoneCode)]
  [InlineData("rod", CasingFit.NoneCode)]
  [InlineData("", "")]
  public void StackFoot_PreviewAndClickAgree(string fault, string code) {
    CasingRig rig = CasingRig.Stand(bolts: fault == "bolts" ? 0 : 200);
    var head = new Vec3i(3, 2, -2);
    var column = new Vec3i(2, 0, -2);
    if (fault == "missing")
      rig.World.Place(rig.Furnace.FootCellPos(FootAt(2, 2, -2)), rig.World.Air);
    if (fault == "missing stay")
      rig.World.Place(rig.Furnace.FootCellPos(FootAt(2, 1, -2)), rig.World.Air);
    if (fault == "two bricks")
      Lay(rig, FootAt(4, 0, -1), "red");
    if (fault == "wrench")
      Unwrench(rig);
    if (fault == "done")
      ClickFoot(rig, rig.Plates, 9, head);
    (Item iron, int count, Vec3i cell) = fault switch {
      "missing stay" or "order" => (rig.Stay, 4, column),
      "plates" => (rig.Plates, 1, head),
      "none" => (rig.Stay, 4, head),
      "rod" => (rig.Band, 4, head),
      _ => (rig.Plates, 9, head),
    };

    Assert.Equal(
      code,
      rig.Agree(iron, count, cell, fault is not ("done" or "none" or "rod"))
    );
  }

  // Fails when the preview tints a click on a part that is refused (mutant: IsConstructed or the wrench dropped
  // from CasingFit.Preview).
  [Theory]
  [InlineData("unbuilt", CasingFit.UnbuiltCode)]
  [InlineData("wrench", CasingFit.WrenchCode)]
  [InlineData("plates", CasingFit.TooFewCode)]
  [InlineData("stays", CasingFit.TooFewCode)]
  [InlineData("order", CasingFit.PlatesFirstCode)]
  [InlineData("done", CasingFit.DoneCode)]
  [InlineData("", "")]
  public void CasingFit_PreviewAndClickAgree(string fault, string code) {
    CasingRig rig = CasingRig.Stand(
      bolts: fault == "plates" ? 0 : 200,
      fireBuilt: fault != "unbuilt"
    );
    var corner = new Vec3i(-3, 0, -2);
    if (fault == "wrench")
      Unwrench(rig);
    if (fault is "stays" or "done")
      FitTo(rig, FurnaceCasing.PlatesFit);
    (Item iron, int count) = fault switch {
      "stays" => (rig.Stay, 1),
      "order" => (rig.Stay, 9),
      "plates" => (rig.Plates, 1),
      _ => (rig.Plates, 20),
    };

    Assert.Equal(code, rig.Agree(iron, count, corner, fault != "done"));
  }

  // Fails when FootComplete takes only the row's own brick: every cell turned in tier 3 leaves the foot incomplete.
  [Fact]
  public void StackFoot_CompleteInAnyBetterBrick() {
    CasingRig rig = CasingRig.Stand();
    CasingRig.FitParts(rig.Furnace, rig.FirePart);
    foreach (StackFoot.Row row in StackFoot.Rows)
      rig.World.Place(
        rig.Furnace.FootCellPos(row),
        rig.World.World.GetBlock(
          new AssetLocation(
            StackFoot.CodeFor(
              row.Kind,
              rig.Furnace.FootSide(row),
              StackFoot.KindOf(row.Kind).LastFit,
              "tier3"
            )
          )
        )
      );

    Assert.True(rig.Furnace.FootComplete);
    Assert.True(rig.Furnace.CasingComplete);
  }

  // Fails when FootComplete takes any brick: a fire brick block in a tier 1 row completes the foot.
  [Fact]
  public void StackFoot_NotCompleteBelowTheRowsBrick() {
    CasingRig rig = CasingRig.Stand();
    CasingRig.Complete(rig.World, rig.Furnace, rig.FirePart);
    StackFoot.Row row = FootAt(3, 0, -1);
    rig.World.Place(
      rig.Furnace.FootCellPos(row),
      rig.World.World.GetBlock(
        new AssetLocation(
          StackFoot.CodeFor(
            row.Kind,
            rig.Furnace.FootSide(row),
            StackFoot.KindOf(row.Kind).LastFit,
            "fire"
          )
        )
      )
    );

    Assert.False(rig.Furnace.FootComplete);
  }

  // Fails when the foot term is removed from CasingComplete: the furnace is complete before the stays.
  [Fact]
  public void StackFoot_CasingCompleteWaitsForTheLastBuckstay() {
    CasingRig rig = CasingRig.Stand();
    CasingRig.FitParts(rig.Furnace, rig.FirePart);
    Assert.False(rig.Furnace.CasingComplete);

    PlateFoot(rig);
    Assert.False(rig.Furnace.CasingComplete);
    foreach (Vec3i stay in Buckstays) {
      Assert.False(rig.Furnace.CasingComplete);
      ClickFoot(rig, rig.Stay, 4, stay);
    }
    Assert.True(rig.Furnace.CasingComplete);
  }

  public static TheoryData<int, bool> FootRows() {
    TheoryData<int, bool> rows = [];
    for (int i = 0; i < StackFoot.Rows.Length; i++) {
      rows.Add(i, false);
      rows.Add(i, true);
    }
    return rows;
  }

  private static void BreakAndRelay(CasingRig rig, StackFoot.Row row) {
    rig.World.Place(rig.Furnace.FootCellPos(row), rig.World.Air);
    Lay(rig, row, CasingRig.Least(row));
  }

  private static void EveryClick(CasingRig rig, Vec3i cell) {
    Item[] held =
    [
      rig.Plates,
      rig.Stay,
      rig.Band,
      rig.Wrench,
      rig.World.RegisterItem("game:crowbar-iron"),
      rig.World.RegisterItem("game:hammer-iron"),
    ];
    foreach (Item item in held)
      rig.Click(item, 40, cell, out _);
  }

  private static BlockEntityPuddlingFurnace Reloaded(CasingRig rig) {
    var tree = new TreeAttribute();
    rig.Furnace.ToTreeAttributes(tree);
    var loaded = new BlockEntityPuddlingFurnace {
      Pos = rig.Furnace.Pos.Copy(),
      Block = rig.Furnace.Block,
    };
    loaded.FromTreeAttributes(tree, rig.World.World);
    rig.World.Place(loaded.Pos, loaded.Block, loaded);
    rig.World.Attach(loaded);
    return loaded;
  }

  // Fails when a relaid cell without iron does not count as laid (mutant: a tier 1 brick refused
  // in the floor), or a cell that takes iron counts before its iron is back.
  [Theory]
  [MemberData(nameof(FootRows))]
  public void StackFoot_ACellBrokenAndRelaidIsWholeAgain(int index, bool reload) {
    CasingRig rig = CasingRig.Stand();
    CasingRig.Complete(rig.World, rig.Furnace, rig.FirePart);
    BlockEntityPuddlingFurnace furnace = reload ? Reloaded(rig) : rig.Furnace;
    StackFoot.Row row = StackFoot.Rows[index];

    BreakAndRelay(rig, row);
    Assert.Equal(row.Kind == "stackfoot", furnace.CasingComplete);
    EveryClick(rig, row.Cell);

    Assert.True(furnace.CasingComplete);
  }

  // Fails when a plain cell laid again under its wall's paid head frame is refused its turn or is charged a plate
  // (mutant: StackFootFit's Plot without the plain cells of the wall).
  [Theory]
  [MemberData(nameof(FootRows))]
  public void StackFoot_ACellRelaidUnderAHalfPaidHeadFrameCanBeFinished(
    int index,
    bool reload
  ) {
    CasingRig rig = CasingRig.Stand();
    CasingRig.FitParts(rig.Furnace, rig.FirePart);
    StackFoot.Row row = StackFoot.Rows[index];
    ClickFoot(
      rig,
      rig.Plates,
      40,
      PlateCourses.Single(c => FootAt(c.X, c.Y, c.Z).Side == row.Side)
    );
    BlockEntityPuddlingFurnace furnace = reload ? Reloaded(rig) : rig.Furnace;

    BreakAndRelay(rig, row);
    if (row is { Kind: "stackfoot", Floor: false }) {
      Assert.True(rig.Click(rig.Plates, 40, row.Cell, out _));
      Assert.Equal(40, rig.Count(rig.Plates));
    }
    foreach (Vec3i course in PlateCourses)
      rig.Click(rig.Plates, 40, course, out _);
    foreach (Vec3i stay in Buckstays)
      rig.Click(rig.Stay, 40, stay, out _);
    EveryClick(rig, row.Cell);

    Assert.True(furnace.CasingComplete);
  }

  // Fails when a relaid cell without iron does not count as laid: a furnace saved with its plain cells relaid loads
  // unfinished.
  [Fact]
  public void StackFoot_AFurnaceSavedWithRelaidPlainCellsLoadsWhole() {
    CasingRig rig = CasingRig.Stand();
    CasingRig.Complete(rig.World, rig.Furnace, rig.FirePart);
    foreach (
      StackFoot.Row row in StackFoot.Rows.Where(r => r.Kind == "stackfoot")
    )
      BreakAndRelay(rig, row);

    Assert.True(Reloaded(rig).CasingComplete);
  }

  // Fails when a laid brick counts whatever its kind: a bare fire brick in the floor completes the foot.
  [Fact]
  public void StackFoot_ALaidBrickBelowTheRowsIsNotComplete() {
    CasingRig rig = CasingRig.Stand();
    CasingRig.Complete(rig.World, rig.Furnace, rig.FirePart);

    Lay(rig, FootAt(3, 0, -1), "fire");

    Assert.False(rig.Furnace.FootComplete);
  }

  // Fails when legend t or b takes the bare brick alone: the hearth is unformed after a click.
  [Fact]
  public void StackFoot_HearthStaysFormedAfterEachClick() {
    CasingRig rig = CasingRig.Stand();
    Dictionary<(int X, int Y, int Z), string> layout = FurnaceLayoutRig
      .LayoutOf(BlockPuddlingHearth.Definitions("iiex").Single())
      .ToDictionary(e => (e.Key.X, e.Key.Y, e.Key.Z), e => e.Value);
    void Formed(string after) {
      foreach (StackFoot.Row row in StackFoot.Rows)
        Assert.True(
          WildcardUtil.Match(
            new AssetLocation(layout[(row.Cell.X, row.Cell.Y, row.Cell.Z)]),
            rig.World.GetBlock(rig.Furnace.FootCellPos(row)).Code
          ),
          $"{row.Cell} breaks the layout after {after}"
        );
    }

    Formed("laying");
    foreach (Vec3i course in PlateCourses) {
      ClickFoot(rig, rig.Plates, 9, course);
      Formed($"the course at {course}");
    }
    foreach (Vec3i stay in Buckstays) {
      ClickFoot(rig, rig.Stay, 4, stay);
      Formed($"the buckstay at {stay}");
    }
  }

  [Collection(SharedIiex.Name)]
  public class InTheLoadedGame(SharedIiex shared) {
    private TestWorld World => shared.World;

    [Fact]
    // Fails when attaching again adds a second behaviour, the carries check dropped.
    public void Attach_is_idempotent() {
      foreach (string code in CasingIrons.Codes) {
        CollectibleObject item = World.World.GetItem(new AssetLocation(code));
        item.CollectibleBehaviors =
        [
          .. item.CollectibleBehaviors.Where(b =>
            b is not CollectibleBehaviorCasingIron
          ),
        ];
      }

      Assert.Equal(3, CasingIrons.Attach(World.Api));
      Assert.Equal(0, CasingIrons.Attach(World.Api));
      foreach (string code in CasingIrons.Codes)
        Assert.Single(
          World
            .World.GetItem(new AssetLocation(code))
            .CollectibleBehaviors.OfType<CollectibleBehaviorCasingIron>()
        );
    }

    [Fact]
    // Fails when the held tick is registered only by a call that attaches a behaviour (mutant: `attached > 0` back in
    // place of the once-per-client check): a client whose items already carry the behaviour never previews.
    public void A_client_ticks_the_preview_once_though_the_behaviours_were_attached() {
      CasingIrons.Attach(World.Api);
      ICoreClientAPI capi = Substitute.For<ICoreClientAPI>();

      Assert.Equal(0, CasingIrons.Attach(capi));
      CasingIrons.Attach(capi);

      Assert.Single(
        capi.Event.ReceivedCalls()
          .Where(c => c.GetMethodInfo().Name == "RegisterGameTickListener")
      );
    }
  }

  // Fails when a foot short of iron gets the casing's line (mutant: OnlyFootWantsIron answers false), or one short of
  // a brick a line on its casing (mutants: FootLaid dropped from CasingRefusal, or from OnlyFootWantsIron).
  [Fact]
  public void StackFoot_TheRefusalNamesWhatTheFootLacks() {
    CasingRig rig = CasingRig.Stand();
    Assert.Equal(IgniteRefusals.Casing, rig.Furnace.IgniteRefusal);

    CasingRig.FitParts(rig.Furnace, rig.FirePart);
    Assert.Equal(IgniteRefusals.FootUncased, rig.Furnace.IgniteRefusal);
    var info = new StringBuilder();
    ReflectionHelpers.Invoke(rig.Furnace, "AppendWorkInfo", info);
    Assert.Contains(IiexLang.PuddlingFootuncased, info.ToString());

    PlateFoot(rig);
    ClickFoot(rig, rig.Stay, 4, Buckstays[0]);
    Assert.Equal(IgniteRefusals.FootUncased, rig.Furnace.IgniteRefusal);

    StackFoot.Row row = FootAt(3, 0, -2);
    BlockPos at = rig.Furnace.FootCellPos(row);
    rig.World.Place(at, rig.World.Air);
    Assert.Equal(IgniteRefusals.FootBrick, rig.Furnace.IgniteRefusal);
    info.Clear();
    ReflectionHelpers.Invoke(rig.Furnace, "AppendWorkInfo", info);
    Assert.Contains(IiexLang.PuddlingCasingunfinished, info.ToString());
    rig.World.Place(
      at,
      TestBlocks.Configure(new Block(), "game:claybricks-clinkerrough", 9691)
    );
    Assert.Equal(IgniteRefusals.FootBrick, rig.Furnace.IgniteRefusal);
  }
}

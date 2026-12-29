using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;
using static IronIndustryExpanded.Tests.KilnRoastTests;

namespace IronIndustryExpanded.Tests;

/// <summary>What leaves a shaft column, by a dig or by breaking the furnace, is worth what stood in it, at the units
/// the furnace counts an item in at.</summary>
[Collection(IiexWorldCollection.Name)]
public class ChargeConservationTests(IiexWorld shared)
  : IClassFixture<IiexWorld> {
  #region Harness

  private const string Coke = "game:coke";
  private const string Charcoal = "game:charcoal";
  private const string Burden = "iiex:burden";
  private const string Pig = "iiex:pig";
  private const string Bituminous = "game:ore-bituminouscoal";
  private const int UnitsPerBit = 5;
  private const string LiningBrick = "game:refractorybrick-fired-tier1";

  // One brick a lined face, four faces to each of the hearth's two courses.
  private const int CupolaLiningBricks = 8;

  public enum Furnace {
    Cupola,
    ColdBlast,
    CokeOven,
    Kiln,
  }

  private static IEnumerable<(string Role, string Code)> Roles() =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Mod("iiex"),
          "assets/iiex/config/materialroles.json"
        )
      )
    )["materials"]!.Select(m => ((string)m["role"]!, (string)m["code"]!));

  private static string[] CodesOf(string role) =>
    [.. Roles().Where(r => r.Role == role).Select(r => r.Code)];

  private static string[] ChargeOf(Furnace furnace) =>
    furnace switch {
      Furnace.Cupola => [.. CodesOf("scrap"), .. CodesOf("fuel")],
      Furnace.ColdBlast => [Burden, .. CodesOf("fuel")],
      Furnace.CokeOven => [Bituminous, Coke],
      _ => [Charge, Roasted, Clinker, Oolite],
    };

  /// <summary>One stood furnace with a column, its world resolving every charge code to the loaded game's own
  /// collectible.</summary>
  private sealed class Rig {
    public required TestWorld World { get; init; }
    public required BlockEntityFurnaceCore Core { get; init; }
    public required StructureRig Structure { get; init; }
    public required (int X, int Z) Key { get; init; }

    public static ChargeShaft ShaftOf(BlockEntityFurnaceCore core) =>
      (ChargeShaft)ReflectionHelpers.GetProperty(core, "Shaft")!;

    public ChargeColumn Column => Core.ChargeColumnAt(Key.X, Key.Z)!;

    public int Per(string code) => Core.ChargeUnitsOf(Stack(World.World, code));

    public void Push(string code, int units, BurdenMix mix = default) =>
      Column.Push(code, units, 20f, mix);

    /// <summary>A charge pile on the column's bottom cell.</summary>
    public BlockEntityChargePile Pile() {
      var cells = ShaftOf(Core).CellsOf(Key.X, Key.Z);
      BlockPos pos = Structure.Cell(cells[0].X, cells[0].Y, cells[0].Z);
      var block = TestBlocks.Configure(
        new BlockChargePile(),
        "iiex:furnace-chargepile",
        7777,
        ("dummy", "x")
      );
      ReflectionHelpers.SetField(block, "api", World.Api);
      var be = new BlockEntityChargePile();
      World.Place(pos, block, be);
      World.Attach(be);
      be.Pos = pos.Copy();
      return be;
    }

    /// <summary>Digs the column empty through its bottom pile.</summary>
    public List<ItemStack> Dig() {
      BlockEntityChargePile pile = Pile();
      var dug = new List<ItemStack>();
      while (Column.TotalUnits > 0) {
        int before = Column.TotalUnits;
        if (pile.TryDig() is { } stack)
          dug.Add(stack);
        Assert.True(Column.TotalUnits < before, "a dig took nothing");
      }
      return dug;
    }

    /// <summary>Breaks the furnace: what fell beside its lining, which the cupola's own break gives back whole and
    /// no other's gives here.</summary>
    public List<ItemStack> Break() {
      World.Spawns.Clear();
      Core.OnBlockBroken(null);
      ILookup<bool, ItemStack> fell = World
        .Spawns.Select(s => s.Stack)
        .ToLookup(s => s.Collectible.Code.ToString() == LiningBrick);
      Assert.Equal(
        Core is BlockEntityCupolaFurnace ? CupolaLiningBricks : 0,
        fell[true].Sum(s => s.StackSize)
      );
      return [.. fell[false]];
    }

    public int Worth(IEnumerable<ItemStack> stacks) =>
      stacks.Sum(s => s.StackSize * Core.ChargeUnitsOf(s));
  }

  private static ItemStack Stack(IWorldAccessor world, string code) {
    var location = new AssetLocation(code);
    return world.GetItem(location) is { } item
      ? new ItemStack(item)
      : new ItemStack(world.GetBlock(location));
  }

  private Rig Stood(Furnace furnace) {
    IWorldAccessor real = shared.World.World;
    BlockEntityFurnaceCore core;
    StructureRig structure;
    (int X, int Z)? key = null;
    switch (furnace) {
      case Furnace.Cupola: {
        var cupola = new CupolaRig(charge: -1);
        core = cupola.Furnace;
        structure = cupola.Structure;
        break;
      }
      case Furnace.ColdBlast: {
        core = new BlockEntityBlastFurnaceCold();
        structure = Stand(
          core,
          BlockColdBlastHearth.Definitions("iiex").Single(),
          new BlockPos(0, 16, 0),
          "iiex:furnace-coldblasthearth",
          "north"
        );
        break;
      }
      case Furnace.CokeOven: {
        core = new BlockEntityCokeOven();
        structure = Stand(
          core,
          BlockCokeOvenCore.Definitions("iiex").Single(),
          new BlockPos(0, 16, 0),
          "iiex:furnace-cokeovencore",
          "north"
        );
        break;
      }
      default: {
        var (kiln, eyes, stood) = StoodIn();
        core = kiln;
        structure = stood;
        key = eyes.Keys.First();
        eyes[key.Value].ToggleMain();
        break;
      }
    }

    TestWorld world = structure.World;
    foreach (
      string code in ChargeOf(furnace)
        .Concat(
          new[]
          {
            "game:metalbit-iron",
            "game:metalbit-steel",
            "game:metalbit-meteoriciron",
            "iiex:metalbit-castiron",
            "iiex:metalbit-pigiron",
            "iiex:metalbit-cruciblesteel",
          }
        )
    ) {
      var location = new AssetLocation(code);
      Item? item = real.GetItem(location);
      Block? block = item == null ? real.GetBlock(location) : null;
      Assert.True(item != null || block != null, $"{code} is not loaded");
      world.World.GetItem(location).Returns(item);
      if (block != null)
        world.World.GetBlock(location).Returns(block);
    }

    return new Rig {
      World = world,
      Core = core,
      Structure = structure,
      Key = key ?? core.ShaftColumns.Keys.First(),
    };
  }

  #endregion

  #region Every charge item

  // Fails when a dig counts one item a unit, a break drops one item a unit, or the retort break drops nothing.
  [Theory]
  [InlineData(Furnace.Cupola, false, false)]
  [InlineData(Furnace.Cupola, false, true)]
  [InlineData(Furnace.Cupola, true, false)]
  [InlineData(Furnace.Cupola, true, true)]
  [InlineData(Furnace.ColdBlast, false, false)]
  [InlineData(Furnace.ColdBlast, false, true)]
  [InlineData(Furnace.ColdBlast, true, false)]
  [InlineData(Furnace.ColdBlast, true, true)]
  [InlineData(Furnace.CokeOven, false, false)]
  [InlineData(Furnace.CokeOven, false, true)]
  [InlineData(Furnace.CokeOven, true, false)]
  [InlineData(Furnace.CokeOven, true, true)]
  [InlineData(Furnace.Kiln, false, false)]
  [InlineData(Furnace.Kiln, false, true)]
  [InlineData(Furnace.Kiln, true, false)]
  [InlineData(Furnace.Kiln, true, true)]
  public void Every_charge_item_comes_out_worth_what_went_in(
    Furnace furnace,
    bool broken,
    bool partMelted
  ) {
    var wrong = new List<string>();
    string[] scrap = CodesOf("scrap");
    foreach (string code in ChargeOf(furnace)) {
      Rig rig = Stood(furnace);
      // The oven's coke is baked in its column, never charged.
      if (furnace != Furnace.CokeOven || code != Coke)
        Assert.True(rig.Core.IsChargeCode(code), $"{code} is not charged");
      int per = rig.Per(code);
      rig.Push(code, 3 * per);
      if (partMelted)
        rig.Column.Take((per / 2) + 1);

      int standing = rig.Column.TotalUnits;
      int bits = scrap.Contains(code)
        ? standing % per / UnitsPerBit * UnitsPerBit
        : 0;
      int expected = (standing / per * per) + bits;
      int got = rig.Worth(broken ? rig.Break() : rig.Dig());
      if (got != expected)
        wrong.Add($"{code}: {standing} u stood, {got} u came out");
    }
    Assert.Empty(wrong);
  }

  #endregion

  // Fails when the oven counts its baked coke at a fuel item's volume: 32 coal then give 12 coke.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Baked_coke_comes_out_three_for_four_coal(bool broken) {
    Rig rig = Stood(Furnace.CokeOven);
    rig.Push(Bituminous, 32);
    var oven = (BlockEntityCokeOven)rig.Core;
    foreach (var chamber in oven.Chambers)
      ReflectionHelpers.Invoke(oven, "Coke", rig.World.Api, chamber);

    List<ItemStack> got = broken ? rig.Break() : rig.Dig();

    Assert.All(got, s => Assert.Equal(Coke, s.Collectible.Code.ToString()));
    Assert.Equal(24, got.Sum(s => s.StackSize));
  }

  #region Rests

  // Fails when a bit is worth other than 5 units, so the rests above are valued wrongly.
  [Theory]
  [InlineData("game:metalbit-iron")]
  [InlineData("game:metalbit-steel")]
  [InlineData("iiex:metalbit-castiron")]
  [InlineData("iiex:metalbit-pigiron")]
  [InlineData("iiex:metalbit-cruciblesteel")]
  public void The_cupola_counts_a_bit_at_five_units(string code) =>
    Assert.Equal(UnitsPerBit, Stood(Furnace.Cupola).Per(code));

  // Fails when a dig counts one item a unit: the coke then comes out as 188 items, or two.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_lone_coke_comes_out_as_one(bool broken) {
    Rig rig = Stood(Furnace.Cupola);
    Assert.Equal(188, rig.Per(Coke));
    rig.Push(Coke, 188);

    ItemStack coke = Assert.Single(broken ? rig.Break() : rig.Dig());

    Assert.Equal(1, coke.StackSize);
  }

  // Fails when a metal rest is dropped or comes out as another metal's bits.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_pig_rest_comes_out_as_pigiron_bits(bool broken) {
    Rig rig = Stood(Furnace.Cupola);
    Assert.Equal(75, rig.Per(Pig));
    rig.Push(Pig, 100);

    List<ItemStack> got = broken ? rig.Break() : rig.Dig();

    Assert.Equal(
      [(Pig, 1), ("iiex:metalbit-pigiron", 5)],
      got.Select(s => (s.Collectible.Code.ToString(), s.StackSize))
        .OrderBy(s => s.Item2)
    );
  }

  // Fails when a rest under one item is forced up to a whole item.
  [Fact]
  public void A_fuel_rest_dug_gives_nothing_and_leaves_no_pile() {
    Rig rig = Stood(Furnace.Cupola);
    rig.Push(Coke, 1);
    rig.Core.SyncChargeBlocks();
    var cells = Rig.ShaftOf(rig.Core).CellsOf(rig.Key.X, rig.Key.Z);
    BlockPos pos = rig.Structure.Cell(cells[0].X, cells[0].Y, cells[0].Z);
    var pile = Assert.IsType<BlockEntityChargePile>(
      rig.World.Accessor.GetBlockEntity(pos)
    );

    Assert.Null(pile.TryDig());

    Assert.Equal(0, rig.Column.TotalUnits);
    Assert.Equal(0, rig.World.Accessor.GetBlock(pos).BlockId);
  }

  // Fails when the rests of two grades are not put together: two burden rests then give one item fewer, and two pig
  // rests give none.
  [Theory]
  [InlineData(Furnace.ColdBlast, Burden, 3, 3)]
  [InlineData(Furnace.Cupola, Pig, 40, 35)]
  public void The_rests_of_two_grades_make_up_a_whole_item(
    Furnace furnace,
    string code,
    int first,
    int second
  ) {
    Rig rig = Stood(furnace);
    int per = rig.Per(code);
    rig.Push(code, first, new BurdenMix(70f, 10f, 20f));
    rig.Push(code, second, new BurdenMix(60f, 20f, 20f));

    List<ItemStack> got = rig.Break();

    Assert.Equal((first + second) / per * per, rig.Worth(got));
  }

  // Fails when a scrap code's rest comes out as another metal's bit (mutant: the anvil key clause of BitCodeOf
  // out).
  [Theory]
  [InlineData("iiex:anvilface-iron", "game:metalbit-iron")]
  [InlineData("iiex:anvilface-steel", "game:metalbit-steel")]
  [InlineData("iiex:anvilface-meteoriciron", "game:metalbit-meteoriciron")]
  [InlineData("iiex:anvilkey", "game:metalbit-iron")]
  [InlineData("iiex:cuttings-iron", "game:metalbit-iron")]
  [InlineData("iiex:castbeam", "iiex:metalbit-castiron")]
  public void A_scrap_rest_is_cut_into_its_own_metals_bit(
    string scrap,
    string bit
  ) {
    var code = (AssetLocation)
      typeof(BlockEntityChargePile)
        .GetMethod("BitCodeOf", BindingFlags.NonPublic | BindingFlags.Static)!
        .Invoke(null, [new AssetLocation(scrap).Path])!;

    Assert.Equal(bit, code.ToString());
  }

  // Fails when a dig counts its items within the struck grade alone (mutant: `material` to `grade` in the item
  // count), or cuts no lower than that grade (mutant: the same in the span's lower bound).
  [Fact]
  public void A_dig_reaches_into_the_grade_below() {
    Rig rig = Stood(Furnace.ColdBlast);
    Assert.Equal(2, rig.Per(Burden));
    rig.Push(Burden, 3, new BurdenMix(70f, 10f, 20f));
    rig.Push(Burden, 3, new BurdenMix(60f, 20f, 20f));
    BlockEntityChargePile pile = rig.Pile();

    var dug = new List<(int Items, int Left)>();
    while (rig.Column.TotalUnits > 0 && dug.Count < 6) {
      int items = pile.TryDig()?.StackSize ?? 0;
      dug.Add((items, rig.Column.TotalUnits));
    }

    Assert.Equal([(1, 4), (1, 2), (1, 0)], dug);
  }

  // Fails when StackOf writes a segment's burden mix on a stack that is not burden.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Metal_stamped_with_a_mix_comes_out_without_it(bool broken) {
    Rig rig = Stood(Furnace.Cupola);
    rig.Push(Pig, 75, new BurdenMix(70f, 10f, 20f));

    ItemStack pig = Assert.Single(broken ? rig.Break() : rig.Dig());

    Assert.False(Structures.BeddingFloor.Burden.Read(pig).HasContent);
  }

  // Fails when a creative player's break of a retort furnace drops its charge.
  [Theory]
  [InlineData(Furnace.CokeOven)]
  [InlineData(Furnace.Kiln)]
  public void A_creative_break_of_a_retort_drops_nothing(Furnace furnace) {
    Rig rig = Stood(furnace);
    string code = ChargeOf(furnace)[0];
    rig.Push(code, 3 * rig.Per(code));
    var player = rig.World.Player("builder");
    player.GameMode = EnumGameMode.Creative;
    rig.World.Spawns.Clear();

    rig.Core.OnBlockBroken(player.Player);

    Assert.Empty(rig.World.Spawns);
  }

  // Fails when a burn-out stamps an ore mix on a metal band.
  [Fact]
  public void A_burn_out_leaves_metal_unstamped_and_stamps_burden() {
    Rig cupola = Stood(Furnace.Cupola);
    cupola.Push(Pig, 150);
    ReflectionHelpers.Invoke(cupola.Core, "BurnOutCharge");

    Assert.False(cupola.Column.Segments.Single().Mix.HasContent);

    Rig blast = Stood(Furnace.ColdBlast);
    blast.Push(Burden, 4);
    ReflectionHelpers.Invoke(blast.Core, "BurnOutCharge");

    Assert.True(blast.Column.Segments.Single().Mix.HasContent);
  }

  #endregion
}

using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.KilnRoastTests;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The kiln's draw: a shovel struck at a column's lowest pile through its open eye lifts the bottom band
/// and drops it at the eye.
/// </summary>
[Collection(FurnaceConfigCollection.Name)]
public class KilnDrawTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  private sealed class DrawRig {
    public required BlockEntityCalciningKiln Kiln { get; init; }
    public required BlockEntityKilnEye Eye { get; init; }
    public required TestWorld World { get; init; }
    public required StructureRig Structure { get; init; }
    public required Block PileBlock { get; init; }

    /// <summary>A pile in the kiln's column at structure-local layer <paramref name="layer"/>.</summary>
    public BlockEntityChargePile Pile(int layer) {
      BlockPos pos = Structure.Cell(Column.X, layer, Column.Z);
      var be = new BlockEntityChargePile();
      World.Place(pos, PileBlock, be);
      World.Attach(be);
      be.Pos = pos.Copy();
      return be;
    }

    public void Dig(BlockEntityChargePile pile) =>
      pile.Block.OnBlockBroken(World.World, pile.Pos, Shovel());
  }

  private static IPlayer Shovel() {
    var player = Substitute.For<IPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    ItemSlot slot = new DummySlot(
      new ItemStack(
        new Item {
          Code = new AssetLocation("game:tool"),
          Tool = EnumTool.Shovel,
          Durability = 100,
          DamagedBy = [EnumItemDamageSource.BlockBreaking],
        }
      )
    );
    entity.RightHandItemSlot.Returns(slot);
    entity.WatchedAttributes.SetString("playerUID", "test");
    player.Entity.Returns(entity);
    player.InventoryManager.ActiveHotbarSlot.Returns(slot);
    return player;
  }

  private static DrawRig Rig(bool open = true) {
    var (kiln, eyes, structure) = StoodIn();
    TestWorld world = structure.World;
    foreach (string code in new[] { Charge, Roasted, Clinker, Oolite })
      world.RegisterItem(code);
    if (open)
      eyes[Column].ToggleMain();

    var pileBlock = TestBlocks.Configure(
      new BlockChargePile(),
      "iiex:furnace-chargepile",
      7777,
      ("dummy", "x")
    );
    ReflectionHelpers.SetField(pileBlock, "api", world.Api);

    return new DrawRig {
      Kiln = kiln,
      Eye = eyes[Column],
      World = world,
      Structure = structure,
      PileBlock = pileBlock,
    };
  }

  private static void Roast(DrawRig rig, int units, float fuel) =>
    rig
      .Kiln.ChargeColumnAt(Column.X, Column.Z)!
      .Push(Roasted, units, 600f, default);

  #endregion

  #region The draw

  // Fails when the dig takes the top band of the window: the charge laid over the roasted band comes up instead of it.
  [Fact]
  public void Dig_at_open_eye_takes_the_bottom_band() {
    DrawRig rig = Rig();
    Roast(rig, 4, 0f);
    Lay(rig.Kiln, Column, 4, Fuel(IiexValues.KilnRoastC));
    rig.Kiln.SyncChargeBlocks();

    rig.Dig(rig.Pile(1));

    ItemStack drawn = Assert.Single(rig.World.Drops);
    Assert.Equal(new AssetLocation(Roasted), drawn.Collectible.Code);
    Assert.Equal(IiexValues.ChargeItemsPerBand, drawn.StackSize);
    Assert.Equal(Roasted, Bands(rig.Kiln, Column)[0].Material);
    Assert.Equal(2, Bands(rig.Kiln, Column)[0].Units);
  }

  // Fails when the open check is removed: a shut eye then gives up its column.
  [Fact]
  public void Dig_at_shut_eye_refused() {
    DrawRig rig = Rig(open: false);
    Lay(rig.Kiln, Column, 4, Fuel(IiexValues.KilnRoastC));
    rig.Kiln.SyncChargeBlocks();

    rig.Dig(rig.Pile(1));

    Assert.Empty(rig.World.Drops);
    Assert.Equal(4, Bands(rig.Kiln, Column).Sum(band => band.Units));
  }

  // Fails when the stack drops at the pile: it then lands inside the column and not at the eye.
  [Fact]
  public void Draw_drops_at_the_eye() {
    DrawRig rig = Rig();
    Lay(rig.Kiln, Column, 4, Fuel(IiexValues.KilnRoastC));
    rig.Kiln.SyncChargeBlocks();
    BlockEntityChargePile pile = rig.Pile(1);

    rig.Dig(pile);

    (ItemStack _, Vec3d at) = Assert.Single(rig.World.Spawns);
    BlockPos eye = rig.Eye.Pos;
    Assert.Equal(new Vec3d(eye.X + 0.5, eye.Y + 0.5, eye.Z + 0.5), at);
    Assert.NotEqual(
      new Vec3d(pile.Pos.X + 0.5, pile.Pos.Y + 0.5, pile.Pos.Z + 0.5),
      at
    );
  }

  // Fails when a draw takes the whole bottom segment, or one unit: the column then sinks by more or less than a band.
  [Fact]
  public void Column_sinks_one_band() {
    DrawRig rig = Rig();
    Lay(rig.Kiln, Column, 6, Fuel(IiexValues.KilnRoastC));

    ItemStack? drawn = rig.Kiln.DrawBand(Column);

    Assert.NotNull(drawn);
    Assert.Equal(
      6 - IiexValues.ChargeItemsPerBand,
      Bands(rig.Kiln, Column).Sum(band => band.Units)
    );
    Assert.Equal(IiexValues.ChargeItemsPerBand, drawn.StackSize);
  }

  // Fails when the stack is built without the band's stamp: the drawn charge then loses its fuel and its ore.
  [Fact]
  public void Drawn_band_keeps_its_stamp() {
    DrawRig rig = Rig();
    float fuel = Fuel(IiexValues.KilnRoastC);
    Lay(rig.Kiln, Column, 4, fuel, Oolite);

    ItemStack? drawn = rig.Kiln.DrawBand(Column);

    Assert.Equal(fuel, KilnCharge.FuelPerOreUnit(drawn), 1e-4f);
    Assert.Equal(Oolite, KilnCharge.OreCode(drawn));
  }

  // Fails when the stack keeps the band's heat: a band drawn off a burning column then comes out at its fire's temperature.
  [Fact]
  public void Drawn_band_loses_its_heat() {
    DrawRig rig = Rig();
    Lay(
      rig.Kiln,
      Column,
      4,
      Fuel(IiexValues.KilnRoastC),
      temperature: IiexValues.KilnRoastC
    );

    ItemStack? drawn = rig.Kiln.DrawBand(Column);

    Assert.NotNull(drawn);
    Assert.True(
      drawn.Collectible.GetTemperature(rig.World.World, drawn) < 100f
    );
  }

  // Fails when every kiln pile is routed to the draw: a pile above the lowest then lifts the bottom band, at the eye.
  [Fact]
  public void Upper_pile_digs_as_before() {
    DrawRig rig = Rig();
    int perBlock = rig.Kiln.ChargeUnitsPerBlock;
    Roast(rig, perBlock, 0f);
    Lay(rig.Kiln, Column, 8, Fuel(IiexValues.KilnRoastC));
    rig.Kiln.SyncChargeBlocks();
    BlockEntityChargePile pile = rig.Pile(2);

    rig.Dig(pile);

    (ItemStack stack, Vec3d at) = Assert.Single(rig.World.Spawns);
    Assert.Equal(new AssetLocation(Charge), stack.Collectible.Code);
    Assert.Equal(pile.Pos.X + 0.5, at.X);
    Assert.Equal(pile.Pos.Z + 0.5, at.Z);
    Assert.Equal(perBlock, Bands(rig.Kiln, Column)[0].Units);
  }

  // Fails when the roasted code falls through to coke.
  [Fact]
  public void Roasted_pile_draws_as_roasted() =>
    Assert.Equal(
      BlockChargePile.RoastedOreElement,
      BlockChargePile.ElementOf(Roasted)
    );

  [Theory]
  [InlineData("iiex:kilncharge", "KilnCharge")]
  [InlineData("iiex:oreclinker", "Clinker")]
  [InlineData("game:flint", "Flint")]
  [InlineData("game:calcined-flint", "CalcinedFlint")]
  public void Kiln_materials_draw_their_own_element(
    string material,
    string element
  ) => Assert.Equal(element, BlockChargePile.ElementOf(material));

  #endregion

  #region The readout

  // Fails when the eye leaves its column's fire and bands out of its readout.
  [Fact]
  public void Eye_reads_its_fire_and_bands() {
    DrawRig rig = Rig();
    Roast(rig, 4, 0f);
    Lay(rig.Kiln, Column, 4, Fuel(IiexValues.KilnRoastC), temperature: 600f);
    Lit(rig.Kiln, Column);

    var sb = new System.Text.StringBuilder();
    rig.Eye.GetBlockInfo(Substitute.For<IPlayer>(), sb);

    string text = sb.ToString();
    Assert.Contains("kilneye-fire", text);
    Assert.Contains("kilneye-bottom", text);
    Assert.Contains("kilneye-roasted", text);
  }

  // Fails when the height line is dropped or read from the wrong band: with 4 roasted units under the fire it names them in blocks.
  [Fact]
  public void Eye_reads_the_height_of_the_fire() {
    DrawRig rig = Rig();
    Roast(rig, 4, 0f);
    Lay(rig.Kiln, Column, 4, Fuel(IiexValues.KilnRoastC), temperature: 600f);
    Lit(rig.Kiln, Column);
    int perBlock = (int)
      ReflectionHelpers.GetProperty(rig.Kiln, "ChargeUnitsPerBlock")!;

    TestLang.Service.ClearReceivedCalls();
    rig.Eye.GetBlockInfo(
      Substitute.For<IPlayer>(),
      new System.Text.StringBuilder()
    );

    TestLang
      .Service.Received()
      .Get(
        Arg.Is<string>(k => k.EndsWith("kilneye-fire-height")),
        Arg.Is<object[]>(a => a.Length == 1 && (float)a[0] == 4f / perBlock)
      );
  }

  // Fails when the out kiln reads the blast furnace's needs-more-charge line: a part-filled kiln lights at any fill.
  [Fact]
  public void Out_kiln_reads_ready_at_any_fill() {
    DrawRig rig = Rig();
    Lay(rig.Kiln, Column, 2, Fuel(IiexValues.KilnRoastC));

    TestLang.Service.ClearReceivedCalls();
    ReflectionHelpers.Invoke(
      rig.Kiln,
      "AppendNotLitInfo",
      new System.Text.StringBuilder()
    );

    TestLang.Service.Received().Get("iiex:kiln-ready");
    TestLang.Service.DidNotReceive().Get("iiex:bf-info-needsmix");
    TestLang
      .Service.Received()
      .Get(
        "iiex:kiln-fill",
        Arg.Is<object[]>(a => a.Length == 2 && (int)a[0] == 2)
      );
  }

  // Fails when an empty out kiln reads charged instead of not lit.
  [Fact]
  public void Empty_out_kiln_reads_not_lit() {
    DrawRig rig = Rig();

    TestLang.Service.ClearReceivedCalls();
    ReflectionHelpers.Invoke(
      rig.Kiln,
      "AppendNotLitInfo",
      new System.Text.StringBuilder()
    );

    TestLang.Service.Received().Get("iiex:kiln-notlit");
    TestLang.Service.DidNotReceive().Get("iiex:kiln-ready");
  }

  // Fails when the lit kiln keeps the retort's draught line or leaves out the banked count.
  [Fact]
  public void Lit_kiln_reads_its_columns_and_not_a_draught() {
    DrawRig rig = Rig(open: false);
    Lay(rig.Kiln, Column, 2, Fuel(IiexValues.KilnRoastC));
    Lit(rig.Kiln, Column);

    TestLang.Service.ClearReceivedCalls();
    ReflectionHelpers.Invoke(
      rig.Kiln,
      "AppendHeatExtras",
      new System.Text.StringBuilder()
    );

    TestLang
      .Service.DidNotReceive()
      .Get(
        Arg.Is<string>(k => k.EndsWith("bf-info-draught")),
        Arg.Any<object[]>()
      );
    TestLang
      .Service.Received()
      .Get(
        "iiex:kiln-banked",
        Arg.Is<object[]>(a => a.Length == 1 && (int)a[0] == 1)
      );
  }

  #endregion
}

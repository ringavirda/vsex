using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using SteelmakingExpanded.BlockStructures.Converter;
using SteelmakingExpanded.BlockStructures.Converter.BlockEntities;
using SteelmakingExpanded.BlockStructures.Converter.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// A converter broken over a charge that has gone solid hands the charge back as metal bits, however
/// the charge got cold: the production tick that latches the charge solid only runs while the whole
/// plant stands aligned, so a vessel broken while its plant is incomplete is judged on the charge's
/// own temperature.
/// </summary>
public class ConverterBreakDropTests {
  private const int Units = 600;
  private const float IronMelt = 1500f;

  // The break mangles up to two bits' worth of the charge.
  private static int MinBits(int units) =>
    (units - 2 * SmexValues.MoltenUnitsPerBit) / SmexValues.MoltenUnitsPerBit;

  private static int MaxBits(int units) => units / SmexValues.MoltenUnitsPerBit;

  private sealed class Plant {
    public readonly ConverterRig Rig = new();
    public readonly BlockPos VesselPos;
    public readonly BlockConverterBessemer VesselBlock;
    public readonly BlockConverterControl ControlBlock;

    public Plant() {
      Rig.World.RegisterItem("game:metalbit-steel");
      ControlBlock = TestBlocks.Configure(
        new BlockConverterControl(),
        "smex:converterbessemercontrol-north",
        1,
        ("side", "north")
      );
      Rig.World.Place(Rig.Control.Pos, ControlBlock, Rig.Control);
      VesselPos = (BlockPos)
        ReflectionHelpers.Invoke(Rig.Control, "GetGlobalPos", 0, 0, 2)!;
      VesselBlock = TestBlocks.Configure(
        new BlockConverterBessemer(),
        "smex:converterbessemer-north",
        20,
        ("side", "north")
      );
      var vessel = new BlockEntityConverterBessemer {
        Pos = VesselPos.Copy(),
        Block = VesselBlock,
      };
      Rig.World.Place(VesselPos, VesselBlock, vessel);
      Rig.World.Attach(vessel);
      vessel.LinkControl(Rig.Control.Pos);
    }

    public BlockEntityConverterControl Control =>
      (BlockEntityConverterControl)Rig.World.GetBlockEntity(Rig.Control.Pos)!;

    public ItemStack? Content =>
      ReflectionHelpers.GetField(Control, "_content") as ItemStack;

    public Plant Charge(string code, int units, float temp) {
      ReflectionHelpers.SetField(
        Control,
        "_content",
        MoltenMetal.CreateStack(Rig.World.World, code, temp)
      );
      ReflectionHelpers.SetField(Control, "_contentUnits", units);
      return this;
    }

    public void Scrap(string code, int units) =>
      (
        (Dictionary<string, int>)ReflectionHelpers.GetField(Control, "_scrap")!
      ).Add(code, units);

    public Plant Cool(float temp) {
      MoltenMetal.SetTemperature(Rig.World.World, Content!, temp);
      return this;
    }

    // A tick of the plant as it stands: the rig's vessel has no construction behaviour, so the tick
    // stops at its gates, as it does in a plant with a missing or misaligned part.
    public Plant Tick() {
      ReflectionHelpers.Invoke(Control, "OnProductionTick", 1f);
      return this;
    }

    public void Break() =>
      VesselBlock.OnBlockBroken(Rig.World.World, VesselPos, null);

    public void Explode(Block block, BlockPos pos) =>
      block.OnBlockExploded(
        Rig.World.World,
        pos,
        pos.AddCopy(3, 0, 0),
        EnumBlastType.RockBlast,
        null
      );

    public void DestroyControl(bool exploded) {
      BlockPos pos = Rig.Control.Pos.Copy();
      if (exploded)
        Explode(ControlBlock, pos);
      else
        ControlBlock.OnBlockBroken(Rig.World.World, pos, null);
    }

    public int Bits(string code) =>
      Rig
        .World.Drops.Where(d => d.Collectible?.Code?.ToString() == code)
        .Sum(d => d.StackSize);
  }

  #region Break

  [Theory]
  [InlineData(ConverterOpState.Normal, false)]
  [InlineData(ConverterOpState.Normal, true)]
  [InlineData(ConverterOpState.Filling, false)]
  [InlineData(ConverterOpState.Pouring, true)]
  public void A_charge_that_cooled_while_the_plant_stood_incomplete_drops_its_bits(
    ConverterOpState state,
    bool fromFiller
  ) {
    var plant = new Plant()
      .Charge("game:ingot-iron", Units, 1700f)
      .Tick()
      .Cool(100f)
      .Tick();
    ReflectionHelpers.SetProperty(plant.Control, "OpState", state);

    if (fromFiller) {
      BlockPos cell = plant.VesselPos.AddCopy(0, 1, 0);
      plant.Rig.World.PlaceFiller(cell, principal: plant.VesselPos);
      plant.Rig.World.Filler.OnBlockBroken(plant.Rig.World.World, cell, null!);
    } else
      plant.Break();

    Assert.InRange(
      plant.Bits("game:metalbit-iron"),
      MinBits(Units),
      MaxBits(Units)
    );
    Assert.Null(plant.Content);
  }

  [Theory]
  [InlineData("game:ingot-iron", "game:metalbit-iron", 100f)]
  [InlineData("game:ingot-iron", "game:metalbit-iron", 1400f)]
  [InlineData("game:ingot-steel", "game:metalbit-steel", 100f)]
  [InlineData("game:ingot-steel", "game:metalbit-steel", 1400f)]
  public void Each_metal_drops_its_own_bits_hardened_or_part_cooled(
    string metal,
    string bit,
    float temp
  ) {
    var plant = new Plant().Charge(metal, Units, 1700f).Tick().Cool(temp);

    plant.Break();

    Assert.InRange(plant.Bits(bit), MinBits(Units), MaxBits(Units));
  }

  [Theory]
  [InlineData(1, 0)]
  [InlineData(4, 0)]
  [InlineData(7, 1)]
  public void A_charge_gives_only_the_whole_bits_in_it(int units, int bits) {
    var plant = new Plant()
      .Charge("game:ingot-iron", units, 1700f)
      .Tick()
      .Cool(100f);

    plant.Break();

    Assert.Equal(bits, plant.Bits("game:metalbit-iron"));
    Assert.Null(plant.Content);
  }

  // Red with the breaking loss, up to two bits by chance, taking the last whole bit.
  [Fact]
  public void The_breaking_loss_leaves_the_last_bit() {
    for (int i = 0; i < 40; i++) {
      var plant = new Plant()
        .Charge("game:ingot-iron", 7, 1700f)
        .Tick()
        .Cool(100f);

      plant.Break();

      Assert.Equal(1, plant.Bits("game:metalbit-iron"));
    }
  }

  [Fact]
  public void A_charge_still_molten_when_broken_drops_no_bits() {
    var plant = new Plant().Charge("game:ingot-iron", Units, 1700f).Tick();

    plant.Break();

    Assert.Equal(0, plant.Bits("game:metalbit-iron"));
  }

  [Fact]
  public void A_charge_saved_molten_and_cooled_after_the_reload_drops_its_bits() {
    var plant = new Plant().Charge("game:ingot-iron", Units, 1700f).Tick();
    plant.Rig.World.Reload(plant.Rig.Control.Pos);
    plant.Cool(100f).Tick();

    plant.Break();

    Assert.InRange(
      plant.Bits("game:metalbit-iron"),
      MinBits(Units),
      MaxBits(Units)
    );
  }

  #endregion

  #region Chisel

  [Fact]
  public void A_small_residue_that_hardened_while_the_plant_stood_incomplete_can_be_chiselled() {
    int residue = (int)(
      SmexValues.BessemerChiselMaxFraction
      * SmexValues.BessemerConverterCapacity
      / 2
    );
    var plant = new Plant()
      .Charge("game:ingot-iron", residue, 1700f)
      .Tick()
      .Cool(100f)
      .Tick();

    ItemStack? chipped = plant.Control.ChiselOutContent();

    Assert.Equal("game:metalbit-iron", chipped?.Collectible.Code.ToString());
    Assert.Equal(residue / SmexValues.MoltenUnitsPerBit, chipped!.StackSize);
  }

  #endregion

  #region Explosion

  [Fact]
  public void A_solid_charge_blown_up_with_the_vessel_drops_its_bits() {
    var plant = new Plant()
      .Charge("game:ingot-iron", Units, 1700f)
      .Tick()
      .Cool(100f);

    plant.VesselBlock.OnBlockExploded(
      plant.Rig.World.World,
      plant.VesselPos,
      plant.VesselPos.AddCopy(3, 0, 0),
      EnumBlastType.RockBlast,
      null
    );

    Assert.InRange(
      plant.Bits("game:metalbit-iron"),
      MinBits(Units),
      MaxBits(Units)
    );
    Assert.Null(plant.Content);
  }

  // Red with the fillers left out of OnBlockExploded: the unseen solid cells stay.
  [Fact]
  public void A_blown_up_vessel_takes_its_unseen_cells_with_it() {
    var plant = new Plant();
    var type = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          ModTree.Root,
          "smex/assets/smex/blocktypes/converter/bessemer.json"
        )
      )
    );
    plant.VesselBlock.Attributes = new JsonObject(type["attributes"]!);
    TestWorld world = plant.Rig.World;
    BlockPos[] cells =
    [
      .. StructureFillers
        .FootprintCells(
          plant.VesselBlock,
          plant.VesselPos,
          plant.VesselBlock.StructureAngle
        )
        .Select(c => c.Pos),
    ];
    foreach (BlockPos cell in cells)
      world.PlaceFiller(cell, principal: plant.VesselPos);
    BlockPos other = plant.VesselPos.AddCopy(9, 0, 0);
    world.PlaceFiller(other);

    plant.Explode(plant.VesselBlock, plant.VesselPos);

    Assert.NotEmpty(cells);
    Assert.All(cells, c => Assert.Equal(0, world.GetBlock(c).Id));
    Assert.Same(world.Filler, world.GetBlock(other));
  }

  #endregion

  #region Refused

  // Fails when the vessel or the control empties the charge before the base call, or without asking whether the
  // struck block still stands.
  [Theory]
  [InlineData(false, false, 100f)]
  [InlineData(false, true, 100f)]
  [InlineData(true, false, 100f)]
  [InlineData(true, true, 100f)]
  [InlineData(false, false, 1700f)]
  [InlineData(false, true, 1700f)]
  [InlineData(true, false, 1700f)]
  [InlineData(true, true, 1700f)]
  public void A_plant_whose_break_is_refused_keeps_its_charge(
    bool control,
    bool exploded,
    float temp
  ) {
    var plant = new Plant()
      .Charge("game:ingot-iron", Units, 1700f)
      .Tick()
      .Cool(temp);
    plant.Scrap("game:metalbit-steel", 50);
    ReflectionHelpers.SetField(plant.Control, "_processSeconds", 42f);
    Block struck = control ? plant.ControlBlock : plant.VesselBlock;
    RefusingBehavior.Guard(struck);

    for (int i = 0; i < 3; i++)
      Strike();

    Assert.Empty(plant.Rig.World.Drops);
    Assert.NotNull(plant.Content);
    Assert.Equal(
      Units,
      ReflectionHelpers.GetField(plant.Control, "_contentUnits")
    );
    Assert.Equal(
      42f,
      ReflectionHelpers.GetField(plant.Control, "_processSeconds")
    );

    RefusingBehavior.Release(struck);
    Strike();

    Assert.Equal(
      50 / SmexValues.MoltenUnitsPerBit,
      plant.Bits("game:metalbit-steel")
    );
    int bits = plant.Bits("game:metalbit-iron");
    if (temp > IronMelt)
      Assert.Equal(0, bits);
    else
      Assert.InRange(bits, MinBits(Units), MaxBits(Units));

    void Strike() {
      if (control)
        plant.DestroyControl(exploded);
      else if (exploded)
        plant.Explode(plant.VesselBlock, plant.VesselPos);
      else
        plant.Break();
    }
  }

  #endregion

  #region Control

  // Red without the control's own OnBlockBroken (false) and OnBlockExploded (true).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_destroyed_control_gives_the_solid_charge_and_the_scrap(
    bool exploded
  ) {
    var plant = new Plant()
      .Charge("game:ingot-iron", Units, 1700f)
      .Tick()
      .Cool(100f);
    plant.Scrap("game:metalbit-steel", 50);

    plant.DestroyControl(exploded);

    Assert.InRange(
      plant.Bits("game:metalbit-iron"),
      MinBits(Units),
      MaxBits(Units)
    );
    Assert.Equal(
      50 / SmexValues.MoltenUnitsPerBit,
      plant.Bits("game:metalbit-steel")
    );
  }

  [Fact]
  public void A_control_destroyed_over_a_molten_charge_gives_no_bits() {
    var plant = new Plant().Charge("game:ingot-iron", Units, 1700f).Tick();

    plant.DestroyControl(exploded: false);

    Assert.Equal(0, plant.Bits("game:metalbit-iron"));
  }

  // Red with the control's charge left in place after its drop: the vessel pays it a second time.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void One_blast_over_control_and_vessel_pays_the_charge_once(
    bool controlFirst
  ) {
    var plant = new Plant()
      .Charge("game:ingot-iron", Units, 1700f)
      .Tick()
      .Cool(100f);

    if (controlFirst)
      plant.DestroyControl(exploded: true);
    plant.Explode(plant.VesselBlock, plant.VesselPos);
    if (!controlFirst)
      plant.DestroyControl(exploded: true);

    Assert.InRange(
      plant.Bits("game:metalbit-iron"),
      MinBits(Units),
      MaxBits(Units)
    );
  }

  // Red without the mirror synced after the hand-over: the standing vessel still shows its charge.
  [Fact]
  public void The_vessel_left_standing_shows_no_charge() {
    var plant = new Plant()
      .Charge("game:ingot-iron", Units, 1700f)
      .Tick()
      .Cool(100f);
    var vessel = (BlockEntityConverterBessemer)
      plant.Rig.World.GetBlockEntity(plant.VesselPos)!;
    vessel.UpdateMirror(true, Units, ConverterOpState.Normal);

    plant.DestroyControl(exploded: false);

    Assert.Equal(0, ReflectionHelpers.GetField(vessel, "_chargeUnits"));
  }

  #endregion
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Molten;

/// <summary>The laws of arriving heat of a <see cref="MoltenHold"/>, the keys it stores, the stack it carries,
/// and what it may not know. <see cref="MoltenTraceTests"/> covers the rest through its owners.</summary>
[Collection("MetalRegistry")] // MoltenMetal.SlagCode reads the process-wide registry
public class MoltenHoldTests {
  private const string Iron = "game:ingot-iron";
  private const string Slag = "game:ingot-slag";
  private const float Rate = 60f;

  private readonly TestWorld _world = new();
  private int _changes;

  public MoltenHoldTests() {
    MetalRegistry.Clear();
    _world.RegisterItem(Iron, 1500f);
    _world.RegisterItem(Slag, 720f);
  }

  private MoltenHold NewHold(ArrivalHeat heat) => new(heat, () => _changes++);

  private int Run(
    MoltenHold hold,
    int units,
    string metal,
    float temperature
  ) => hold.RunIn(_world.World, units, metal, temperature, 100, Rate);

  private sealed class Host : BlockEntity { }

  // Fails when the hosted cell lists no hold, or one that is not the one it reads.
  [Fact]
  public void A_hosted_cell_lists_the_hold_it_reads() {
    var cell = new BEBehaviorMoltenCell(new Host());

    Assert.Single(cell.MoltenHolds).Units = 7;

    Assert.Equal(7, cell.CellAmount);
  }

  #region Arriving heat

  // Fails when either law is read as the other.
  [Theory]
  [InlineData(ArrivalHeat.Mean, 1700f, 1700f)]
  [InlineData(ArrivalHeat.Incoming, 1600f, 1600f)]
  public void The_same_metal_arriving_takes_the_laws_temperature(
    ArrivalHeat heat,
    float bare,
    float underSlag
  ) {
    MoltenHold clean = NewHold(heat);
    Run(clean, 20, Iron, 1800f);
    Run(clean, 20, Iron, 1600f);
    Assert.Equal(bare, clean.Temperature);

    MoltenHold slagged = NewHold(heat);
    Run(slagged, 10, Iron, 1800f);
    Run(slagged, 10, Slag, 1800f);
    Run(slagged, 20, Iron, 1600f);
    Assert.Equal(underSlag, slagged.Temperature);
  }

  // Fails when Incoming takes the arriving temperature of a material that is not the one standing.
  [Theory]
  [InlineData(ArrivalHeat.Mean)]
  [InlineData(ArrivalHeat.Incoming)]
  public void The_other_material_arriving_gives_the_mean_under_every_law(
    ArrivalHeat heat
  ) {
    MoltenHold slagOnIron = NewHold(heat);
    Run(slagOnIron, 20, Iron, 1800f);
    Run(slagOnIron, 20, Slag, 1600f);
    Assert.Equal(1700f, slagOnIron.Temperature);

    MoltenHold ironUnderSlag = NewHold(heat);
    Run(ironUnderSlag, 20, Slag, 1600f);
    Run(ironUnderSlag, 20, Iron, 1800f);
    Assert.Equal(1700f, ironUnderSlag.Temperature);
  }

  // Fails when the carrier is stamped with the mean under Incoming: the next thermal update reads 1700.
  [Fact]
  public void The_metal_cools_from_the_temperature_the_law_gave() {
    MoltenHold hold = NewHold(ArrivalHeat.Incoming);
    Run(hold, 20, Iron, 1800f);
    Run(hold, 20, Iron, 1600f);

    Assert.Equal(
      MoltenThermalChange.None,
      hold.UpdateThermal(_world.World, Rate, true)
    );
    Assert.Equal(1600f, hold.Temperature);
  }

  #endregion

  #region Changes told to the owner

  // Fails when UpdateThermal reports a move for metal that set, or a set metal sets again.
  [Fact]
  public void A_thermal_update_answers_what_changed_and_calls_nothing() {
    MoltenHold hold = NewHold(ArrivalHeat.Mean);
    Run(hold, 20, Iron, 1600f);
    _changes = 0;

    _world.AdvanceHours(0.1);
    Assert.Equal(
      MoltenThermalChange.Temperature,
      hold.UpdateThermal(_world.World, Rate, true)
    );
    _world.AdvanceHours(0.5);
    Assert.Equal(
      MoltenThermalChange.Set,
      hold.UpdateThermal(_world.World, Rate, true)
    );
    Assert.Equal(
      MoltenThermalChange.None,
      hold.UpdateThermal(_world.World, Rate, true)
    );
    Assert.True(hold.IsSet);
    Assert.Equal(0, _changes);
  }

  #endregion

  #region Drawn stack

  // Fails when an empty or unknown code gives a stack, the same metal gives a new one, or another metal keeps the old.
  [Fact]
  public void The_drawn_stack_is_kept_until_the_metal_changes() {
    Assert.Null(MoltenHold.StackOf(_world.World, ""));
    Assert.Null(MoltenHold.StackOf(_world.World, "game:ingot-nothing"));

    ItemStack iron = MoltenHold.StackOf(_world.World, Iron)!;
    Assert.Equal(Iron, iron.Collectible.Code.ToString());
    Assert.Same(iron, MoltenHold.StackOf(_world.World, Iron, iron));
    Assert.Equal(
      Slag,
      MoltenHold.StackOf(_world.World, Slag, iron)!.Collectible.Code.ToString()
    );
    Assert.Null(MoltenHold.StackOf(_world.World, "", iron));
  }

  #endregion

  #region Keys

  // Fails when a null name is written, or read, or when a name left out drops what is held.
  [Fact]
  public void Names_left_out_are_neither_written_nor_read() {
    MoltenHold hold = NewHold(ArrivalHeat.Mean);
    Run(hold, 20, Iron, 1000f);
    Run(hold, 10, Slag, 1000f);
    hold.UpdateThermal(_world.World, Rate, true);
    Assert.True(hold.IsSet);

    var tree = new TreeAttribute();
    var keys = new MoltenHoldKeys("a", "m", "t");
    hold.Save(tree, keys);
    Assert.Equal(["a", "m", "t"], tree.Select(e => e.Key).Order());

    MoltenHold loaded = NewHold(ArrivalHeat.Mean);
    loaded.Load(tree, keys);
    Assert.Equal(new MoltenBath(Iron, 20, 0, 1000f), loaded.Bath);
    Assert.False(loaded.IsSet);
  }

  #endregion

  #region A carried stack

  private ItemStack Stack(string code, float temperature) =>
    MoltenMetal.CreateStack(_world.World, code, temperature)!;

  // Fails when Hold leaves the set latch up or counts no sound metal under slag, or ReadCarrier reads a stack that
  // holds no units.
  [Fact]
  public void A_stack_taken_in_is_the_whole_content() {
    MoltenHold hold = NewHold(ArrivalHeat.Incoming);
    ItemStack iron = Stack(Iron, 1000f);
    hold.IsSet = true;

    hold.Hold(iron, 20, 5);
    Assert.Same(iron, hold.Carrier);
    Assert.Equal(Iron, hold.Metal);
    Assert.False(hold.IsSet);
    Assert.Equal(20, hold.SoundUnits);
    Assert.Equal(0f, hold.Temperature);
    hold.ReadCarrier(_world.World);
    Assert.Equal(1000f, hold.Temperature);

    hold.Temperature = 0f;
    hold.Hold(iron, 0);
    hold.ReadCarrier(_world.World);
    Assert.Equal(0f, hold.Temperature);

    hold.Hold(null, 20);
    hold.ReadCarrier(_world.World);
    Assert.Equal("", hold.Metal);
    Assert.Equal(0f, hold.Temperature);
    Assert.Equal(0, _changes);
  }

  // Fails when the arriving stack itself or a stack built from its code is carried, or when units left without a metal
  // refuse the next one.
  [Fact]
  public void An_arriving_stack_is_carried_as_a_copy_with_its_attributes() {
    MoltenHold hold = NewHold(ArrivalHeat.Incoming);
    ItemStack arriving = Stack(Iron, 1800f);
    arriving.StackSize = 5;
    arriving.Attributes.SetBool("mark", true);
    hold.Hold(null, 25);

    Assert.Equal(10, hold.RunIn(_world.World, 10, arriving, 1600f, 100, Rate));
    Assert.Equal(new MoltenBath(Iron, 35, 0, 1600f), hold.Bath);
    Assert.NotSame(arriving, hold.Carrier);
    Assert.Equal(1, hold.Carrier!.StackSize);
    Assert.True(hold.Carrier.Attributes.GetBool("mark"));
    Assert.Equal(
      Rate,
      ((ITreeAttribute)hold.Carrier.Attributes["temperature"]).GetFloat(
        "cooldownSpeed"
      )
    );
    Assert.Equal(5, arriving.StackSize);
    Assert.Equal(1, _changes);
  }

  // Fails when a stack that is not the bottom layer's metal is carried as the metal's.
  [Fact]
  public void An_arriving_stack_of_the_upper_layer_is_not_carried() {
    MoltenHold hold = NewHold(ArrivalHeat.Mean);
    hold.Metal = Iron;
    hold.Units = 20;

    hold.RunIn(_world.World, 10, Stack(Slag, 1600f), 1600f, 100, Rate);

    Assert.Equal(10, hold.Slag);
    Assert.Equal(Iron, hold.Carrier!.Collectible.Code.ToString());
  }

  // Fails when the metal is kept from before the mapping, a lost stack is kept, or the units go with it.
  [Fact]
  public void A_mapped_stack_names_the_metal() {
    MoltenHold hold = NewHold(ArrivalHeat.Incoming);
    ItemStack iron = Stack(Iron, 1000f);
    hold.Hold(iron, 20, 5);

    hold.LoadMapping(
      _world.World,
      [],
      new() { [iron.Id] = new AssetLocation(Slag) }
    );
    Assert.Equal(Slag, hold.Metal);

    _world.Log.Expect(EnumLogType.Warning, "Cannot fix itemstack mapping");
    hold.LoadMapping(
      _world.World,
      [],
      new() { [iron.Id] = new AssetLocation("game:ingot-nowhere") }
    );
    Assert.Null(hold.Carrier);
    Assert.Equal("", hold.Metal);
    Assert.Equal((20, 5), (hold.Units, hold.Slag));

    hold.LoadMapping(_world.World, [], []);
    Assert.Equal((20, 5), (hold.Units, hold.Slag));
  }

  // Fails when the load maps only the carried stack's own id.
  [Fact]
  public void A_stack_nested_in_the_carried_one_is_mapped_too() {
    MoltenHold hold = NewHold(ArrivalHeat.Incoming);
    ItemStack iron = Stack(Iron, 1000f);
    Item slag = _world.World.GetItem(new AssetLocation(Slag))!;
    iron.Attributes.SetItemstack("inner", new ItemStack(slag));
    hold.Hold(iron, 20, 5);

    var blocks = new Dictionary<int, AssetLocation>();
    var items = new Dictionary<int, AssetLocation>();
    hold.StoreMapping(_world.World, blocks, items);
    slag.ItemId += 500;
    hold.LoadMapping(_world.World, blocks, items);

    Assert.Equal(
      slag.ItemId,
      hold.Carrier!.Attributes.GetItemstack("inner").Id
    );
  }

  // Fails when a stack name writes a code or a temperature, or a slag name left out is written or read.
  [Fact]
  public void A_stack_is_saved_under_its_own_names() {
    MoltenHold hold = NewHold(ArrivalHeat.Incoming);
    hold.Hold(Stack(Iron, 1000f), 20, 5);
    var keys = MoltenHoldKeys.OfStack("s", "a");

    var tree = new TreeAttribute();
    hold.Save(tree, keys);
    Assert.Equal(["a", "s"], tree.Select(e => e.Key).Order());

    MoltenHold loaded = NewHold(ArrivalHeat.Incoming);
    loaded.Load(tree, keys, _world.World);
    Assert.Equal(new MoltenBath(Iron, 20, 0, 0f), loaded.Bath);
  }

  #endregion

  #region What a hold may not know

  private const BindingFlags All =
    BindingFlags.Instance
    | BindingFlags.Static
    | BindingFlags.Public
    | BindingFlags.NonPublic;

  // Fails when a member of the hold names a position or a block entity, or a field keeps an api or a world.
  [Fact]
  public void No_member_knows_a_place() {
    Type hold = typeof(MoltenHold);
    Type[] fields = [.. hold.GetFields(All).Select(f => f.FieldType)];
    IEnumerable<Type> signatures = hold.GetMethods(All)
      .Cast<MethodBase>()
      .Concat(hold.GetConstructors(All))
      .SelectMany(m => m.GetParameters())
      .Select(p => p.ParameterType)
      .Concat(hold.GetMethods(All).Select(m => m.ReturnType));

    Assert.NotEmpty(fields);
    Assert.DoesNotContain(
      fields.Concat(signatures),
      t => Is<BlockPos>(t) || Is<BlockEntity>(t) || Is<ICoreAPI>(t)
    );
    Assert.DoesNotContain(fields, Is<IWorldAccessor>);
  }

  private static bool Is<T>(Type type) => typeof(T).IsAssignableFrom(type);

  #endregion
}

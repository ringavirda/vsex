using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Laws that hold for every furnace in the suite, wherever it is declared, called from each suite
/// that hosts a furnace leaf; the class's own tests feed each law's rule a planted defect.
/// </summary>
public class FurnaceBranchGuards {
  #region The scan

  /// <summary>Every assembly reachable from this test host, walked transitively.</summary>
  private static Assembly[] LoadedClosure() {
    var seen = new Dictionary<string, Assembly>(StringComparer.Ordinal);
    var pending = new Queue<Assembly>(AppDomain.CurrentDomain.GetAssemblies());

    while (pending.Count > 0) {
      Assembly asm = pending.Dequeue();
      if (
        asm.IsDynamic || !seen.TryAdd(asm.GetName().Name ?? asm.FullName!, asm)
      )
        continue;

      foreach (AssemblyName reference in asm.GetReferencedAssemblies()) {
        try {
          pending.Enqueue(Assembly.Load(reference));
        } catch {
          // A reference this host cannot resolve cannot contain a furnace this host could load either.
        }
      }
    }

    return seen.Values.ToArray();
  }

  /// <summary>Every concrete furnace in the loaded closure - iiex's own and any downstream mod's. A private nested class is a test's own subclass and is not a furnace the mod ships.</summary>
  public static Type[] Leaves() =>
    LoadedClosure()
      .SelectMany(asm => {
        try {
          return asm.GetTypes();
        } catch (ReflectionTypeLoadException ex) {
          // A half-loadable assembly still reports the types that did load.
          return ex.Types.Where(t => t is not null).Select(t => t!).ToArray();
        }
      })
      .Where(t =>
        !t.IsAbstract
        && !t.IsNestedPrivate
        && typeof(BlockEntityFurnaceCore).IsAssignableFrom(t)
      )
      .Distinct()
      .ToArray();

  #endregion

  #region Law 1 - the branch owns the layered-charge flag

  /// <summary>The layered-charge flag is declared on an abstract branch type and sealed there.</summary>
  public static void TheBranchOwnsTheLayeredChargeFlag() {
    Type[] leaves = Leaves();
    Premise.NotEmpty(leaves, "furnace block entity leaves");

    foreach (Type leaf in leaves) {
      string? fault = LayeredChargeFlagFault(leaf);
      Assert.True(fault == null, fault);
    }
  }

  /// <summary>Null when <paramref name="leaf"/>'s non-public <c>ShaftHoldsLayeredCharge</c> is
  /// declared on an abstract type and sealed there; otherwise the failure message.</summary>
  public static string? LayeredChargeFlagFault(Type leaf) {
    PropertyInfo? flag = leaf.GetProperty(
      "ShaftHoldsLayeredCharge",
      BindingFlags.Instance | BindingFlags.NonPublic
    );
    if (flag?.DeclaringType is not { IsAbstract: true })
      return $"{leaf.Name} declares ShaftHoldsLayeredCharge itself; the branch class owns it";
    if (!flag.GetMethod!.IsFinal)
      return $"{leaf.Name} inherits ShaftHoldsLayeredCharge from {flag.DeclaringType.Name}, "
        + "which does not seal it - so a leaf can still opt itself onto the wrong charge model";
    return null;
  }

  #endregion

  #region Law 3 - nothing anywhere can assign a furnace's state

  /// <summary>
  /// No furnace in any mod may expose a settable <c>State</c>, at any accessibility, and the property
  /// must be declared on <c>BlockEntityFurnaceCore</c> itself.
  /// </summary>
  public static void NoFurnaceExposesASettableState() {
    Type[] leaves = Leaves();
    Premise.NotEmpty(leaves, "furnace block entity leaves");

    foreach (Type leaf in leaves) {
      string? fault = SettableStateFault(leaf, typeof(BlockEntityFurnaceCore));
      Assert.True(fault == null, fault);
    }
  }

  /// <summary>Null when <paramref name="leaf"/>'s <c>State</c> is declared on
  /// <paramref name="owner"/> and has no setter at any accessibility; otherwise the failure
  /// message.</summary>
  public static string? SettableStateFault(Type leaf, Type owner) {
    PropertyInfo? state = leaf.GetProperty(
      nameof(BlockEntityFurnaceCore.State),
      BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
    );
    if (state?.DeclaringType != owner)
      return $"{leaf.Name} declares its own State (on {state?.DeclaringType?.Name}); the label belongs to "
        + $"{owner.Name}, and a shadowing property is a second answer to what the furnace is doing";
    // Read through the leaf, a base type's private setter is invisible.
    PropertyInfo declared = owner.GetProperty(
      state.Name,
      BindingFlags.Instance
        | BindingFlags.Public
        | BindingFlags.NonPublic
        | BindingFlags.DeclaredOnly
    )!;
    if (declared.GetSetMethod(nonPublic: true) != null)
      return $"{leaf.Name}.State has a setter. A derived branch recomputes the label every tick, so anything "
        + "that assigns it is writing a value the next tick throws away - see the remark on the property";
    return null;
  }

  #endregion

  #region Law 2 - no firebox asks for more fuel than it can hold

  /// <summary>
  /// A firebox's charge capacity must not exceed <c>cells x capacity</c>, checked per leaf and per
  /// blocktype that names it as its <c>entityClass</c>.
  /// </summary>
  public static void NoFireboxAsksForMoreThanItsCellsCanHold() {
    int perCell = FuelBedText.DefaultCellCapacity;

    Type[] fireboxes = Leaves()
      .Where(t => typeof(BlockEntityFireboxFurnace).IsAssignableFrom(t))
      .ToArray();
    Premise.NotEmpty(fireboxes, "firebox leaves");

    foreach (Type leaf in fireboxes) {
      List<ExBlockDef> layouts = LayoutsNaming(leaf);
      Assert.True(
        layouts.Count > 0,
        $"{leaf.Name} is a firebox furnace that no code-first blocktype in {leaf.Assembly.GetName().Name} "
          + "names as its entityClass, so there is no drawing to read its firebox out of"
      );

      foreach (ExBlockDef def in layouts) {
        var be = (BlockEntityMultiblockStructure)
          Activator.CreateInstance(leaf)!;
        FurnaceLayoutRig.OrientWithLayout(
          be,
          def,
          $"{def.Code}-north",
          "north"
        );

        int cells = (int)ReflectionHelpers.GetProperty(be, "FireboxCellCount")!;
        int threshold = (int)
          ReflectionHelpers.GetProperty(be, "ChargeCapacityUnits")!;

        string? fault = FireboxCapacityFault(
          $"{leaf.Name} on {def.Code}",
          threshold,
          cells,
          perCell
        );
        Assert.True(fault == null, fault);
      }
    }
  }

  /// <summary>Null when a firebox of <paramref name="cells"/> cells holding
  /// <paramref name="perCell"/> u each reports <paramref name="threshold"/> u of capacity: above zero and
  /// at most the cells' total; otherwise the failure message, opening with
  /// <paramref name="where"/>.</summary>
  public static string? FireboxCapacityFault(
    string where,
    int threshold,
    int cells,
    int perCell
  ) {
    if (threshold <= 0)
      return $"{where} has no capacity (ChargeCapacityUnits = {threshold})";
    if (threshold > cells * perCell)
      return $"{where} reports {threshold} u of capacity but its {cells}-cell firebox holds at "
        + $"most {cells * perCell} u ({perCell} per cell = "
        + $"{FuelBedText.DefaultLayersPerCell} layers x {FuelBedText.DefaultUnitsPerLayer} u) "
        + "- it can never be full";
    return null;
  }

  #endregion

  #region Law 4 - no firebox counts a disruption it can never clear

  /// <summary>A firebox's <c>DisruptionMixFloor</c> must not exceed its own <c>ChargeCapacityUnits</c>.</summary>
  public static void NoFireboxCarriesAFloorAboveItsOwnCapacity() {
    Type[] fireboxes = Leaves()
      .Where(t => typeof(BlockEntityFireboxFurnace).IsAssignableFrom(t))
      .ToArray();
    Premise.NotEmpty(fireboxes, "firebox leaves");

    foreach (Type leaf in fireboxes) {
      List<ExBlockDef> layouts = LayoutsNaming(leaf);
      Assert.True(
        layouts.Count > 0,
        $"{leaf.Name} is a firebox furnace that no code-first blocktype in {leaf.Assembly.GetName().Name} "
          + "names as its entityClass, so there is no drawing to read its firebox out of"
      );

      foreach (ExBlockDef def in layouts) {
        var be = (BlockEntityMultiblockStructure)
          Activator.CreateInstance(leaf)!;
        FurnaceLayoutRig.OrientWithLayout(
          be,
          def,
          $"{def.Code}-north",
          "north"
        );

        int capacity = (int)
          ReflectionHelpers.GetProperty(be, "ChargeCapacityUnits")!;
        int floor = (int)
          ReflectionHelpers.GetProperty(be, "DisruptionMixFloor")!;

        string? fault = DisruptionFloorFault(
          $"{leaf.Name} on {def.Code}",
          floor,
          capacity
        );
        Assert.True(fault == null, fault);
      }
    }
  }

  /// <summary>Null when a disruption <paramref name="floor"/> in u is at most the firebox's
  /// <paramref name="capacity"/> in u; otherwise the failure message, opening with
  /// <paramref name="where"/>.</summary>
  public static string? DisruptionFloorFault(
    string where,
    int floor,
    int capacity
  ) =>
    floor <= capacity
      ? null
      : $"{where} counts a disruption below {floor} u but its firebox holds at most "
        + $"{capacity} u - a full hearth is under the floor on the tick it lights, so it goes out on "
        + "the extinguish grace and the fuel clock is never reached";

  #endregion

  #region Law 5 - every hearth can reach the temperature it works at

  /// <summary>
  /// Every firebox's process threshold is reachable by its own heat balance at best case: full firebox,
  /// damper open, both doors shut.
  /// </summary>
  public static void EveryFireboxReachesItsOwnProcessTemperature() {
    Type[] fireboxes = Leaves()
      .Where(t => typeof(BlockEntityFireboxFurnace).IsAssignableFrom(t))
      .ToArray();
    Premise.NotEmpty(fireboxes, "firebox leaves");

    foreach (Type leaf in fireboxes)
      foreach (ExBlockDef def in LayoutsNaming(leaf)) {
        var be = (BlockEntityMultiblockStructure)Activator.CreateInstance(leaf)!;
        be.Pos = new BlockPos(0, 16, 0);
        new TestWorld().Attach(be);
        FurnaceLayoutRig.OrientWithLayout(be, def, $"{def.Code}-north", "north");
        ReflectionHelpers.Invoke(be, "CacheAttributes");

        float threshold = (float)
          ReflectionHelpers.GetProperty(be, "MeltingPoint")!;
        float height = (float)
          ReflectionHelpers.GetProperty(be, "RatedStackHeightMetres")!;

        string? fault = ProcessTemperatureFault(
          $"{leaf.Name} on {def.Code}",
          threshold,
          DraughtSettle.Settles(be, height),
          height
        );
        Assert.True(fault == null, fault);
      }
  }

  /// <summary>Null when a hearth settling at <paramref name="settles"/> deg C reaches its process
  /// <paramref name="threshold"/> in deg C; otherwise the failure message, opening with
  /// <paramref name="where"/> and naming the <paramref name="heightM"/> of its stack in m.</summary>
  public static string? ProcessTemperatureFault(
    string where,
    float threshold,
    float settles,
    float heightM
  ) =>
    settles >= threshold
      ? null
      : $"{where} works at {threshold} C but its own {heightM} m stack settles "
        + $"at {settles} C - it lights, holds and never reaches its process. Move the losses or the "
        + "stack, not the process temperature";

  #endregion

  #region Shared

  /// <summary>
  /// Every code-first blocktype in <paramref name="leaf"/>'s own assembly that names it as its
  /// <c>entityClass</c>.
  /// </summary>
  private static List<ExBlockDef> LayoutsNaming(Type leaf) {
    const string probeDomain = "branchguardprobe";
    string suffix = "." + leaf.Name;
    var found = new List<ExBlockDef>();

    Type[] types;
    try {
      types = leaf.Assembly.GetTypes();
    } catch (ReflectionTypeLoadException ex) {
      types = [.. ex.Types.Where(t => t is not null).Select(t => t!)];
    }

    foreach (Type type in types) {
      IEnumerable<ExBlockDef> defs;
      try {
        defs = ExDefinitions.DefinitionsOf(type, probeDomain);
      } catch {
        // A provider this host cannot build cannot be the drawing of a furnace it can load either.
        continue;
      }

      foreach (ExBlockDef def in defs)
        if (
          def.ToJson()["entityClass"]?.ToString() is string cls
          && cls.EndsWith(suffix, StringComparison.Ordinal)
        )
          found.Add(def);
    }

    return found;
  }

  #endregion

  #region Planted

  private sealed class OwnFlagLeaf {
    private bool ShaftHoldsLayeredCharge => true;
  }

  private abstract class OpenBranch {
    protected virtual bool ShaftHoldsLayeredCharge => true;
  }

  private sealed class OpenLeaf : OpenBranch { }

  private abstract class SealedBranch : OpenBranch {
    protected sealed override bool ShaftHoldsLayeredCharge => false;
  }

  private sealed class SealedLeaf : SealedBranch { }

  private class ReadOnlyStateBase {
    public int State => 0;
  }

  private sealed class ReadOnlyStateLeaf : ReadOnlyStateBase { }

  private sealed class ShadowStateLeaf : ReadOnlyStateBase {
    public new int State => 1;
  }

  private class PrivateSetStateBase {
    public int State { get; private set; }
  }

  private sealed class PrivateSetStateLeaf : PrivateSetStateBase { }

  // Fails when LayeredChargeFlagFault passes a leaf declaring the flag itself or one inheriting it
  // unsealed, or names a leaf of a branch that seals it.
  [Fact]
  [PlantedDefect(typeof(FurnaceBranchGuards), nameof(LayeredChargeFlagFault))]
  public void A_leaf_owning_or_reopening_the_layered_charge_flag_is_named() {
    Assert.Null(LayeredChargeFlagFault(typeof(SealedLeaf)));
    Assert.Contains("declares", LayeredChargeFlagFault(typeof(OwnFlagLeaf)));
    Assert.Contains("does not seal", LayeredChargeFlagFault(typeof(OpenLeaf)));
  }

  // Fails when SettableStateFault passes a leaf shadowing State or one with a private setter, or
  // names a real leaf or a read-only inherited State.
  [Fact]
  [PlantedDefect(typeof(FurnaceBranchGuards), nameof(SettableStateFault))]
  public void A_leaf_with_its_own_or_a_settable_state_is_named() {
    Type core = typeof(BlockEntityFurnaceCore);
    Assert.Null(
      SettableStateFault(
        Premise.NotEmpty(Leaves(), "furnace block entity leaves")[0],
        core
      )
    );
    Type owner = typeof(ReadOnlyStateBase);
    Assert.Null(SettableStateFault(typeof(ReadOnlyStateLeaf), owner));
    Assert.Contains(
      "declares its own State",
      SettableStateFault(typeof(ShadowStateLeaf), owner)
    );
    Assert.Contains(
      "has a setter",
      SettableStateFault(
        typeof(PrivateSetStateLeaf),
        typeof(PrivateSetStateBase)
      )
    );
  }

  // Fails when FireboxCapacityFault passes a zero capacity or one past the cells' total, or
  // names one equal to it.
  [Fact]
  [PlantedDefect(typeof(FurnaceBranchGuards), nameof(FireboxCapacityFault))]
  public void A_firebox_capacity_it_cannot_fill_is_named() {
    Assert.Null(FireboxCapacityFault("f", 40, 2, 20));
    Assert.Contains("no capacity", FireboxCapacityFault("f", 0, 2, 20));
    Assert.Contains("never be full", FireboxCapacityFault("f", 41, 2, 20));
  }

  // Fails when DisruptionFloorFault passes a floor above the capacity or names one equal to it.
  [Fact]
  [PlantedDefect(typeof(FurnaceBranchGuards), nameof(DisruptionFloorFault))]
  public void A_disruption_floor_above_the_capacity_is_named() {
    Assert.Null(DisruptionFloorFault("f", 40, 40));
    Assert.NotNull(DisruptionFloorFault("f", 41, 40));
  }

  // Fails when ProcessTemperatureFault passes a hearth settling below its process or names one
  // settling at it.
  [Fact]
  [PlantedDefect(typeof(FurnaceBranchGuards), nameof(ProcessTemperatureFault))]
  public void A_hearth_settling_below_its_process_is_named() {
    Assert.Null(ProcessTemperatureFault("f", 1200f, 1200f, 4));
    Assert.NotNull(ProcessTemperatureFault("f", 1200f, 1199f, 4));
  }

  #endregion
}

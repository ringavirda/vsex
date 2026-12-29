using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the steel crucible's contract with vanilla's own crucible chassis.</summary>
public class SteelCrucibleTests {
  private static ExBlockDefShim Def =>
    new(BlockSteelCrucible.Definitions("iiex").Single().ToJson());

  /// <summary>A thin reader over the emitted blocktype JSON.</summary>
  private sealed record ExBlockDefShim(JToken Json) {
    public JToken? At(string path) => Json.SelectToken(path);

    public string? Str(string path) => (string?)At(path);
  }

  #region The vanilla chassis contract

  /// <summary>The variant group is named <c>type</c> with states raw/burned/smelted, which
  /// <c>BlockSmeltingContainer.DoSmelt</c> hard-codes.</summary>
  [Fact]
  public void The_variant_group_and_states_are_the_ones_vanilla_hard_codes() {
    Assert.Equal("type", Def.Str("variantgroups[0].code"));
    Assert.Equal(
      new[] { "raw", "burned", "smelted" },
      Def.At("variantgroups[0].states")!.Select(s => (string)s!).ToArray()
    );
  }

  /// <summary>The smelted variant's class derives from <see cref="BlockSmeltedContainer"/>, the type
  /// <c>DoSmelt</c> casts to without checking.</summary>
  [Fact]
  public void The_smelted_class_is_ours_and_satisfies_vanillas_unchecked_cast() {
    Assert.True(
      typeof(BlockSmeltedContainer).IsAssignableFrom(
        typeof(BlockSteelCruciblePour)
      ),
      "DoSmelt casts the smelted block to BlockSmeltedContainer without checking"
    );
    Assert.Contains(
      nameof(BlockSteelCruciblePour),
      Def.Str("classByType.*-smelted")
    );
  }

  /// <summary>The burned variant names vanilla's smelting container by its bare registered key.</summary>
  [Fact]
  public void The_burned_class_is_vanillas_bare_registered_name() {
    Assert.Equal("BlockSmeltingContainer", Def.Str("classByType.*-burned"));
    Assert.Equal("SmeltedContainer", Def.Str("entityClassByType.*-smelted"));
  }

  /// <summary>The smelted pot declares the block it empties into on pour, by a code without a
  /// domain, which vanilla resolves against the block's own domain.</summary>
  [Fact]
  public void The_smelted_pot_names_the_pot_it_empties_into() {
    Assert.Equal(
      BlockSteelCrucible.BurnedCode,
      Def.Str("attributes.emptiedBlockCodeByType.*-smelted")
    );
  }

  /// <summary>The raw pot fires in a pit kiln into the burned one: loaded as the game loads it, the
  /// raw variant's combustible properties fire and smelt into the burned pot, and the burned pot
  /// carries none.</summary>
  // Fails when the raw pot's firing sits under a key the game does not resolve per variant, applies
  // to another variant, or names a stack other than the burned pot.
  [Fact]
  public void The_raw_pot_fires_into_the_burned_one() {
    var world = new TestWorld();
    world.RegisterClasses(typeof(IronIndustryExpandedModSystem).Assembly);
    world.RegisterClass(
      nameof(BlockSmeltingContainer),
      typeof(BlockSmeltingContainer)
    );
    world.RegisterClass(
      "SmeltedContainer",
      typeof(BlockEntitySmeltedContainer)
    );
    world.RegisterClass("Unplaceable", typeof(BlockBehaviorUnplaceable));
    world.RegisterClass(
      "RightClickPickup",
      typeof(BlockBehaviorRightClickPickup)
    );
    // GroundStorable is a collectible behaviour, which RegisterClass does not take.
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    ExBlockDef def = BlockSteelCrucible.Definitions("iiex").Single();
    Block[] pots =
    [
      .. DefinitionCodes.Expand(def).Select(v => world.DefineBlock(def, v)),
    ];
    Block Pot(string type) => pots.Single(b => b.Variant["type"] == type);

    CombustibleProperties firing = Pot("raw").CombustibleProps;
    Assert.Equal(EnumSmeltType.Fire, firing.SmeltingType);
    Assert.True(firing.SmeltedStack.Resolve(world.World, "steel crucible"));
    Assert.Same(Pot("burned"), firing.SmeltedStack.ResolvedItemstack.Block);
    Assert.Null(Pot("burned").CombustibleProps);
  }

  /// <summary>The burned pot carries no combustible properties; the smelted pot melts at 2400.
  /// The game resolves a wildcard map only under a key ending in <c>ByType</c>, and reads a plain
  /// <c>combustibleProps</c> as every variant's.</summary>
  [Fact]
  public void The_burned_pot_is_not_itself_smeltable() {
    Assert.Null(Def.At("combustibleProps"));
    Assert.Null(Def.At("combustiblePropsByType.*-burned"));
    Assert.Equal(
      2400,
      (int)Def.At("combustiblePropsByType.*-smelted.meltingPoint")!
    );
  }

  /// <summary>A pot never stacks; the firing count lives on the itemstack.</summary>
  [Fact]
  public void A_pot_never_stacks() {
    Assert.Equal(1, (int)Def.At("maxstacksize")!);
  }

  #endregion

  #region The clay gate

  /// <summary>The pot is exempt from the clay heat ceiling by type, not by temperature.</summary>
  [Fact]
  public void The_pot_is_not_judged_by_the_clay_heat_ceiling() {
    Block pot = TestBlocks.Configure(
      new BlockSteelCrucible(),
      "iiex:steelcrucible-burned",
      910
    );

    Assert.False(MoldFits.IsSmall(pot));
    Assert.False(ClayHeatGate.WouldShatter(pot, 1600f));
    // Also well past the ceiling.
    Assert.False(ClayHeatGate.WouldShatter(pot, 5000f));
  }

  #endregion

  #region The three heats

  /// <summary>A new pot has spent nothing.</summary>
  [Fact]
  public void A_fresh_pot_has_no_firings_on_it() {
    Assert.Equal(0, CrucibleFiring.Of(null));
    Assert.False(CrucibleFiring.IsSpent(0));
  }

  /// <summary>A pot is spent at the configured number of firings, <see cref="IiexValues.CruciblePotFirings"/>.</summary>
  [Fact]
  public void A_pot_is_spent_at_the_configured_number_of_firings() {
    int life = IiexValues.CruciblePotFirings;

    Assert.False(CrucibleFiring.IsSpent(life - 1));
    Assert.True(CrucibleFiring.IsSpent(life));
    // Past it too: a pot that somehow got an extra heat is still finished, not wrapped around.
    Assert.True(CrucibleFiring.IsSpent(life + 1));
  }

  /// <summary>The firing count is stamped on the stack and survives a clone.</summary>
  [Fact]
  public void The_count_rides_the_stack_it_is_stamped_on() {
    var world = new TestWorld();
    Block pot = TestBlocks.Configure(
      new BlockSteelCrucible(),
      "iiex:steelcrucible-burned",
      910
    );
    var stack = new ItemStack(pot);

    CrucibleFiring.Set(stack, 2);

    Assert.Equal(2, CrucibleFiring.Of(stack));
    Assert.Equal(2, CrucibleFiring.Of(stack.Clone()));
    // A separate pot is a separate age; nothing is stored on the block.
    Assert.Equal(0, CrucibleFiring.Of(new ItemStack(pot)));
    Assert.NotNull(world);
  }

  /// <summary>A negative count clamps to zero.</summary>
  [Fact]
  public void A_count_never_goes_below_zero() {
    Block pot = TestBlocks.Configure(
      new BlockSteelCrucible(),
      "iiex:steelcrucible-burned",
      910
    );
    var stack = new ItemStack(pot);

    CrucibleFiring.Set(stack, -4);

    Assert.Equal(0, CrucibleFiring.Of(stack));
  }

  #endregion
}

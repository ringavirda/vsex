using System;
using System.Linq;
using System.Reflection;
using ExpandedLib.Migrations;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using HarmonyLib;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>What exlib reads of every loaded assembly, beside a mod whose code names an assembly that is not
/// there.</summary>
[Collection(ExHarmonyCollection.Name)]
public class OddModStartTests : IDisposable {
  private const string Id = "exlibtest.oddmod";

  private const string Bodies = """
    public class Sys : ModSystem { }
    public class BlockPlacedOdd : Block {
      public override void OnBlockPlaced(IWorldAccessor w, BlockPos p, ItemStack s = null) { if (w == null) Extra.Placed(); }
    }
    public class BlockRemovedOdd : Block {
      public override void OnBlockRemoved(IWorldAccessor w, BlockPos p) { if (w == null) Extra.Placed(); }
    }
    """;

  private readonly Harmony _harmony = new(Id);
  private readonly RecordingLogger _log = new();

  public void Dispose() => _harmony.UnpatchAll(Id);

  private static IModLoader Loader(params Mod[] mods) {
    var loader = Substitute.For<IModLoader>();
    loader.Mods.Returns(mods);
    return loader;
  }

  private static Mod ModOf(Assembly assembly, string id) {
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Info),
      new ModInfo { ModID = id }
    );
    ReflectionHelpers.SetProperty(
      mod,
      nameof(Mod.Systems),
      new[] { (ModSystem)Activator.CreateInstance(assembly.GetType("Sys")!)! }
    );
    return mod;
  }

  private static int Patches() =>
    Harmony
      .GetPatchInfo(typeof(Placed).GetMethod(nameof(Block.OnBlockPlaced))!)
      ?.Postfixes.Count
    ?? 0;

  // Fails when a method that cannot be patched ends the pass, or its warning does not name the method, the mod and
  // the loss.
  [Fact]
  public void An_override_that_cannot_be_patched_is_named_and_the_rest_are_patched() {
    _log.Expect(EnumLogType.Warning, "OptionalLib");
    OddMod.Run(
      Bodies,
      odd => {
        Mod mod = ModOf(odd, "oddmod");

        FreeCellReachPatch.Overrides.Apply(_harmony, _log, Loader(mod));

        Assert.Equal(1, Patches());
        // The substitutes outlive the test and would hold the assembly by its mod system.
        ReflectionHelpers.SetProperty(
          mod,
          nameof(Mod.Systems),
          Array.Empty<ModSystem>()
        );
        _harmony.UnpatchAll(Id);
      }
    );

    string[] warnings = [.. _log.Warnings.Order()];
    Assert.Equal(2, warnings.Length);
    Assert.StartsWith(
      "BlockPlacedOdd.OnBlockPlaced of mod oddmod could not be patched: Could not load file or assembly 'OptionalLib",
      warnings[0]
    );
    Assert.Contains("the part outside the cell may not answer", warnings[0]);
    Assert.StartsWith(
      "BlockRemovedOdd.OnBlockRemoved of mod oddmod",
      warnings[1]
    );
    Assert.EndsWith("Nothing is lost in play.", warnings[1]);
  }

  // Fails when a method of an assembly no loaded mod's system is in goes without a name for its owner.
  [Fact]
  public void An_override_of_no_known_mod_is_named_by_its_assembly() {
    _log.Expect(EnumLogType.Warning, "of OddMod.dll could not be patched");
    OddMod.Run(
      Bodies,
      _ => {
        FreeCellReachPatch.Overrides.Apply(_harmony, _log, Loader());
        _harmony.UnpatchAll(Id);
      }
    );

    Assert.Equal(2, _log.Warnings.Count());
  }

  // Fails when a second side's start patches a method again.
  [Fact]
  public void Applying_twice_patches_once() {
    FreeCellReachPatch.Overrides.Apply(_harmony, _log, Loader());
    FreeCellReachPatch.Overrides.Apply(_harmony, _log, Loader());

    Assert.Equal(1, Patches());
  }

  private sealed class Placed : Block {
    public override void OnBlockPlaced(
      IWorldAccessor world,
      Vintagestory.API.MathTools.BlockPos blockPos,
      ItemStack byItemStack = null!
    ) { }
  }

  // Fails when an overload is taken for an override, or the parameters of one are read.
  [Fact]
  public void An_overload_is_not_patched() {
    OddMod.Run(
      """
      public class BlockOverloads : Block {
        public void OnBlockPlaced<T>(IWorldAccessor w, BlockPos p, T extra) { }
        public void OnBlockRemoved(IWorldAccessor w, BlockPos p, Extra extra) { }
      }
      """,
      odd =>
        Assert.DoesNotContain(
          FreeCellReachPatch.Overrides.Declared(),
          m => m.DeclaringType!.Assembly == odd
        )
    );
  }

  // Fails when a type that does not load hides the other classes of its assembly or ends the scan.
  [Fact]
  public void A_type_that_does_not_load_leaves_the_others_found() {
    OddMod.Run(
      "public class BlockBased : ExtraBlock { }" + Bodies,
      odd =>
        Assert.Equal(
          2,
          FreeCellReachPatch
            .Overrides.Declared()
            .Count(m => m.DeclaringType!.Assembly == odd)
        )
    );
  }

  // Fails when exlib's Start does not patch the overrides, or a method that cannot be patched ends it.
  [Fact]
  public void Exlib_starts_beside_such_a_mod() {
    OddMod.Run(
      Bodies,
      _ => {
        using var world = new TestWorld();
        var exlib = new ExpandedLibModSystem();
        Mod mod = world.Mods.GetMod("exlib")!;
        ReflectionHelpers.SetProperty(exlib, nameof(ModSystem.Mod), mod);
        ReflectionHelpers.SetProperty(mod, nameof(Mod.Logger), _log);
        _log.Expect(EnumLogType.Warning, "could not be patched");
        try {
          exlib.Start(world.Api);

          Assert.Equal(1, Patches());
        } finally {
          exlib.Dispose();
        }
      }
    );
  }

  // Fails when an attribute of an absent assembly on a block entity ends the healer's scan.
  [Fact]
  public void The_healer_reads_past_an_attribute_that_does_not_load() {
    OddMod.Run(
      "[Extra] public class BEOdd : BlockEntity { }",
      odd => {
        var found =
          BlockEntityHealModSystem.CollectRegisteredBlockEntityTypes();

        Assert.Contains(typeof(BlockEntityStructureFiller), found);
        Assert.DoesNotContain(odd.GetType("BEOdd"), found);
      }
    );
  }

  // Fails when the attributes of an assembly that does not know exlib are read for a module.
  [Fact]
  public void The_modules_are_found_beside_an_assembly_attribute_that_does_not_load() {
    OddMod.Run(
      "[assembly: Extra] public class Nothing { }",
      _ => {
        using var world = new TestWorld();
        Assert.True(ExModules.IsLoaded(world.Api, "exlibtests"));
      }
    );
  }

  // Fails when the parameters of an overload of GetSelectionBoxes are read, or an overload counts as an override.
  [Fact]
  public void A_block_with_an_overload_of_its_boxes_gives_none_past_its_cell() {
    OddMod.Run(
      "public class BlockBoxes : Block { public Cuboidf[] GetSelectionBoxes(IBlockAccessor a, BlockPos p, Extra e) => null; }",
      odd =>
        Assert.False(
          CellSplitBlocks.Gives(
            TestBlocks.Configure(
              (Block)Activator.CreateInstance(odd.GetType("BlockBoxes")!)!,
              "test:oddboxes",
              91
            )
          )
        )
    );
  }
}

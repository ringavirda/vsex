using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The crucible's pour on a structure filler beside a mod that replaces the game's one lookup of the aimed
/// block entity and throws when it does not find it.</summary>
[Collection(ExHarmonyCollection.Name)]
public sealed class CrucibleLookupPatchOrderTests : IDisposable {
  private const string Ours = "exlibtest.cruciblefiller";
  private const string Theirs = "exlibtest.cruciblelookup";

  private static readonly BlockPos Principal = new(3, 4, 5);
  private static readonly List<BlockPos> Asked = [];

  private readonly TestWorld _world = new();
  private readonly Sink _sink = new();

  public CrucibleLookupPatchOrderTests() {
    Asked.Clear();
    _world.RegisterItem("game:ingot-iron", 1500f);
    _world.Place(
      Principal,
      TestBlocks.Configure(new Block(), "exlibtest:sink", 40),
      _sink
    );
    _world.Attach(_sink);
    var filler = new BlockEntityStructureFiller {
      Principal = Principal.Copy(),
    };
    _world.Place(
      Principal.EastCopy(),
      TestBlocks.Configure(
        new BlockStructureFiller(),
        "exlib:structurefiller",
        41
      ),
      filler
    );
    _world.Attach(filler);
  }

  public void Dispose() {
    new Harmony(Ours).UnpatchAll(Ours);
    new Harmony(Theirs).UnpatchAll(Theirs);
  }

  // Fails when our patch takes the lookup away (the other mod's throws when it is patched second) or looks for the
  // lookup itself (the filler takes no pour when it is patched first).
  [Theory]
  [InlineData(true, 0)]
  [InlineData(true, 1)]
  [InlineData(false, 0)]
  [InlineData(false, 1)]
  public void Both_patches_work_in_either_order(bool oursFirst, int east) {
    Type ours = typeof(CrucibleFillerPourPatch);
    Type theirs = typeof(LookupPatch);
    foreach (Type patch in oursFirst ? [ours, theirs] : new[] { theirs, ours })
      new Harmony(patch == ours ? Ours : Theirs)
        .CreateClassProcessor(patch)
        .Patch();
    IPlayer player = _world.Player("smith").Player;
    ItemStack crucible = Crucible();
    BlockPos aimed = Principal.AddCopy(east, 0, 0);

    bool goes = crucible.Collectible.OnHeldInteractStep(
      1f,
      new DummySlot(crucible),
      player.Entity,
      new BlockSelection {
        Position = aimed,
        Face = BlockFacing.UP,
        HitPosition = new Vec3d(0.5, 1, 0.5),
      },
      null
    );

    Assert.True(goes);
    Assert.Equal(2, _sink.Units);
    Assert.Equal([aimed], Asked);
  }

  private ItemStack Crucible() {
    var crucible = TestBlocks.Configure(
      new BlockSmeltedContainer(),
      "game:crucible-blue-smelted",
      42
    );
    var stack = new ItemStack(crucible);
    crucible.SetContents(
      stack,
      MoltenMetal.CreateStack(_world.World, "game:ingot-iron", 1700f)!,
      100
    );
    crucible.SetTemperature(_world.World, stack, 1700f);
    return stack;
  }

  private sealed class Sink : BlockEntity, ILiquidMetalSink {
    public int Units { get; private set; }

    public bool CanReceiveAny => true;

    public bool CanReceive(ItemStack metal) => true;

    public void BeginFill(Vec3d hitPosition) { }

    public void ReceiveLiquidMetal(
      ItemStack metal,
      ref int amount,
      float temperature
    ) {
      Units += amount;
      amount = 0;
    }

    public void OnPourOver() { }
  }

  // Applied by class, never with the assembly's other patches: it carries a category.
  [HarmonyPatch]
  [HarmonyPatchCategory(Theirs)]
  private static class LookupPatch {
    private static IEnumerable<MethodBase> TargetMethods() =>
      [
        AccessTools.Method(
          typeof(BlockSmeltedContainer),
          nameof(BlockSmeltedContainer.OnHeldInteractStart)
        ),
        AccessTools.Method(
          typeof(BlockSmeltedContainer),
          nameof(BlockSmeltedContainer.OnHeldInteractStep)
        ),
        AccessTools.Method(
          typeof(BlockSmeltedContainer),
          nameof(BlockSmeltedContainer.OnHeldInteractStop)
        ),
      ];

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Transpiler(
      IEnumerable<CodeInstruction> instructions
    ) {
      MethodInfo lookup = typeof(IBlockAccessor)
        .GetMethods()
        .Single(m =>
          m.Name == nameof(IBlockAccessor.GetBlockEntity)
          && !m.IsGenericMethodDefinition
        );
      List<CodeInstruction> code = [.. instructions];
      CodeInstruction only = code.Single(c => c.Calls(lookup));
      only.opcode = OpCodes.Call;
      only.operand = AccessTools.Method(typeof(LookupPatch), nameof(Resolve));
      return code;
    }

    private static BlockEntity? Resolve(IBlockAccessor blocks, BlockPos pos) {
      Asked.Add(pos);
      return blocks.GetBlockEntity(pos);
    }
  }
}

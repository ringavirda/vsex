using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex and exlib collectible composes its handbook page the way the game does, over the stack
/// list the handbook walks, without an exception.</summary>
[Collection(IiexWorldCollection.Name)]
public class HandbookComposeGuards(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private static CollectibleBehaviorHandbookTextAndExtraInfo BehaviorOf(
    CollectibleObject collectible,
    ICoreClientAPI capi
  ) {
    var existing = collectible
      .CollectibleBehaviors?.OfType<CollectibleBehaviorHandbookTextAndExtraInfo>()
      .FirstOrDefault();
    if (existing != null)
      return existing;
    var made = new CollectibleBehaviorHandbookTextAndExtraInfo(collectible);
    // OnLoaded registers a tag through the registry, which the harness fakes with a proxy that cannot take it.
    Set(made, "Api", capi);
    Set(
      made,
      "dummySmeltingInv",
      new InventorySmelting("smelting-handbook", capi)
    );
    return made;
  }

  // A game block whose drops the harness world cannot answer is left out of the list; one of ours is kept.
  private static System.Func<ItemStack, bool> DropsComposeOrIsOurs(
    ICoreClientAPI capi
  ) =>
    stack => {
      if (stack.Collectible.Code.Domain is "iiex" or "exlib")
        return true;
      try {
        stack.Block?.GetDropsForHandbook(stack, capi.World.Player);
        return true;
      } catch (Exception) {
        return false;
      }
    };

  private static void Set(object target, string field, object value) =>
    typeof(CollectibleBehaviorHandbookTextAndExtraInfo)
      .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!
      .SetValue(target, value);

  private static ItemStack[] HandbookStacks(ICoreClientAPI capi) {
    var stacks = new List<ItemStack>();
    foreach (CollectibleObject c in capi.World.Collectibles) {
      if (c.Code == null)
        continue;
      try {
        List<ItemStack>? own = c.GetHandBookStacks(capi);
        if (own != null)
          stacks.AddRange(own);
      } catch (NullReferenceException) {
        c.CreativeInventoryStacks = null;
      }
    }
    return [.. stacks.Where(DropsComposeOrIsOurs(capi))];
  }

  // Fails when a handbook page of an iiex or exlib collectible throws while it is composed, which opens as a crash.
  [Fact]
  public void Every_page_composes_over_the_whole_stack_list() {
    var capi = _world.ClientApi;
    _world.LoadRecipes();
    var profiler = new FrameProfilerUtil(_ => { });
    capi.World.FrameProfiler.Returns(profiler);
    var player = Substitute.For<IClientPlayer>();
    player.Entity.Returns(new EntityPlayer());
    capi.World.Player.Returns(player);
    capi.World.EntityTypes.Returns([]);
    capi.ModLoader.Returns(_world.Mods);
    capi.World.FastSearchRecipesByIngredient.Returns(
      _world.World.FastSearchRecipesByIngredient
    );
    _world.World.FrameProfiler.Returns(profiler);
    ItemStack[] all = HandbookStacks(capi);
    capi.ObjectCache["handbookallstacks"] = all;
    capi.ObjectCache["handbookpierecipes"] = BlockPie
      .GetHandbookRecipes(capi, all)
      .ToArray();
    var failures = new List<string>();
    var core = new SurvivalCoreSystem {
      metalsByCode = new() {
        ["iron"] = new() { Code = new AssetLocation("iron"), Tier = 3 },
      },
    };
    // The game's mod loader resolves the survival core system the anvils read their tier from.
    _world.Mods.Register(core);
    // The game's loader resolves every smelted, crushed and ground stack once all items and blocks are registered.
    foreach (
      CollectibleObject c in capi.World.Collectibles.Where(c => c.Code != null)
    ) {
      foreach (
        (JsonItemStack? stack, string what) in new[]
        {
          (c.CombustibleProps?.SmeltedStack, "smelted"),
          (c.CrushingProps?.CrushedStack, "crushed"),
          (c.GrindingProps?.GroundStack, "ground"),
        }
      ) {
        if (stack is not { ResolvedItemstack: null })
          continue;
        bool loaded =
          stack.Type == EnumItemClass.Block
            ? _world.World.GetBlock(stack.Code) is { Id: not 0 }
            : _world.World.GetItem(stack.Code) != null;
        if (loaded)
          stack.Resolve(_world.World, $"{what} stack of {c.Code}");
        else
          failures.Add($"{c.Code}: {what} stack {stack.Code} missing");
      }
    }
    foreach (
      CollectibleObject c in capi.World.Collectibles.Where(c =>
        c.Code?.Domain is "iiex" or "exlib"
      )
    ) {
      try {
        c.OnLoaded(_world.Api);
      } catch (Exception e) {
        failures.Add($"{c.Code}: OnLoaded {e.GetType().Name} {e.Message}");
      }
    }
    using var rig = new WindowRig(1f, 800, 600);

    ICoreClientAPI reads = FixedReads.Over(capi);
    foreach (
      CollectibleObject c in capi.World.Collectibles.Where(c =>
        c.Code?.Domain is "iiex" or "exlib"
      )
    ) {
      try {
        BehaviorOf(c, reads)
          .GetHandbookInfo(
            new DummySlot(new ItemStack(c)),
            reads,
            all,
            _ => true
          );
      } catch (Exception e) {
        Exception inner = e;
        while (inner.InnerException != null)
          inner = inner.InnerException;
        string frames = string.Join(
          " < ",
          (inner.StackTrace ?? "no frame")
            .Split('\n')
            .Take(3)
            .Select(f => f.Trim().Replace("at ", "", StringComparison.Ordinal))
            .Select(f => f.Split(" in ")[0])
        );
        failures.Add(
          $"{c.Code}: {inner.GetType().Name} {inner.Message} at {frames}"
        );
      }
    }

    Assert.True(failures.Count == 0, string.Join("\n", failures));
  }
}

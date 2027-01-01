using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Testing;

/// <summary>A right click with a plumb and square or a padlock in hand reaches the item on every cell of a finished
/// machine, in the order the game asks the block and the held item.</summary>
public static class ProtectionLaw {
  internal const string Name = "protection";

  /// <summary>Stands each block of <paramref name="domain"/> in one facing with its last construction stage done and
  /// clicks its principal and every filler with each of the two items, with no key, with shift and with ctrl.</summary>
  /// <param name="world">A world holding every variant of the blocks judged; a
  /// <see cref="ModSystemBlockReinforcement"/> is started in one without it.</param>
  /// <param name="domain">The domain whose blocks are judged.</param>
  /// <returns>The law's blocktypes, clicks and findings. A finding is a cell whose click never came to the item, keyed by
  /// the variant's code.</returns>
  public static BlockLaws.Law Run(TestWorld world, string domain) {
    var findings = new List<string>();
    var judged = new List<string>();
    var sites = new BlockLaws.Sites();
    int blocks = 0,
      cases = 0;
    if (world.Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>() == null) {
      var reinforcement = new ModSystemBlockReinforcement();
      world.Mods.Register(reinforcement);
      reinforcement.Start(world.Api);
    }
    Block solid = BlockLaws.Solid(world);
    TestPlayer player = InteractionLaw.User(world);
    var plumb = new Plumb { Code = new AssetLocation("test:plumbandsquare") };
    var padlock = new Padlock { Code = new AssetLocation("test:padlock") };
    foreach (
      IGrouping<string, Block> type in BlockLaws.Blocktypes(world, domain)
    ) {
      bool stood = false;
      foreach (
        Block block in MultiblockLaw.FirstFacing(
          type.Where(b =>
            b is not Structures.BlockStructureFiller
            && !InteractionLaw.Unplaceable(b)
          )
        )
      ) {
        if (
          InteractionLaw.StandUp(world, block, sites.Next(), solid, null, null)
          is not { } step
        )
          continue;
        stood = true;
        RefusedBreakLaw.Finish(step);
        BlockPos[] cells = [step.At, .. BlockLaws.FillersOf(world, step.At)];
        judged.Add($"{block.Code} in {cells.Length} cells");
        foreach (BlockPos cell in cells)
          foreach (Item item in new Item[] { plumb, padlock })
            foreach (string key in new[] { "no key", "shift", "ctrl" }) {
              cases++;
              int before = plumb.Used + padlock.Used;
              InteractionLaw.Hand(player).Itemstack = new ItemStack(item);
              string end = "was taken by the block";
              try {
                player.Click(
                  InteractionLaw.Selection(cell),
                  key == "shift",
                  key == "ctrl",
                  false,
                  0f,
                  null
                );
              } catch (Exception e) {
                end = $"threw {e.GetType().Name}: {e.Message.Split('\n')[0]}";
              }
              if (plumb.Used + padlock.Used == before)
                findings.Add(
                  $"{block.Code} at {cell.SubCopy(step.At)} clicked with {item.Code.Path} and {key} {end}"
                );
            }
        InteractionLaw.Hand(player).Itemstack = null;
        world.Free(step.At, InteractionLaw.SiteReach);
      }
      if (stood)
        blocks++;
    }
    return new BlockLaws.Law(Name, blocks, cases, findings) {
      Structures = judged,
    };
  }

  private sealed class Plumb : ItemPlumbAndSquare {
    public int Used { get; private set; }

    public override void OnHeldInteractStart(
      ItemSlot slot,
      EntityAgent byEntity,
      BlockSelection blockSel,
      EntitySelection entitySel,
      bool firstEvent,
      ref EnumHandHandling handling
    ) {
      Used++;
      handling = EnumHandHandling.PreventDefault;
    }
  }

  private sealed class Padlock : ItemPadlock {
    public int Used { get; private set; }

    public override void OnHeldInteractStart(
      ItemSlot slot,
      EntityAgent byEntity,
      BlockSelection blockSel,
      EntitySelection entitySel,
      bool firstEvent,
      ref EnumHandHandling handling
    ) {
      Used++;
      handling = EnumHandHandling.PreventDefault;
    }
  }
}

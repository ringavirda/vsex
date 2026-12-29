using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Testing;

/// <summary>A flame held to a fire reaches the held item: on every cell box where a built block that answers
/// <see cref="IIgnitable"/> has something to say to a flame, a lit torch and a firestarter, plain and sneak, are
/// asked; a help line there that lists a flame names sneak.</summary>
internal static class FlameLaw {
  internal const string Name = "flame";

  private const int TorchId = 64990;

  private const int FirestarterId = 64991;

  private sealed class ProbeTorch : BlockTorch {
    internal bool Asked;

    public override void OnHeldInteractStart(
      ItemSlot slot,
      EntityAgent byEntity,
      BlockSelection blockSel,
      EntitySelection entitySel,
      bool firstEvent,
      ref EnumHandHandling handling
    ) {
      Asked = true;
      base.OnHeldInteractStart(
        slot,
        byEntity,
        blockSel,
        entitySel,
        firstEvent,
        ref handling
      );
    }
  }

  private sealed class ProbeFirestarter : ItemFirestarter {
    internal bool Asked;

    public override void OnHeldInteractStart(
      ItemSlot slot,
      EntityAgent byEntity,
      BlockSelection blockSel,
      EntitySelection entitySel,
      bool firstEvent,
      ref EnumHandHandling handling
    ) {
      Asked = true;
      base.OnHeldInteractStart(
        slot,
        byEntity,
        blockSel,
        entitySel,
        firstEvent,
        ref handling
      );
    }
  }

  /// <summary>Judges every blocktype of <paramref name="domain"/> whose block answers
  /// <see cref="IIgnitable"/>, stood with every construction stage built.</summary>
  /// <param name="world">A world holding every variant of the blocks judged, their items and exlib's structure
  /// filler; a probe torch and firestarter are registered in it.</param>
  /// <param name="domain">The domain whose blocks are judged.</param>
  /// <returns>The blocktypes judged, the clicks made and the findings.</returns>
  internal static BlockLaws.Law Run(TestWorld world, string domain) {
    ProbeTorch torch = Torch(world);
    ProbeFirestarter firestarter = Firestarter(world);
    var findings = new List<string>();
    var sites = new BlockLaws.Sites();
    TestPlayer player = InteractionLaw.User(world);
    Block solid = BlockLaws.Solid(world);
    int blocks = 0,
      cases = 0;
    foreach (
      IGrouping<string, Block> type in BlockLaws.Blocktypes(world, domain)
    ) {
      Block[] fires =
      [
        .. MultiblockLaw.FirstFacing(
          type.Where(b => b is IIgnitable && !InteractionLaw.Unplaceable(b))
        ),
      ];
      if (fires.Length == 0)
        continue;
      blocks++;
      foreach (Block block in fires) {
        (List<BuiltStructure.BoxAt> spots, Vec3i[] offsets) = Spots(
          world,
          player,
          solid,
          block,
          sites,
          torch,
          findings
        );
        for (int i = 0; i < spots.Count; i++)
          foreach (bool lit in new[] { true, false })
            foreach (bool sneak in new[] { false, true }) {
              BlockPos site = sites.Next();
              if (BuiltStructure.Stand(world, block, site, solid) == null)
                continue;
              try {
                var box = spots[i] with {
                  Cell = site.AddCopy(offsets[i].X, offsets[i].Y, offsets[i].Z),
                };
                BlockSelection aim = BuiltStructure.Aim(box, BlockFacing.UP);
                torch.Asked = firestarter.Asked = false;
                player.Hold(
                  lit ? new ItemStack(torch) : new ItemStack(firestarter)
                );
                player.Click(aim, sneak, false, false, 0.2f, null);
                cases++;
                string how =
                  $"{(sneak ? "sneak" : "plain")} click with a {(lit ? "torch" : "firestarter")} on "
                  + box.Name(site);
                if (!(lit ? torch.Asked : firestarter.Asked))
                  findings.Add(
                    $"{block.Code} takes a {how} instead of the flame"
                  );
              } finally {
                world.Free(site, InteractionLaw.SiteReach);
                player.Hold(null);
              }
            }
      }
    }
    return new BlockLaws.Law(Name, blocks, cases, findings);
  }

  // The boxes whose cell answers a flame aimed at them, with each cell's offset from the principal.
  private static (List<BuiltStructure.BoxAt>, Vec3i[]) Spots(
    TestWorld world,
    TestPlayer player,
    Block solid,
    Block block,
    BlockLaws.Sites sites,
    ProbeTorch torch,
    List<string> findings
  ) {
    var spots = new List<BuiltStructure.BoxAt>();
    var offsets = new List<Vec3i>();
    BlockLaws.EntityCase? survey = BuiltStructure.Stand(
      world,
      block,
      sites.Next(),
      solid
    );
    if (survey == null)
      return (spots, []);
    BlockPos principal = survey.At.Copy();
    try {
      foreach (BuiltStructure.BoxAt box in BuiltStructure.Boxes(world, survey)) {
        BlockSelection aim = BuiltStructure.Aim(box, BlockFacing.UP);
        player.Hold(new ItemStack(torch));
        player.LookAt(aim);
        foreach (
          WorldInteraction line in survey.Help(box.Cell, aim, player.Player)
        )
          if (
            (line.Itemstacks ?? []).Any(s => IsFlame(s.Collectible))
            && line.HotKeyCode != "shift"
          ) {
            string named =
              $"{block.Code} help line \"{line.ActionLangCode}\" offers a flame without sneak";
            if (!findings.Contains(named))
              findings.Add(named);
          }
        IIgnitable? fire = world
          .GetBlock(box.Cell)
          .GetInterface<IIgnitable>(world.World, box.Cell);
        if (
          (
            fire?.OnTryIgniteBlock(player.Entity, box.Cell, 0f)
            ?? EnumIgniteState.NotIgnitable
          ) == EnumIgniteState.NotIgnitable
        )
          continue;
        spots.Add(box);
        offsets.Add(
          new Vec3i(
            box.Cell.X - principal.X,
            box.Cell.Y - principal.Y,
            box.Cell.Z - principal.Z
          )
        );
      }
    } finally {
      world.Free(principal, InteractionLaw.SiteReach);
      player.Hold(null);
    }
    return (spots, [.. offsets]);
  }

  /// <summary>Whether <paramref name="item"/> lights a fire by being held: a firestarter, or a block
  /// that ignites.</summary>
  internal static bool IsFlame(CollectibleObject? item) =>
    item is ItemFirestarter
    || (item as Block)?.HasBehavior<BlockBehaviorCanIgnite>() == true;

  private static ProbeTorch Torch(TestWorld world) {
    var torch = TestBlocks.Configure(
      new ProbeTorch(),
      "game:torch-probe-lit-up",
      TorchId,
      ("state", "lit")
    );
    var canIgnite = new BlockBehaviorCanIgnite(torch);
    torch.BlockBehaviors = [canIgnite];
    torch.CollectibleBehaviors = [canIgnite];
    world.Register(torch);
    torch.OnLoaded(world.Api);
    return torch;
  }

  private static ProbeFirestarter Firestarter(TestWorld world) {
    var firestarter = new ProbeFirestarter {
      Code = new AssetLocation("game:firestarter-probe"),
      ItemId = FirestarterId,
      Durability = 10,
      Attributes = JsonObject.FromJson("{\"igniteAnimation\":\"startfire\"}"),
    };
    world.Register(firestarter);
    firestarter.OnLoadedNative(world.Api);
    firestarter.OnLoaded(world.Api);
    return firestarter;
  }
}

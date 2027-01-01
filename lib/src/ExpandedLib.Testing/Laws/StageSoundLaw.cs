using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent.Mechanics;

namespace ExpandedLib.Testing;

/// <summary>Every paid construction stage plays a sound: each stage after stage 0 of a block whose entity carries
/// <see cref="ExRightClickConstructable"/>, and each stage of each of its refits, paid by a survival player's click on the block, plays at least one
/// sound through the world's <c>PlaySoundAt</c> during that click.</summary>
/// <remarks>The click goes through the block's own <see cref="Block.OnBlockInteractStart"/>, as the game's does,
/// aimed at the top face of the principal cell, with the stage's materials on the hotbar and its tools in hand. A
/// stage that click leaves unpaid is clicked again holding each stack the block's help names there, in order,
/// then each of the stage's materials, until one pays it. A stage no such click pays is a finding, and the
/// later stages of the same build or refit are not judged. A refit is paid on a finished block of its own.</remarks>
public static class StageSoundLaw {
  internal const string Name = "stage sound";

  /// <summary>Pays each stage of each variant of <paramref name="domain"/>'s blocks that carry construction
  /// stages, placed on a solid stand-in, and judges each as <see cref="StageSoundLaw"/> says.</summary>
  /// <remarks>Registers and starts a <see cref="MechanicalPowerMod"/> when the world holds none. Clears the
  /// received calls of <see cref="TestWorld.World"/> before each click. A blocktype counts when one of its
  /// variants has a stage past stage 0 or a refit. A placement or payment of a block that declares the behaviour that throws
  /// or logs a warning or an error is a finding.</remarks>
  /// <param name="world">A world holding every variant of the blocks judged and the items their stages and
  /// help name. The sounds a paid stage resolves come from the world's collectibles and from
  /// <c>CraftSequenceRegistry.Shared</c>, so a world loaded as the game (<see cref="TestWorld.LoadAsGame"/>)
  /// hears what a server plays; a world of bare stand-ins hears only what the blocks play
  /// themselves.</param>
  /// <param name="domain">The domain whose blocks are paid.</param>
  /// <returns>The law's blocktypes, stages paid and findings, each keyed by the variant's code.</returns>
  public static BlockLaws.Law Run(TestWorld world, string domain) {
    if (world.Mods.GetModSystem<MechanicalPowerMod>() == null) {
      var power = new MechanicalPowerMod();
      world.Mods.Register(power);
      power.Start(world.Api);
    }
    Block solid = BlockLaws.Solid(world);
    var sites = new BlockLaws.Sites();
    var findings = new List<string>();
    int blocks = 0,
      cases = 0;
    foreach (
      IGrouping<string, Block> type in BlockLaws.Blocktypes(world, domain)
    ) {
      bool staged = false;
      foreach (Block block in type) {
        if (
          block is BlockStructureFiller
          || InteractionLaw.Unplaceable(block)
          || block.BlockEntityBehaviors?.Any(b =>
            b.Name == nameof(ExRightClickConstructable)
          )
            is not true
        )
          continue;
        string code = block.Code.ToString();
        BlockLaws.EntityCase? Stand() =>
          InteractionLaw.StandUp(
            world,
            block,
            sites.Next(),
            solid,
            null,
            findings
          );
        if (
          Stand() is not { } step
          || step.Entity?.GetBehavior<ExRightClickConstructable>()
            is not { } construction
        )
          continue;
        if (construction.Construction.Stages.Length >= 2) {
          staged = true;
          Judge(
            world,
            step,
            construction,
            construction.Construction,
            code,
            findings,
            ref cases,
            click =>
              StructureBreaks.Pay(
                world,
                step.At,
                block,
                construction,
                construction.Construction.Stages.Length - 1,
                StructureBreaks.Payment.Survival,
                [],
                click
              )
          );
        }
        foreach (ExRefit refit in construction.Refits) {
          if (
            Stand() is not { } fresh
            || fresh.Entity?.GetBehavior<ExRightClickConstructable>()
              is not { } refitted
          )
            continue;
          staged = true;
          Judge(
            world,
            fresh,
            refitted,
            refitted.RefitConstruction(refit.Name),
            $"{code} refit {refit.Name}",
            findings,
            ref cases,
            click =>
              StructureBreaks.PayRefit(
                world,
                fresh.At,
                block,
                refitted,
                refit,
                refit.Stages.Length,
                StructureBreaks.Payment.Survival,
                [],
                click
              )
          );
        }
      }
      if (staged)
        blocks++;
    }
    return new BlockLaws.Law(Name, blocks, cases, findings);
  }

  private static void Judge(
    TestWorld world,
    BlockLaws.EntityCase step,
    ExRightClickConstructable construction,
    ExRightClickConstruction rcc,
    string of,
    List<string> findings,
    ref int cases,
    Action<Action<int, TestPlayer>> pay
  ) {
    int logged = world.Log.Entries.Count;
    int paid = 0;
    bool unpaid = false;
    try {
      pay(
        (stage, payer) => {
          if (!Click(world, step, construction, stage, payer, rcc)) {
            unpaid = true;
            findings.Add(
              $"{of} stage {stage} is not paid by a click on the block holding its tool, a stack its "
                + "help names or one of its materials"
            );
            return;
          }
          paid++;
          if (
            !world
              .World.ReceivedCalls()
              .Any(c =>
                c.GetMethodInfo().Name == nameof(IWorldAccessor.PlaySoundAt)
              )
          )
            findings.Add($"{of} stage {stage} is paid without a sound");
        }
      );
    } catch (InvalidOperationException) when (unpaid) { } catch (Exception e) {
      findings.Add($"{of} threw {BlockLaws.Describe(e)}");
    }
    cases += paid;
    foreach (
      (EnumLogType kind, string message) in world
        .Log.Entries.Skip(logged)
        .ToList()
    ) {
      world.Log.Expect(kind, message);
      if (kind is EnumLogType.Warning or EnumLogType.Error)
        findings.Add($"{of} logged {kind}: {message}");
    }
  }

  /// <summary>Clicks the block standing at <paramref name="step"/>'s principal with what the payer holds, then,
  /// while <paramref name="stage"/> is unpaid, with each stack on its hotbar past the hand, then each stack the
  /// block's help names, which may ask for another act than the stage's.</summary>
  /// <remarks>Clears the received calls of <see cref="TestWorld.World"/> before each click, so the calls left are
  /// the paying click's own.</remarks>
  /// <param name="rcc">The payments <paramref name="stage"/> is one of, a refit's for one; the base's when null.</param>
  /// <returns>Whether <paramref name="stage"/> is paid.</returns>
  internal static bool Click(
    TestWorld world,
    BlockLaws.EntityCase step,
    ExRightClickConstructable construction,
    int stage,
    TestPlayer payer,
    ExRightClickConstruction? rcc = null
  ) {
    rcc ??= construction.Construction;
    BlockSelection selection = InteractionLaw.Selection(step.At);
    bool Paid() => rcc.CurrentCompletedStage >= stage;
    world.World.ClearReceivedCalls();
    world
      .GetBlock(step.At)
      .OnBlockInteractStart(world.World, payer.Player, selection);
    if (Paid())
      return true;
    WorldInteraction[] help =
      world
        .GetBlock(step.At)
        .GetPlacedBlockInteractionHelp(world.World, selection, payer.Player)
      ?? [];
    ItemStack[] bill =
    [
      .. payer
        .Hotbar.Skip(1)
        .Select(slot => slot.Itemstack)
        .OfType<ItemStack>(),
    ];
    var tried = new HashSet<string>();
    foreach (
      ItemStack stack in bill.Concat(
        help.SelectMany(h => h.Itemstacks ?? []).OfType<ItemStack>()
      )
    ) {
      if (!tried.Add(stack.Collectible.Code.ToString()))
        continue;
      payer.Hold(stack.Clone());
      world.World.ClearReceivedCalls();
      world
        .GetBlock(step.At)
        .OnBlockInteractStart(world.World, payer.Player, selection);
      if (Paid())
        return true;
    }
    return false;
  }
}

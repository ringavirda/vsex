using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Scenarios;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.DevTools;

/// <summary><c>interact</c>: the scenario player right-clicks the block as a held mouse button does. The
/// block is stepped on each runner tick for <c>seconds</c>, then stopped; the hand is cleared once the
/// report has read what it held, unless the step says <c>keep</c>. The off hand is cleared too, except under a
/// kept stack too hot to hold (<see cref="GiveOffHand"/>).</summary>
internal sealed class InteractStep : ScenarioStep {
  private static readonly string[] Names = ["sneak", "ctrl", "sprint"];

  public override string Kind => "interact";

  public override string What(SetupStep step) =>
    step.Body["at"]?.ToString(Formatting.None) ?? "";

  /// <summary>Whether a hold that has run <paramref name="held"/> seconds goes on for a hold of
  /// <paramref name="seconds"/>.</summary>
  public static bool StillHeld(double held, double seconds) => held < seconds;

  /// <summary>Whether the hold goes on: the block answered the last step <paramref name="stepped"/> and
  /// the time held is still under <paramref name="seconds"/>.</summary>
  public static bool Goes(bool stepped, double held, double seconds) =>
    stepped && StillHeld(held, seconds);

  /// <summary>Fails the step when the claims do not let the player use the block at
  /// <paramref name="local"/>.</summary>
  /// <exception cref="StepFailure">The use is not <paramref name="allowed"/>.</exception>
  public static void RequireUse(bool allowed, BlockPos local) {
    if (!allowed)
      throw new StepFailure($"the player may not use {local}.");
  }

  /// <summary>The control an interact step clicks, its <c>control</c> key, or null for the block's body.</summary>
  public static string? ControlOf(JObject o) => (string?)o["control"];

  /// <summary>The face an interact step names, its <c>face</c> key, or null when it names none.</summary>
  /// <exception cref="StepFailure">The key is no face's letter.</exception>
  public static BlockFacing? FaceOf(JObject o) =>
    o["face"] is JToken token
      ? ExOrientation.FacingFromSide((string)token)
        ?? throw new StepFailure(
          $"\"{(string)token}\" is not a face.",
          Suspect.Scenario
        )
      : null;

  /// <summary>The selection an interact step clicks: the cell's body at the middle of <paramref name="face"/>,
  /// or the box of control <paramref name="control"/> when one is named.</summary>
  /// <param name="accessor">The accessor the cell's selection boxes are read through.</param>
  /// <param name="at">The absolute cell clicked.</param>
  /// <param name="control">The id of the control's box, or null for the body.</param>
  /// <param name="face">The face the click lands on; null for the south face of the body, or the top of a
  /// control's box, as the harness aims a control click.</param>
  /// <param name="hit">The point clicked on the control's box, in block units relative to <paramref name="at"/>
  /// (0 to 1 across the cell); null for the centre of the <paramref name="face"/> side. Needs
  /// <paramref name="control"/>.</param>
  /// <exception cref="StepFailure"><paramref name="control"/> is no box's id of the cell, <paramref name="hit"/>
  /// lies outside its box, or <paramref name="hit"/> is given without a control.</exception>
  public static BlockSelection SelectionFor(
    IBlockAccessor accessor,
    BlockPos at,
    string? control,
    BlockFacing? face,
    Vec3d? hit = null
  ) {
    if (control == null && hit != null)
      throw new StepFailure(
        "\"hit\" aims at a control's box and needs \"control\".",
        Suspect.Scenario
      );
    if (control == null)
      return new BlockSelection {
        Position = at.Copy(),
        Face = face ?? BlockFacing.SOUTH,
        HitPosition = ScenarioPlayer.Hit(face ?? BlockFacing.SOUTH),
      };
    try {
      return ControlAim.Selection(accessor, at, control, face, hit);
    } catch (ArgumentException e) {
      throw new StepFailure(e.Message, Suspect.Scenario);
    }
  }

  /// <summary>Whether the step leaves the hand's stack in the active slot, its <c>keep</c> key.</summary>
  public static bool Keeps(JObject o) => (bool?)o["keep"] ?? false;

  /// <summary>The stack an interact step clicks with: <paramref name="with"/> when the step names one,
  /// else what <paramref name="active"/> holds.</summary>
  public static ItemStack? ClickStack(ItemStack? with, ItemSlot active) =>
    with ?? active.Itemstack;

  /// <summary>The stack the pack takes back as an interact step ends: nothing when the step keeps the hand,
  /// else what <paramref name="active"/> holds.</summary>
  public static ItemStack? Returned(ItemSlot active, bool keep) =>
    keep ? null : active.Itemstack;

  /// <summary>Ends the step's hold on <paramref name="player"/>, leaving its hand when the step says
  /// <c>keep</c>.</summary>
  public static void Finish(IHandRelease player, JObject o) =>
    player.Release(Keeps(o));

  /// <summary>The keys a step holds, each one of <c>sneak</c>, <c>ctrl</c> or <c>sprint</c>.</summary>
  /// <exception cref="StepFailure">A name is none of them.</exception>
  public static string[] KeyNames(JToken? token) {
    string[] keys = [.. (token as JArray ?? []).Select(k => (string)k!)];
    foreach (string key in keys)
      if (!Names.Contains(key))
        throw new StepFailure(
          $"\"{key}\" is not a key the scenario player holds.",
          Suspect.Scenario
        );
    return keys;
  }

  public override IEnumerable<bool> Run(
    ScenarioContext ctx,
    SetupStep step,
    string label,
    StepReport report
  ) {
    var o = (JObject)step.Body;
    ScenarioPlayer player =
      ctx.Player
      ?? throw new StepFailure(
        "\"interact\" needs the scenario player.",
        Suspect.Scenario
      );
    BlockPos local = ctx.Position(step, o["at"], "at");
    BlockPos at = ctx.Setup.Absolute(local);
    BlockSelection selection = SelectionFor(
      ctx.World.BlockAccessor,
      at,
      ControlOf(o),
      FaceOf(o),
      o["hit"] is JArray point
        ? new Vec3d((double)point[0], (double)point[1], (double)point[2])
        : null
    );
    ItemStack? stack = o["with"] is JObject hand
      ? StepValues.Held(ctx, hand)
      : null;
    ItemSlot active = player.Player.InventoryManager.ActiveHotbarSlot;
    if (stack != null)
      PackLedger.Draw(ctx, stack.Collectible.Code.ToString(), stack.StackSize);
    ItemStack? offHand = o["offHand"] is JObject off
      ? StepValues.Held(ctx, off)
      : null;
    PackLedger.DrawOffHand(ctx, offHand);
    string? withText = stack == null ? null : ScenarioPlayer.StackText(stack);
    string[] keys = KeyNames(o["keys"]);
    double seconds = (double?)o["seconds"] ?? 0;
    ctx.Touched.Add(local.Copy());
    RequireUse(
      ctx.World.Claims.TryAccess(player.Player, at, EnumBlockAccessFlags.Use),
      local
    );
    if (offHand == null)
      player.LendTongs(ClickStack(stack, active));
    if (player.Hand is { } clientHand) {
      var play = new HandPlay(clientHand, player, ctx);
      player.Hold(ClickStack(stack, active), offHand);
      try {
        foreach (
          bool wait in play.Click(
            player.AimAt(
              selection,
              keys,
              ControlOf(o) != null,
              o["face"] != null,
              o["hit"] != null,
              seconds <= 0
            ),
            seconds
          )
        )
          yield return wait;
        if (play.Unable == null) {
          Settle(
            ctx,
            player,
            o,
            withText,
            play.Sent == HandSent.Block && play.Answered,
            report
          );
          if (play.Sent is HandSent.Item or HandSent.Placement)
            report.Value += $", the click went to {play.Sent}";
          yield break;
        }
      } finally {
        if (play.Unable == null)
          Finish(player, o);
      }
      ctx.NotByHand(step, label, play.Unable);
    }
    int uses = player.Uses;
    bool answered = player.UseStart(
      at,
      selection,
      ClickStack(stack, active),
      keys,
      offHand
    );
    try {
      if (player.Uses != uses + (player.Placed ? 0 : 1))
        throw new StepFailure(
          $"the server fired {player.Uses - uses} did-use events for one click, not 1."
        );
      double started = ctx.Now;
      if (answered) {
        bool stepped = true;
        while (Goes(stepped, ctx.Now - started, seconds)) {
          yield return true;
          stepped = player.UseStep(selection, ctx.Now - started);
        }
        player.UseStop(selection, ctx.Now - started);
      }
      Settle(ctx, player, o, withText, answered, report);
    } finally {
      Finish(player, o);
    }
  }

  /// <summary>Gives the pack back the off-hand stack the ending step lent. A joined player that keeps a stack
  /// too hot to hold keeps the off hand with it, given back when the off hand lets it go.</summary>
  /// <param name="keep">Whether the step leaves the hand's stack in the active slot.</param>
  internal static void GiveOffHand(
    ScenarioContext ctx,
    IOffHandLender player,
    bool keep
  ) {
    player.KeepHotOffhand(keep, lent => PackLedger.Give(ctx, lent));
    PackLedger.Give(ctx, player.LentOffhand);
  }

  private static void Settle(
    ScenarioContext ctx,
    ScenarioPlayer player,
    JObject o,
    string? withText,
    bool answered,
    StepReport report
  ) {
    IPlayerInventoryManager manager = player.Player.InventoryManager;
    PackLedger.Give(ctx, Returned(manager.ActiveHotbarSlot, Keeps(o)));
    GiveOffHand(ctx, player, Keeps(o));
    report.Value = HandLine(withText, player.HandText());
    if (o["returns"] is { } returns && (bool)returns != answered)
      throw new StepFailure(
        $"OnBlockInteractStart answered {answered}, not {(bool)returns}."
      );
  }

  /// <summary>The step's output value: the stack the click was made with, when the step named one, then
  /// the hand after the click.</summary>
  internal static string HandLine(string? with, string hand) =>
    with == null ? $"hand: {hand}" : $"with: {with}, hand: {hand}";
}

/// <summary>The off hand of the player as a step ends.</summary>
internal interface IOffHandLender {
  /// <summary>What the off hand holds that the running step gives back.</summary>
  ItemStack? LentOffhand { get; }

  /// <summary>Keeps the off hand past the step when <paramref name="keep"/> leaves a stack too hot to hold
  /// without it.</summary>
  void KeepHotOffhand(bool keep, Action<ItemStack> giveBack);
}

/// <summary>What an interact step needs of the player as it ends.</summary>
internal interface IHandRelease {
  /// <summary>Releases the keys and empties the hands, leaving the active slot's stack when
  /// <paramref name="keep"/>.</summary>
  void Release(bool keep = false);
}

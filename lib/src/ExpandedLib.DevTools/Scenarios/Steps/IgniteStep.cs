using System;
using System.Collections.Generic;
using System.Globalization;
using ExpandedLib.Scenarios;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.DevTools;

/// <summary><c>ignite</c>: lights the block as a held torch does: <c>OnTryIgniteBlock</c> is asked each runner tick
/// until it answers <c>IgniteNow</c>, followed by one <c>OnTryIgniteBlockOver</c>, or the block lights inside the ask
/// (<see cref="SetupIgnite.Ask"/>). The scenario player looks at the step's aim. A client's hand holds a torch, or the
/// step's <c>with</c>, there instead, with its <c>keys</c> down, and the slot is given back what it held.</summary>
internal sealed class IgniteStep : ScenarioStep {
  /// <summary>The seconds an ignition is held when the step names none.</summary>
  public const double DefaultSeconds = 5;

  /// <summary>What a client's hand holds when the step names no <c>with</c>.</summary>
  public const string Torch = "game:torch-basic-lit-up";

  /// <summary>The most holds of a firestarter, which catches one time in four.</summary>
  public const int FirestarterHolds = 32;

  /// <summary>The seconds the step holds the ignition: its <c>seconds</c>, else
  /// <see cref="DefaultSeconds"/>.</summary>
  public static double Seconds(JObject body) =>
    (double?)body["seconds"] ?? DefaultSeconds;

  public override string Kind => "ignite";

  public override string What(SetupStep step) =>
    step.Body["at"]?.ToString(Formatting.None) ?? "";

  /// <summary>What an ignition answer means at <paramref name="held"/> seconds held against
  /// <paramref name="seconds"/>; <paramref name="lit"/> is <see cref="SetupIgnite.Ask"/>'s.</summary>
  public static IgniteVerdict Verdict(
    EnumIgniteState state,
    double held,
    double seconds,
    bool lit = false
  ) =>
    state switch {
      _ when lit => IgniteVerdict.Lit,
      EnumIgniteState.IgniteNow => IgniteVerdict.Lit,
      EnumIgniteState.NotIgnitable
      or EnumIgniteState.NotIgnitablePreventDefault => IgniteVerdict.Refused,
      _ => held >= seconds ? IgniteVerdict.TimedOut : IgniteVerdict.Wait,
    };

  /// <summary>What one ignition answer does to the step.</summary>
  public enum IgniteVerdict {
    Wait,
    Lit,
    Refused,
    TimedOut,
  }

  /// <summary>The stack a client's hand lights with: the step's <c>with</c>, else
  /// <see cref="Torch"/>.</summary>
  public static JObject Lighter(JObject body) =>
    body["with"] as JObject ?? new JObject { ["stack"] = Torch };

  /// <summary>How often a client's hand holds <paramref name="lighter"/> before the fire counts as not
  /// lit.</summary>
  public static int Holds(CollectibleObject lighter) =>
    lighter is ItemFirestarter ? FirestarterHolds : 1;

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
        "\"ignite\" needs the scenario player.",
        Suspect.Scenario
      );
    BlockPos local = ctx.Position(step, o["at"], "at");
    BlockPos at = ctx.Setup.Absolute(local);
    string code = ctx.Setup.BlockAt(local).Code.ToString();
    IIgnitable ignitable =
      ctx.World.BlockAccessor.GetBlock(at)
        .GetInterface<IIgnitable>(ctx.World, at)
      ?? throw new StepFailure($"{code} is not ignitable.", Suspect.Scenario);
    double seconds = Seconds(o);
    EntityAgent entity = player.Player.Entity;
    ctx.Touched.Add(local.Copy());
    if (player.Hand is { } clientHand) {
      var play = new HandPlay(clientHand, player, ctx);
      ItemStack lighter = StepValues.Held(ctx, Lighter(o));
      string[] keys = InteractStep.KeyNames(o["keys"]);
      BlockSelection selection = InteractStep.SelectionFor(
        ctx.World.BlockAccessor,
        at,
        InteractStep.ControlOf(o),
        InteractStep.FaceOf(o)
      );
      ItemSlot active = player.Player.InventoryManager.ActiveHotbarSlot;
      ItemStack? had = active.Itemstack;
      player.Hold(lighter, null);
      double asked = ctx.Now;
      byte[] before = SetupIgnite.State(ctx.World.BlockAccessor, at);
      try {
        foreach (
          bool wait in play.Light(
            player.AimAt(
              selection,
              keys,
              control: InteractStep.ControlOf(o) != null,
              face: o["face"] != null,
              tap: false
            ),
            seconds,
            Holds(lighter.Collectible),
            () =>
              ignitable.OnTryIgniteBlock(entity, at, 0f)
              == EnumIgniteState.Ignitable,
            () => SetupIgnite.Changed(ctx.World.BlockAccessor, at, before)
          )
        )
          yield return wait;
      } finally {
        active.Itemstack = had;
        player.Release(keep: true);
        player.SendHands();
      }
      if (play.Unable == null) {
        report.Value =
          $"lit by {lighter.Collectible.Code} in {(ctx.Now - asked).ToString("0.0", CultureInfo.InvariantCulture)} s";
        yield break;
      }
      ctx.NotByHand(step, label, play.Unable);
    }
    BlockSelection aimed = InteractStep.SelectionFor(
      ctx.World.BlockAccessor,
      at,
      InteractStep.ControlOf(o),
      InteractStep.FaceOf(o)
    );
    foreach (
      bool wait in Burn(
        ctx.World.BlockAccessor,
        at,
        ignitable,
        entity,
        () => {
          if (entity is EntityPlayer looking)
            looking.BlockSelection = aimed;
        },
        () => ctx.Now,
        seconds,
        code,
        report
      )
    )
      yield return wait;
  }

  /// <summary>The server's hold on a fire: asks once per tick, after <paramref name="look"/>, until the block
  /// lights.</summary>
  /// <param name="now">The clock, in seconds.</param>
  /// <param name="seconds">The longest the hold lasts.</param>
  /// <param name="code">The block's code, for the failure.</param>
  /// <returns>One value per tick still to wait.</returns>
  /// <exception cref="StepFailure">The block refused, or was not lit in time.</exception>
  internal static IEnumerable<bool> Burn(
    IBlockAccessor accessor,
    BlockPos at,
    IIgnitable ignitable,
    EntityAgent entity,
    Action look,
    Func<double> now,
    double seconds,
    string code,
    StepReport report
  ) {
    double started = now();
    while (true) {
      double held = now() - started;
      look();
      EnumIgniteState state = SetupIgnite.Ask(
        accessor,
        at,
        () => ignitable.OnTryIgniteBlock(entity, at, (float)held),
        out bool lit
      );
      switch (Verdict(state, held, seconds, lit)) {
        case IgniteVerdict.Lit:
          if (!lit) {
            EnumHandling handling = EnumHandling.PassThrough;
            ignitable.OnTryIgniteBlockOver(
              entity,
              at,
              (float)held,
              ref handling
            );
          }
          report.Value =
            $"lit at {held.ToString("0.0", CultureInfo.InvariantCulture)} s";
          yield break;
        case IgniteVerdict.Refused:
          throw new StepFailure(
            $"{code} refused ignition at {held.ToString("0.0", CultureInfo.InvariantCulture)} s ({state})."
          );
        case IgniteVerdict.TimedOut:
          throw new StepFailure($"{code} was not lit within {seconds} s.");
      }
      yield return true;
    }
  }
}

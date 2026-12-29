using System;
using System.Collections.Generic;
using ExpandedLib.Assembling;
using ExpandedLib.Scenarios;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.DevTools;

/// <summary>What a client's hand made of one hand assembly.</summary>
internal sealed class HandFix {
  /// <summary>Why the hand did not do it, or null.</summary>
  public string? Unable { get; set; }

  /// <summary>The refusal's code, or null when the part was fixed.</summary>
  public string? Code { get; set; }

  /// <summary>The refusal's line, or null when the part was fixed.</summary>
  public string? Failure { get; set; }
}

/// <summary><c>assemble</c>: the scenario player fixes an opted-in part into a cell by hand assembly,
/// stepping through the candidates with <c>steps</c> right-clicks first, or expects the server's
/// refusal named by <c>fails</c>.</summary>
internal sealed class AssembleStep : ScenarioStep {
  public override string Kind => "assemble";

  public override string What(SetupStep step) =>
    $"{step.Body["code"]} at {step.Body["at"]?.ToString(Formatting.None)}";

  public override string? Refuse(SetupStep step) =>
    (int?)step.Body["steps"] < 0 ? "\"steps\" is 0 or more." : null;

  /// <summary>The face a click lands on, from its letter; up when <paramref name="letter"/> is
  /// null.</summary>
  /// <exception cref="StepFailure">The letter is not one of n, e, s, w, u, d.</exception>
  public static BlockFacing Face(string? letter) =>
    letter == null
      ? BlockFacing.UP
      : SetupLayout.FaceOf(letter)
        ?? throw new StepFailure(
          $"face \"{letter}\" is not one of n, e, s, w, u, d.",
          Suspect.Scenario
        );

  /// <summary>Fixes <paramref name="block"/> into the plot-local <paramref name="local"/> by the
  /// scenario player; on success the block is drawn from the pack and the cell counts as placed.</summary>
  /// <param name="face">The face the click lands on.</param>
  /// <param name="pick">Which candidate to fix.</param>
  /// <param name="code">The refusal's code, or null when the part was fixed.</param>
  /// <returns>Null when the part was fixed; otherwise the refusal's line.</returns>
  /// <exception cref="StepFailure">The cell holds a block other than air at or above y 0 or in the file's stated ground, or lies outside the world.</exception>
  public static string? Fix(
    ScenarioContext ctx,
    ScenarioPlayer player,
    Block block,
    string blockCode,
    BlockPos local,
    BlockFacing face,
    AssemblyPick pick,
    out string? code
  ) {
    RequireRoom(ctx, local);
    if (
      !player.Assemble(
        ctx,
        block,
        ctx.Setup.Absolute(local),
        face,
        pick,
        out string? failure,
        out code
      )
    )
      return failure;
    Drawn(ctx, blockCode, local);
    return null;
  }

  /// <summary>Has a joined player's own hand fix <paramref name="block"/> into the plot-local
  /// <paramref name="local"/>, as <see cref="Fix"/> does through the server.</summary>
  /// <param name="outcome">Filled when the enumeration ends.</param>
  /// <exception cref="StepFailure">The cell holds a block or lies outside the world, or the hand
  /// failed.</exception>
  public static IEnumerable<bool> FixByHand(
    ScenarioContext ctx,
    ScenarioPlayer player,
    Block block,
    string blockCode,
    BlockPos local,
    BlockFacing face,
    AssemblyPick pick,
    HandFix outcome
  ) {
    RequireRoom(ctx, local);
    HandAssemblyAct act = player.HoldPart(
      ctx,
      block,
      ctx.Setup.Absolute(local),
      face,
      pick
    );
    foreach (
      bool wait in ByHand(
        ctx,
        player,
        act,
        () =>
          HandAssemblyPlay.Clickable(
            ctx.World,
            player.Player,
            block,
            ctx.Setup.Absolute(local),
            act
          ),
        face: true,
        hit: false,
        outcome
      )
    )
      yield return wait;
    if (outcome.Unable == null && outcome.Failure == null) {
      RequireStanding(ctx, local, act.Candidate);
      Drawn(ctx, blockCode, local);
    }
  }

  /// <summary>Requires the block in <paramref name="local"/> to be <paramref name="candidate"/>; a null one
  /// requires nothing.</summary>
  /// <exception cref="StepFailure">The cell holds another block.</exception>
  internal static void RequireStanding(
    ScenarioContext ctx,
    BlockPos local,
    string? candidate
  ) {
    string code = ctx.Setup.BlockAt(local).Code?.ToString() ?? "air";
    if (candidate != null && code != candidate)
      throw new StepFailure(
        $"the click left {code} at {FailureDetail.Cell(local)}, not {candidate}."
      );
  }

  /// <summary>Has a joined player's own hand do <paramref name="act"/> with what it holds, sneak-clicking
  /// after it stepped to the act's candidate (a plain click for an act without
  /// <see cref="HandAssemblyAct.Sneak"/>), and finishes the act.</summary>
  /// <param name="aim">What to click, read once the client has been sent the hands.</param>
  /// <param name="face">Whether the click must land on the aim's face.</param>
  /// <param name="hit">Whether the click must land on the aim's hit point.</param>
  /// <param name="outcome">Filled when the enumeration ends.</param>
  /// <exception cref="StepFailure">The hand failed.</exception>
  public static IEnumerable<bool> ByHand(
    ScenarioContext ctx,
    ScenarioPlayer player,
    HandAssemblyAct act,
    Func<BlockSelection> aim,
    bool face,
    bool hit,
    HandFix outcome
  ) {
    try {
      player.SendHands();
      var play = new HandPlay(player.Hand!, player, ctx);
      foreach (
        bool wait in play.Assemble(
          player.AimAt(aim(), [], face: face, hit: hit),
          act.Candidate,
          act.Sneak
        )
      )
        yield return wait;
      outcome.Unable = play.Unable;
      outcome.Code = play.Refused?.Code;
      outcome.Failure = play.Refused?.Line;
    } finally {
      act.Finish();
      player.SendHands();
    }
  }

  private static void RequireRoom(ScenarioContext ctx, BlockPos local) {
    if (ctx.Holds(local))
      throw new StepFailure(
        $"{FailureDetail.Cell(local)} holds {ctx.Setup.BlockAt(local).Code}, not air.",
        Suspect.Scenario
      );
    ctx.RequireInWorld(local);
  }

  private static void Drawn(
    ScenarioContext ctx,
    string blockCode,
    BlockPos local
  ) {
    PackLedger.DrawBlock(ctx, blockCode, local, local.ToString(), local);
    ctx.Placed.Add(local.Copy());
    ctx.Touched.Add(local.Copy());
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
        "\"assemble\" needs the scenario player.",
        Suspect.Scenario
      );
    string blockCode = (string)o["code"]!;
    Block block = ctx.BlockOf(blockCode);
    BlockPos local = ctx.Position(step, o["at"], "at");
    var pick = new AssemblyPick(
      Arms: (string?)o["arms"],
      Turn: (string?)o["turn"],
      Steps: (int?)o["steps"] ?? 0,
      Bare: (bool?)o["bare"] ?? false
    );
    BlockFacing face = Face((string?)o["face"]);
    var outcome = new HandFix();
    if (player.Hand != null) {
      foreach (
        bool wait in FixByHand(
          ctx,
          player,
          block,
          blockCode,
          local,
          face,
          pick,
          outcome
        )
      )
        yield return wait;
      if (outcome.Unable is { } unable)
        ctx.NotByHand(step, label, unable);
    }
    string? failure = outcome.Failure;
    string? code = outcome.Code;
    if (player.Hand == null || outcome.Unable != null)
      failure = Fix(ctx, player, block, blockCode, local, face, pick, out code);
    string? fails = (string?)o["fails"];
    if (fails != null) {
      if (failure == null)
        throw new StepFailure(
          $"{block.Code} was fixed at {FailureDetail.Cell(local)}; the step expected the refusal {fails}.",
          Suspect.Mod
        );
      if (code != fails)
        throw new StepFailure(
          $"{block.Code} at {FailureDetail.Cell(local)} was refused with {failure}; the step expected {fails}.",
          Suspect.Mod
        );
      report.Value = $"refused: {failure}";
      yield break;
    }
    if (failure != null)
      throw new StepFailure(
        $"the player could not fix {block.Code} at {FailureDetail.Cell(local)}: {failure}.",
        Suspect.Mod
      );
    ctx.Player?.RaisePlacedInBeltPath(ctx.Setup.Absolute(local));
    if (step.Id != null)
      ctx.Setup.Place(
        step.Id,
        new SetupPlacement(
          local.Copy(),
          [local.Copy()],
          ctx.Setup.FrameAt(local)
        )
      );
    report.Value =
      $"{ctx.Setup.BlockAt(local).Code} at plot {FailureDetail.Cell(local)}";
  }
}

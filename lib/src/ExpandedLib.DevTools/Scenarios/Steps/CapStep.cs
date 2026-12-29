using System.Collections.Generic;
using ExpandedLib.Scenarios;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.DevTools;

/// <summary><c>cap</c>: the scenario player fits the def's cap, held in the main hand with the wrench
/// in the off hand, on an uncapped end of a fixed piece, or takes off the cap a capped end carries
/// with a wrench click, or expects the server's refusal named by <c>fails</c>.</summary>
internal sealed class CapStep : ScenarioStep {
  public override string Kind => "cap";

  public override string What(SetupStep step) =>
    $"{step.Body["at"]?.ToString(Formatting.None)} {step.Body["face"]}";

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
        "\"cap\" needs the scenario player.",
        Suspect.Scenario
      );
    BlockPos local = ctx.Position(step, o["at"], "at");
    BlockFacing face = AssembleStep.Face((string?)o["face"]);
    string was = ctx.Setup.BlockAt(local).Code.ToString();
    ctx.RequireInWorld(local);
    BlockPos at = ctx.Setup.Absolute(local);
    var outcome = new HandFix {
      Unable = Covered(ctx.World.BlockAccessor, at, face),
    };
    if (player.Hand != null && outcome.Unable == null) {
      HandAssemblyAct act = player.HoldCap(ctx, at, face);
      foreach (
        bool wait in AssembleStep.ByHand(
          ctx,
          player,
          act,
          () => act.Selection,
          face: false,
          hit: true,
          outcome
        )
      )
        yield return wait;
    }
    if (player.Hand != null && outcome.Unable is { } unable)
      ctx.NotByHand(step, label, unable);
    string? failure = outcome.Failure;
    string? code = outcome.Code;
    if (player.Hand == null || outcome.Unable != null)
      failure = player.Cap(ctx, at, face, out code);
    ctx.Touched.Add(local.Copy());
    string? fails = (string?)o["fails"];
    if (fails != null) {
      if (failure == null)
        throw new StepFailure(
          $"{was} at {FailureDetail.Cell(local)} took the click on face {face.Code}; the step expected the refusal {fails}.",
          Suspect.Mod
        );
      if (code != fails)
        throw new StepFailure(
          $"{was} at {FailureDetail.Cell(local)} was refused with {failure}; the step expected {fails}.",
          Suspect.Mod
        );
      report.Value = $"refused: {failure}";
      yield break;
    }
    if (failure != null)
      throw new StepFailure(
        $"the player could not cap {was} at {FailureDetail.Cell(local)} on face {face.Code}: {failure}.",
        Suspect.Mod
      );
    report.Value =
      $"{was} face {face.Code} at plot {FailureDetail.Cell(local)}";
  }

  /// <summary>Why a client's hand cannot click the <paramref name="face"/> end of the piece at
  /// <paramref name="at"/>: the neighbour there covers it with a solid side. Null when the end is in the
  /// open.</summary>
  internal static string? Covered(
    IBlockAccessor accessor,
    BlockPos at,
    BlockFacing face
  ) {
    BlockPos beside = at.AddCopy(face);
    Block against = accessor.GetBlock(beside);
    return against.SideIsSolid(accessor, beside, face.Opposite.Index)
      ? $"the {face.Code} end lies against {against.Code}"
      : null;
  }
}

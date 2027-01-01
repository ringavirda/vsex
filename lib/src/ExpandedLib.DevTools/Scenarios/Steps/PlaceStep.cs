using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Scenarios;
using ExpandedLib.Structures;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.DevTools;

/// <summary><c>place</c> by the world: the block accessor sets the block with a stack of it, so
/// its entity is created and a megablock fills its footprint. A block that declares
/// <c>handAssembly</c> is fixed by the scenario player instead, on the click <c>face</c> (up by
/// default), taking the variant the step's <c>code</c> names where it is offered, else the first candidate, or the one <c>arms</c> and <c>turn</c> name; a laid part with neither takes the variant the step's <c>code</c> names.</summary>
internal sealed class PlaceStep : ScenarioStep {
  public override string Kind => "place";

  public override string What(SetupStep step) =>
    $"{step.Body["code"]} at {step.Body["at"]?.ToString(Formatting.None)}";

  public override string? Refuse(SetupStep step) {
    var o = (JObject)step.Body;
    if ((string?)o["by"] == "player")
      return "place by \"player\" needs the scenario player.";
    if (o["facing"] != null)
      return "\"facing\" is for place by \"player\".";
    return null;
  }

  /// <summary>Sets <paramref name="block"/> at the plot-local <paramref name="local"/> and returns the
  /// cells it fills: <paramref name="local"/> first, then a megablock's footprint.</summary>
  /// <param name="code">The code the draw ledger names <paramref name="block"/> by.</param>
  /// <exception cref="StepFailure">A cell the block fills holds a block other than air at or above
  /// y 0 or in the file's stated ground.</exception>
  public static List<BlockPos> Put(
    ScenarioContext ctx,
    Block block,
    string code,
    BlockPos local
  ) {
    List<BlockPos> cells = Room(ctx, block, local);
    PackLedger.DrawBlock(ctx, code, local, local.ToString(), local);
    ctx.SetBlock(block, local);
    foreach (BlockPos cell in cells)
      ctx.Placed.Add(cell.Copy());
    return cells;
  }

  /// <summary>The cells <paramref name="block"/> fills at the plot-local <paramref name="local"/>, that cell
  /// first.</summary>
  /// <exception cref="StepFailure">One of them holds a block.</exception>
  private static List<BlockPos> Room(
    ScenarioContext ctx,
    Block block,
    BlockPos local
  ) {
    List<BlockPos> footprint =
    [
      .. block is IFillerHost host
        ? ctx
          .Setup.Footprint(host, local, host.StructureAngle)
          .Select(c => c.Pos)
        : [],
    ];
    List<BlockPos> cells = [local, .. footprint.Where(c => !c.Equals(local))];
    foreach (BlockPos cell in cells)
      if (ctx.Holds(cell))
        throw new StepFailure(
          $"{FailureDetail.Cell(cell)} holds {ctx.Setup.BlockAt(cell).Code}, not air.",
          Suspect.Scenario
        );
    return cells;
  }

  /// <summary>Has a joined player's own hand place <paramref name="block"/> at the plot-local
  /// <paramref name="local"/>.</summary>
  /// <param name="play">The act; its <see cref="HandPlay.Unable"/> is set when nothing was
  /// pressed.</param>
  /// <exception cref="StepFailure">The hand failed, or another block than <paramref name="block"/> stands
  /// in the cell after it.</exception>
  private static IEnumerable<bool> PutByHand(
    ScenarioContext ctx,
    ScenarioPlayer player,
    HandPlay play,
    Block block,
    BlockPos local
  ) {
    BlockPos at = ctx.Setup.Absolute(local);
    player.Hold(new ItemStack(block), null);
    try {
      foreach (
        bool wait in play.Place(
          block.Code.ToString(),
          at,
          player.AimAt(new BlockSelection { Position = at.Copy() }, [])
        )
      )
        yield return wait;
      if (play.Unable == null && ctx.Setup.BlockAt(local).Id != block.Id)
        throw new StepFailure(
          $"the click left {ctx.Setup.BlockAt(local).Code} at {FailureDetail.Cell(local)}, not {block.Code}."
        );
    } finally {
      player.Release();
    }
  }

  public override IEnumerable<bool> Run(
    ScenarioContext ctx,
    SetupStep step,
    string label,
    StepReport report
  ) {
    var o = (JObject)step.Body;
    string code = (string)o["code"]!;
    Block block = ctx.BlockOf(code);
    BlockPos local = ctx.Position(step, o["at"], "at");
    List<BlockPos> cells;
    if (ctx.Player is { } player && HandAssemblySpec.Of(block) is { } spec) {
      BlockFacing face = AssembleStep.Face((string?)o["face"]);
      AssemblyPick pick = AssemblyPick.OfPlace(
        spec,
        block,
        (string?)o["arms"],
        (string?)o["turn"]
      );
      var outcome = new HandFix();
      if (player.Hand != null) {
        foreach (
          bool wait in AssembleStep.FixByHand(
            ctx,
            player,
            block,
            code,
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
      if (player.Hand == null || outcome.Unable != null)
        failure = AssembleStep.Fix(
          ctx,
          player,
          block,
          code,
          local,
          face,
          pick,
          out _
        );
      if (failure != null)
        throw new StepFailure(
          $"the player could not fix {block.Code} at {FailureDetail.Cell(local)}: {failure}.",
          Suspect.Mod
        );
      cells = [local];
      player.RaisePlacedInBeltPath(ctx.Setup.Absolute(local));
    } else if (ctx.Player is { Hand: { } hand } joined) {
      cells = Room(ctx, block, local);
      var play = new HandPlay(hand, joined, ctx);
      foreach (bool wait in PutByHand(ctx, joined, play, block, local))
        yield return wait;
      if (play.Unable is { } unable) {
        ctx.NotByHand(step, label, unable);
        cells = Put(ctx, block, code, local);
        joined.RaisePlacedInBeltPath(ctx.Setup.Absolute(local));
      } else {
        PackLedger.DrawBlock(ctx, code, local, local.ToString(), local);
        foreach (BlockPos cell in cells)
          ctx.Placed.Add(cell.Copy());
        ctx.Touched.Add(local.Copy());
      }
    } else {
      cells = Put(ctx, block, code, local);
      ctx.Player?.RaisePlacedInBeltPath(ctx.Setup.Absolute(local));
    }
    if (step.Id != null)
      ctx.Setup.Place(
        step.Id,
        new SetupPlacement(local.Copy(), cells, ctx.Setup.FrameAt(local))
      );
    if (o["tree"] is JObject tree)
      SetStep.WriteTree(ctx, local, tree);
    report.Value = $"{block.Code} at plot {FailureDetail.Cell(local)}";
    if (o["complete"] != null)
      foreach (
        bool wait in CompleteStep.Complete(
          ctx,
          local,
          o["complete"],
          o["materials"],
          report,
          (string?)o["refit"]
        )
      )
        yield return wait;
  }
}

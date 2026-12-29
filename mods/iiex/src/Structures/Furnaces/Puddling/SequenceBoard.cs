using System.Collections.Generic;
using System.Text;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>One step of a furnace's operating sequence as its board reads it.</summary>
/// <param name="StepKey">Lang key of the step's words.</param>
/// <param name="ToolKey">Lang key of the tool or hand the step takes, read on the marked step only; null for a step
/// that wants no hand.</param>
/// <param name="ConditionKey">Lang key of the whole line saying what the step waits on, read under the marked step
/// only; null for a step with none.</param>
public sealed record BoardStep(
  string StepKey,
  string? ToolKey,
  string? ConditionKey = null
);

/// <summary>A furnace board's block-info lines: a title, then the operating sequence one step a line, the step under
/// way marked and its tool named.</summary>
public static class SequenceBoard {
  /// <summary>Appends <paramref name="titleKey"/>'s line and one line per step of <paramref name="steps"/> to
  /// <paramref name="sb"/>.</summary>
  /// <param name="sb">The block info being written.</param>
  /// <param name="titleKey">Lang key of the board's title line.</param>
  /// <param name="steps">The sequence, in the order it is worked.</param>
  /// <param name="current">Index into <paramref name="steps"/> of the step under way; no line is marked when it is
  /// outside the list.</param>
  public static void Append(
    StringBuilder sb,
    string titleKey,
    IReadOnlyList<BoardStep> steps,
    int current
  ) {
    sb.AppendLine(Lang.Get(titleKey));
    for (int i = 0; i < steps.Count; i++) {
      BoardStep step = steps[i];
      bool marked = i == current;
      sb.Append(
          Lang.Get(
            marked ? IiexLang.SequenceboardCurrent : IiexLang.SequenceboardStep
          )
        )
        .Append(Lang.Get(step.StepKey));
      if (marked && step.ToolKey != null)
        sb.Append(Lang.Get(IiexLang.SequenceboardTool))
          .Append(Lang.Get(step.ToolKey));
      sb.AppendLine();
      if (marked && step.ConditionKey != null)
        sb.AppendLine(Lang.Get(step.ConditionKey));
    }
  }
}

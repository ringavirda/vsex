using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using Vintagestory.API.Common;

namespace ExpandedLib.Industry.Benches;

/// <summary>Which job a stroke bench does on a piece.</summary>
public static class StrokeJobs {
  /// <summary>The job of <paramref name="machine"/> for a piece, a staged job before a whole-item one and the first
  /// in load order among equals.</summary>
  /// <param name="registry">The registry that holds the jobs.</param>
  /// <param name="machine">The machine key, with its domain.</param>
  /// <param name="tool">The tool or die the bench holds, null for none. A job that names a tool
  /// (<see cref="JobNeeds.Tool"/>) is passed over unless this is one; a job that names none ignores it.</param>
  /// <param name="input">Item code of the piece; null gives no job.</param>
  /// <param name="stage">The piece's gauge in voxels, null for a whole item.</param>
  /// <param name="family">The roll set branch the piece is on, or null.</param>
  /// <returns>The job, or null when the machine has none.</returns>
  public static StrokeJob? For(
    JobRegistry registry,
    string? machine,
    ItemStack? tool,
    string? input,
    float? stage,
    string? family
  ) {
    if (input == null)
      return null;
    IReadOnlyList<Job> held = registry.ToolOf(tool);
    StrokeJob[] jobs =
    [
      .. registry
        .JobsOf(machine)
        .Where(j => j.Needs.Tool == null || held.Contains(j))
        .Select(StrokeJob.Of)
        .Where(j => j.Matches(input, stage, family)),
    ];
    return jobs.FirstOrDefault(j => j.Stage != null) ?? jobs.FirstOrDefault();
  }
}

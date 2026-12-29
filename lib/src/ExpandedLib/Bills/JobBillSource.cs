using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace ExpandedLib.Bills;

/// <summary>The jobs of the shared job format as edges, at the machine: inputs consumed, tools and <c>needs.tool</c>
/// kept, byproducts credited, and the machine's first block kept where <see cref="IJobWorkSchema.BillsMachine"/>. A tool
/// wildcard gives one edge a match, in code order; a domain's edges come in id order. The machine tools bill their own
/// cuts, listed first, and jobs of a schema whose <see cref="IJobWorkSchema.PrintsJobs"/> is false come last.</summary>
/// <param name="jobs">The jobs read; <see cref="JobRegistry.Shared"/> when null.</param>
/// <param name="sequences">The craft sequences a hand-step job is filed in; the shared registry when null.</param>
internal sealed class JobBillSource(
  JobRegistry? jobs = null,
  CraftSequenceRegistry? sequences = null
) : IBillSource {
  /// <summary>The <see cref="BillEdge.Source"/> of a job's edge.</summary>
  internal const string Source = "job";

  public IEnumerable<BillEdge> Edges(IWorldAccessor world) {
    JobRegistry registry = jobs ?? JobRegistry.Shared;
    foreach (IJobWorkWords words in JobWorkWords.Of(registry))
      foreach (BillEdge edge in words.Bills(registry, world))
        yield return edge;
    foreach (
      Job job in registry
        .Jobs.GroupBy(j => new AssetLocation(j.Id).Domain)
        .SelectMany(d => d.OrderBy(j => j.Id, System.StringComparer.Ordinal))
        .OrderBy(j =>
          registry.Schema(registry.Machine(j.Machine)?.Work)?.PrintsJobs
          == false
        )
    ) {
      if (
        registry.Schema(registry.Machine(job.Machine)?.Work)?.BillsJobs == false
      )
        continue;
      ResolvedJob resolved = registry.Resolved(job, world);
      foreach (string? tool in Tools(job.Needs.Tool, world))
        if (Edge(resolved, tool) is { } edge)
          yield return edge;
    }
  }

  // A job without a tool has the one null.
  private static IEnumerable<string?> Tools(string? tool, IWorldAccessor world) {
    if (string.IsNullOrEmpty(tool))
      return [null];
    var code = new AssetLocation(tool);
    return !tool.Contains('*')
      ? [code.ToString()]
      : world
        .Collectibles.Where(c =>
          c?.Code != null && WildcardUtil.Match(code, c.Code)
        )
        .Select(c => c.Code.ToString())
        .Order(System.StringComparer.Ordinal);
  }

  /// <summary>The edge of one job worked with <paramref name="tool"/>, null for none; null when its part resolves to
  /// nothing, or is a <c>game:</c> code made by hand steps.</summary>
  internal BillEdge? Edge(ResolvedJob job, string? tool = null) {
    JobRegistry registry = jobs ?? JobRegistry.Shared;
    JobMachine? machine = registry.Machine(job.Job.Machine);
    if (
      job.Output.ResolvedItemStack is not { } made
      || (
        made.Collectible.Code.Domain == "game"
        && machine?.Work == CraftStepsWork.SchemaId
      )
    )
      return null;
    CraftSequence? sequence = (
      sequences ?? CraftSequenceRegistry.Shared
    ).Sequence(job.Job.Machine, job.Job.Id);
    BillDepartment department =
      machine != null
      && System.Enum.TryParse(
        machine.Department,
        true,
        out BillDepartment named
      )
        ? named
        : BillDepartment.Bench;
    List<BillInput> inputs = GridBillSource.Inputs(job.Inputs);
    if (machine != null && registry.Schema(machine.Work)?.BillsMachine == true)
      GridBillSource.Keep(inputs, machine.Blocks[0]);
    if (tool != null)
      GridBillSource.Keep(inputs, tool);
    foreach (CraftStep step in sequence?.Steps ?? [])
      foreach (string? held in new[] { step.Tool, step.Offhand })
        if (!string.IsNullOrEmpty(held))
          GridBillSource.Keep(inputs, held);
    return new BillEdge(
      made.Collectible.Code.ToString(),
      made.StackSize,
      department,
      [
        .. inputs
          .GroupBy(i => (i.Code, i.Use))
          .Select(g => g.First() with { Quantity = g.Sum(i => i.Quantity) }),
      ],
      [
        .. job.Job.Byproducts.Select(b => new BillInput(
          new AssetLocation(b.Code).ToString(),
          b.Quantity
        )),
      ],
      job.Job.Machine,
      Source,
      Sequence: sequence,
      Job: job.Job.Id
    );
  }
}

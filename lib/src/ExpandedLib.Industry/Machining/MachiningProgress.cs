using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using Vintagestory.API.Common;

namespace ExpandedLib.Industry.Machining;

// One job of a machine tool: its stacks resolved in a world, and its cut with no figures filled in.
internal sealed record MachineJob(ResolvedJob Job, MachiningJob Cut);

/// <summary>Finds the job a part cut piece was on.</summary>
internal static class MachiningProgress {
  // The tool kind a machine key declares; null for an undeclared key or a machine that is no tool.
  internal static MachineKind? KindOf(JobRegistry jobs, string? machine) =>
    jobs.Schema(MachiningWork.SchemaId) is MachiningWork work
    && jobs.Machine(machine) is { } declared
      ? work.KindFor(declared)
      : null;

  // The machine tool a block is one of; null for none.
  internal static JobMachine? MachineOf(JobRegistry jobs, Block? block) =>
    block is null
      ? null
      : jobs.Machines.FirstOrDefault(m =>
        m.Work == MachiningWork.SchemaId && m.IsWorkedBy(block)
      );

  // The jobs of one kind whose step it does, in load order.
  internal static IEnumerable<MachineJob> JobsOf(
    JobRegistry jobs,
    MachineKind kind,
    IWorldAccessor world
  ) =>
    jobs.Schema(MachiningWork.SchemaId) is MachiningWork work
      ? work.PairsOf(jobs, kind.Code)
        .Where(p => kind.StepOf(p.Cut.Step) is not null)
        .Select(p => new MachineJob(jobs.Resolved(p.Job, world), p.Cut))
      : [];

  // Every machine tool's jobs.
  internal static IEnumerable<MachineJob> AllJobs(
    JobRegistry jobs,
    IWorldAccessor world
  ) =>
    jobs.Machines.SelectMany(m =>
      KindOf(jobs, m.Key) is { } kind ? JobsOf(jobs, kind, world) : []
    );

  /// <summary>The job the piece's route names. A job's id or alias names it; a <c>machine:</c> route names the job of
  /// that machine on its step that takes the piece, told apart from others by the diagram the piece carries.</summary>
  /// <returns>Null for no route, a route that names no machine job, a job that does not take the piece, or several jobs
  /// that the diagram does not choose between.</returns>
  internal static MachineJob? JobOf(
    ItemStack piece,
    JobRegistry jobs,
    IWorldAccessor world
  ) {
    string? route = WorkProgress.Route(piece.Attributes);
    if (
      WorkProgress.TryParseMachine(route, out string machine, out string step)
    ) {
      if (KindOf(jobs, machine) is not { } kind)
        return null;
      List<MachineJob> fit =
      [
        .. JobsOf(jobs, kind, world)
          .Where(j => Same(j.Cut.Step, step) && j.Job.Takes(piece)),
      ];
      if (fit.Count <= 1)
        return fit.FirstOrDefault();
      string? diagram = piece.Attributes.GetString(WorkProgress.FixtureKey);
      return fit.FirstOrDefault(j => Same(j.Cut.Fixture, diagram));
    }
    return jobs.Find(route) is { } job && KindOf(jobs, job.Machine) is { } tool
      ? JobsOf(jobs, tool, world)
        .FirstOrDefault(j =>
          ReferenceEquals(j.Job.Job, job) && j.Job.Takes(piece)
        )
      : null;
  }

  private static bool Same(string? a, string? b) =>
    a is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

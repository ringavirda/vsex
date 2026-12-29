using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace ExpandedLib.Catalogues;

/// <summary>Why a job was refused.</summary>
/// <param name="Job">The job.</param>
/// <param name="Field">The field at fault, as a path from the file's root.</param>
/// <param name="Text">What is wrong with it.</param>
public sealed record JobProblem(Job Job, string Field, string Text);

/// <summary>
/// Every machine's jobs and the machines that declare them, merged across mods: the first declaration of an id or a
/// machine stands. Filled by <see cref="JobLoader"/>; read by machines, the handbook and the progress text.
/// </summary>
public sealed class JobRegistry {
  /// <summary>The registry the game's world uses.</summary>
  public static JobRegistry Shared { get; } = new();

  /// <summary>Code that adds jobs after the files load, run by <see cref="JobLoader.Load(ICoreAPI)"/> once the
  /// registry is refilled.</summary>
  public static CatalogueContributors Contributors { get; } = new();

  private readonly Dictionary<string, JobMachine> _machines = new(
    StringComparer.OrdinalIgnoreCase
  );
  private readonly Dictionary<string, IJobWorkSchema> _schemas = new(
    StringComparer.OrdinalIgnoreCase
  );
  private readonly RegistryOwners _schemaOwners = new(
    "JobRegistry schemas",
    StringComparer.OrdinalIgnoreCase
  );
  private readonly List<Job> _jobs = [];
  private readonly Dictionary<string, Job> _byKey = new(
    StringComparer.OrdinalIgnoreCase
  );
  private readonly object _resolveLock = new();
  private readonly ConditionalWeakTable<
    IWorldAccessor,
    Dictionary<Job, ResolvedJob>
  > _resolved = new();

  /// <summary>A registry with the library's own work schemas.</summary>
  public JobRegistry() => DefineSchema(new CraftStepsWork());

  // Judges of what was loaded, run by JobLoader.Load(api) once every contributor has added to Shared.
  internal static CatalogueContributors Checks { get; } = new();

  /// <summary>Empties <see cref="Shared"/> and drops every contributor; run when a world starts loading.</summary>
  internal static void ResetForWorld() {
    Shared.Clear();
    Contributors.Clear();
    Checks.Clear();
  }

  /// <summary>Adds a work schema; a second one under an id already held replaces it, and another instance from
  /// another mod logs a Warning. A replacement is handed the jobs already accepted, before it takes the place: a
  /// singleplayer client's mods define theirs over the ones the server has filled.</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  public void DefineSchema(IJobWorkSchema schema) {
    _schemaOwners.Take(
      schema.Id,
      RegistryOwners.NameOf(Assembly.GetCallingAssembly()),
      _schemas.TryGetValue(schema.Id, out IJobWorkSchema? held)
        && ReferenceEquals(held, schema)
    );
    Put(schema);
  }

  private void Put(IJobWorkSchema schema) {
    foreach (JobMachine machine in _machines.Values)
      if (
        string.Equals(
          machine.Work,
          schema.Id,
          StringComparison.OrdinalIgnoreCase
        ) && JobsOf(machine.Key) is { Count: > 0 } jobs
      )
        schema.Accept(machine, jobs);
    _schemas[schema.Id] = schema;
  }

  /// <summary>Puts <paramref name="schema"/> in place of the one under its id and logs nothing, so a test can file
  /// into its own sequence registry. The mod whose class it is counts as its registrant.</summary>
  internal void ReplaceSchema(IJobWorkSchema schema) {
    _schemaOwners.Replace(
      schema.Id,
      RegistryOwners.NameOf(schema.GetType().Assembly)
    );
    Put(schema);
  }

  /// <summary>The schema under <paramref name="id"/>; null for none.</summary>
  public IJobWorkSchema? Schema(string? id) =>
    id != null && _schemas.TryGetValue(id, out IJobWorkSchema? schema)
      ? schema
      : null;

  /// <summary>Every declared machine, in load order.</summary>
  public IReadOnlyCollection<JobMachine> Machines => _machines.Values;

  /// <summary>The machine under <paramref name="key"/>; null for none.</summary>
  public JobMachine? Machine(string? key) =>
    key != null && _machines.TryGetValue(key, out JobMachine? machine)
      ? machine
      : null;

  /// <summary>Goes up on every <see cref="Contribute"/> and <see cref="Clear"/>, so a caller that keeps what it
  /// looked up knows to look again.</summary>
  public int Revision { get; private set; }

  /// <summary>Every accepted job, in load order.</summary>
  public IReadOnlyList<Job> Jobs => _jobs;

  /// <summary>The jobs of one machine, in load order; empty for an unknown machine.</summary>
  public IReadOnlyList<Job> JobsOf(string? machine) =>
    [
      .. _jobs.Where(j =>
        string.Equals(j.Machine, machine, StringComparison.OrdinalIgnoreCase)
      ),
    ];

  /// <summary>The job whose id or alias is <paramref name="key"/>; null for none.</summary>
  public Job? Find(string? key) =>
    key != null && _byKey.TryGetValue(key, out Job? job) ? job : null;

  /// <summary>The jobs that a block works, across every machine it is.</summary>
  public IReadOnlyList<Job> WorkedBy(CollectibleObject? block) =>
    [
      .. _machines
        .Values.Where(m => m.IsWorkedBy(block))
        .SelectMany(m => JobsOf(m.Key)),
    ];

  /// <summary>The jobs whose <see cref="JobNeeds.Tool"/> matches <paramref name="stack"/>, across every machine, in
  /// load order; empty for a null stack.</summary>
  public IReadOnlyList<Job> ToolOf(ItemStack? stack) =>
    stack?.Collectible?.Code is not { } code
      ? []
      :
      [
        .. _jobs.Where(j =>
          j.Needs.Tool is { } tool
          && WildcardUtil.Match(new AssetLocation(tool), code)
        ),
      ];

  /// <summary>Declares a machine. Returns why it is refused, else null: its key is already held, or its work schema,
  /// when defined by now, refuses its data.</summary>
  public string? DefineMachine(JobMachine machine) {
    if (_machines.ContainsKey(machine.Key))
      return $"machine '{machine.Key}' is already declared; the first declaration stands";
    if (Schema(machine.Work) is { } schema)
      try {
        if (!schema.CheckMachine(machine, out string? field, out string? error))
          return $"{field ?? "data"}: {error ?? "refused"}";
      } catch (Exception thrown) {
        return $"data: {Threw(schema, thrown)}";
      }
    _machines[machine.Key] = machine;
    return null;
  }

  /// <summary>
  /// Adds jobs, then hands all the accepted jobs of each machine that gained one to its work schema. A job is refused when its machine is not
  /// declared, its seat or output seat is not one the machine offers, it holds a field the machine's schema does not read, its work
  /// fails that schema, or its id or an alias is already held.
  /// </summary>
  /// <remarks>A job the shipped release withholds (<see cref="ExDefinitions.BuildRecipeAssets"/>) is left out without
  /// a problem, and a wildcard input loses its withheld <c>allowedVariants</c>.</remarks>
  /// <returns>One problem per refused job.</returns>
  public IReadOnlyList<JobProblem> Contribute(IEnumerable<Job> jobs) {
    var problems = new List<JobProblem>();
    var accepted = new List<Job>();
    foreach (Job offered in jobs) {
      if (Shipped(offered) is not { } job)
        continue;
      if (Problem(job) is { } problem) {
        problems.Add(problem);
        continue;
      }
      _jobs.Add(job);
      _byKey[job.Id] = job;
      foreach (string alias in job.Aliases)
        _byKey[alias] = job;
      accepted.Add(job);
    }
    foreach (
      IGrouping<string, Job> group in accepted.GroupBy(
        j => j.Machine,
        StringComparer.OrdinalIgnoreCase
      )
    )
      if (
        Machine(group.Key) is { } machine
        && Schema(machine.Work) is { } schema
      )
        schema.Accept(machine, JobsOf(machine.Key));
    lock (_resolveLock)
      _resolved.Clear();
    Revision++;
    return problems;
  }

  // The job as the shipped release has it: null when a stack, its tool or a step's tool names only
  // withheld codes; the same instance when nothing is narrowed.
  internal static Job? Shipped(Job job) {
    if (
      new[] { job.Needs.Tool }
        .Concat(CraftStepsWork.Tools(job))
        .Any(t => t != null && ExDefinitions.Withholds(t, null))
    )
      return null;
    JobStack[] inputs = [.. job.Inputs];
    bool narrowed = false;
    for (int i = 0; i < inputs.Length; i++) {
      if (inputs[i].IsMetal)
        continue;
      List<string>? allowed = inputs[i].AllowedVariants?.ToList();
      if (ExDefinitions.Withholds(inputs[i].Code, allowed))
        return null;
      if (allowed?.Count < inputs[i].AllowedVariants?.Length) {
        inputs[i] = inputs[i] with { AllowedVariants = [.. allowed] };
        narrowed = true;
      }
    }
    if (
      job
        .Outputs.Concat(job.Byproducts)
        .Any(s => !s.IsMetal && ExDefinitions.Withholds(s.Code, null))
    )
      return null;
    return narrowed ? job with { Inputs = inputs } : job;
  }

  private static string Threw(IJobWorkSchema schema, Exception thrown) =>
    $"work schema '{schema.Id}' could not check it: {thrown.Message}";

  private JobProblem? Problem(Job job) {
    if (Machine(job.Machine) is not { } machine) {
      string known = NameHints.DidYouMean(
        job.Machine,
        _machines.Values.Select(m => m.Key)
      );
      return new(
        job,
        "machine",
        job.Machine.Contains(':')
          ? $"no config/jobmachines file declares '{job.Machine}'{known}"
          : $"'{job.Machine}' names no domain{known}"
      );
    }
    JobShow show = job.Show;
    foreach (
      (string at, string? seat) in new[]
      {
        ("show.seat", show.Seat),
        ("show.outputSeat", show.OutputSeat),
      }
    )
      if (seat != null && !machine.Seats.ContainsKey(seat))
        return new(
          job,
          at,
          $"'{seat}' is not one {machine.Key} offers ({string.Join(", ", machine.Seats.Keys)}){NameHints.DidYouMean(seat, machine.Seats.Keys)}"
        );
    if (Schema(machine.Work) is not { } schema)
      return new(
        job,
        "machine",
        $"{machine.Key} names work schema '{machine.Work}', which is not defined ({string.Join(", ", _schemas.Keys)}){NameHints.DidYouMean(machine.Work, _schemas.Keys)}"
      );
    if (Held(job).FirstOrDefault(f => !schema.Reads.Contains(f)) is { } unread)
      return new(
        job,
        unread,
        $"{machine.Key} does not read it; it reads {string.Join(", ", schema.Reads)}"
      );
    try {
      if (!schema.Check(job, machine, out string? field, out string? error))
        return new(job, field ?? "work", error ?? "refused");
    } catch (Exception thrown) {
      return new(job, "work", Threw(schema, thrown));
    }
    if (
      ((string[])[job.Id, .. job.Aliases]).FirstOrDefault(_byKey.ContainsKey) is { } taken
    )
      return new(
        job,
        taken == job.Id ? "id" : "aliases",
        $"'{taken}' already names job {_byKey[taken].Id}; the first declaration stands"
      );
    return null;
  }

  // The optional envelope fields the job sets, by the names IJobWorkSchema.Reads uses.
  private static IEnumerable<string> Held(Job job) {
    (string Field, bool Set)[] fields =
    [
      ("show.seat", job.Show.Seat != null),
      ("show.pose", job.Show.Pose != null),
      ("show.turned", job.Show.Turned),
      (
        "show.boxes",
        job.Show.BlankBoxes != null || job.Show.OutputBoxes != null
      ),
      ("show.help", job.Show.Help != null),
      ("show.carrier", job.Show.Carrier != null),
      ("show.clip", job.Show.Clip != null),
      ("show.stroke", job.Show.Stroke != null),
      ("show.tooling", job.Show.Tooling != null),
      ("show.filling", job.Show.Filling != null),
      ("show.outputSeat", job.Show.OutputSeat != null),
      ("show.outputTurn", job.Show.OutputTurn != null),
      ("needs.tool", job.Needs.Tool != null),
      ("needs.tier", job.Needs.Tier != 0),
      ("needs.torque", job.Needs.Torque != 0f),
      ("needs.temperature", job.Needs.Temperature != 0f),
    ];
    return fields.Where(f => f.Set).Select(f => f.Field);
  }

  /// <summary>A job's stacks resolved against <paramref name="world"/>, cached per world.</summary>
  public ResolvedJob Resolved(Job job, IWorldAccessor world) {
    lock (_resolveLock) {
      Dictionary<Job, ResolvedJob> held = _resolved.GetValue(world, _ => []);
      if (!held.TryGetValue(job, out ResolvedJob? resolved))
        held[job] = resolved = ResolvedJob.Resolve(job, world);
      return resolved;
    }
  }

  /// <summary>The jobs of <paramref name="machine"/> whose worked piece <paramref name="piece"/> can be.</summary>
  public IReadOnlyList<ResolvedJob> Taking(
    string machine,
    ItemStack? piece,
    IWorldAccessor world
  ) =>
    piece?.Collectible == null
      ? []
      :
      [
        .. JobsOf(machine)
          .Select(j => Resolved(j, world))
          .Where(r => r.Takes(piece)),
      ];

  /// <summary>Empties the registry; the work schemas stay.</summary>
  public void Clear() {
    _machines.Clear();
    _jobs.Clear();
    _byKey.Clear();
    lock (_resolveLock)
      _resolved.Clear();
    Revision++;
  }
}

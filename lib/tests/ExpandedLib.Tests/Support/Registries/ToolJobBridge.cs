using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Numerics;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Tests.Machining;

/// <summary>A test double's job registry, made from a machine kind and the cuts contributed for it: the kind becomes a
/// job machine under its code, each cut a job. An item's mount gives the seat, else the step's anchor does.</summary>
internal sealed class ToolJobBridge {
  private (MachineKind, TestCuts, int, IWorldAccessor?) _key;
  private JobRegistry? _made;

  /// <summary>The loaded kind under <paramref name="code"/>, with its mounts.</summary>
  public static MachineKind Shipped(string code) =>
    TestKinds.TryGet(code, out MachineKind? kind)
      ? kind
      : throw new InvalidOperationException($"no machine kind {code}");

  /// <summary>The shipped cuts that take or make one of <paramref name="pieces"/>.</summary>
  public static MachiningJob[] ShippedCuts(params string[] pieces) =>
    [
      .. TestCuts.Shipped.All.Where(j =>
        pieces.Contains(j.Input, StringComparer.OrdinalIgnoreCase)
        || pieces.Contains(j.Output, StringComparer.OrdinalIgnoreCase)
      ),
    ];

  /// <summary>Registers in <paramref name="world"/> each item the cuts name that it has no item or block for, as a
  /// job whose codes do not resolve is not listed.</summary>
  /// <param name="like">The world whose stacks <paramref name="world"/> is handed: an item registered takes the id it
  /// has there, as a stack matches by id, and its attributes, which a cut's removed mass may be read from.</param>
  public static void Stock(
    TestWorld world,
    IEnumerable<MachiningJob> cuts,
    TestWorld? like = null
  ) {
    foreach (MachiningJob cut in cuts)
      foreach (
        string code in cut
          .Byproducts.Select(b => b.Code)
          .Append(cut.Input)
          .Append(cut.Output)
          .Concat(cut.Fixture is { } fixture ? [fixture] : [])
      ) {
        var at = new AssetLocation(code);
        if (
          world.World.GetItem(at) is not null
          || world.World.GetBlock(at) is not null
        )
          continue;
        Item item = world.RegisterItem(code);
        if (like?.World.GetItem(at) is { } same) {
          item.ItemId = same.ItemId;
          item.Attributes = same.Attributes;
        }
      }
  }

  /// <summary>The registry for <paramref name="kind"/>, the same instance until the kind, the cuts or the world change.</summary>
  /// <param name="materials">Gains one material for each cut that declares its energy.</param>
  public JobRegistry Of(
    MachineKind? kind,
    TestCuts cuts,
    CuttingMaterialRegistry materials,
    IWorldAccessor? world
  ) {
    if (kind is null || kind.Steps.Count == 0)
      return new JobRegistry();
    var key = (kind, cuts, cuts.Revision, world);
    if (
      _made is not null
      && ReferenceEquals(_key.Item1, kind)
      && _key.Item2 == cuts
      && _key.Item3 == cuts.Revision
      && _key.Item4 == world
    )
      return _made;
    _key = key;
    return _made = Make(kind, cuts, materials, world);
  }

  private static JobRegistry Make(
    MachineKind kind,
    TestCuts cuts,
    CuttingMaterialRegistry materials,
    IWorldAccessor? world
  ) {
    var registry = new JobRegistry();
    registry.DefineSchema(new MachiningWork());
    if (registry.DefineMachine(Declare(kind)) is { } refused)
      throw new InvalidOperationException(refused);
    var jobs = new List<Job>();
    foreach (MachiningJob cut in cuts.All) {
      if (
        kind.StepOf(cut.Step) is not { } step
        || (
          cut.Machines.Count > 0
          && !cut.Machines.Contains(kind.Code, StringComparer.OrdinalIgnoreCase)
        )
      )
        continue;
      jobs.Add(
        Convert(kind, step, cut, $"test:job{jobs.Count}", materials, world)
      );
    }
    if (registry.Contribute(jobs) is [var problem, ..])
      throw new InvalidOperationException(
        $"{problem.Job.Id}: {problem.Field}: {problem.Text}"
      );
    return registry;
  }

  private static JobMachine Declare(MachineKind kind) {
    var steps = new JObject();
    foreach (MachineKindStep step in kind.Steps) {
      var held = new JObject {
        ["motion"] =
          step.Motion == CutMotion.Rotary ? "rotary" : "reciprocating",
        ["power"] = step.Power,
        ["tooling"] = step.Tooling,
      };
      if (step.Envelope is { } envelope)
        held["envelope"] = new JObject {
          ["across"] = envelope.Across,
          ["length"] = envelope.Length,
        };
      steps[step.Step] = held;
    }
    var data = new JObject {
      ["ratedSpeed"] = kind.RatedSpeed,
      ["standing"] = kind.StandingNm,
      ["feed"] = kind.Feed == MachineFeed.Self ? "self" : "held",
      ["steps"] = steps,
    };
    data["stroke"] = new JObject {
      ["turns"] = kind.Stroke.Turns,
      ["index"] = kind.Stroke.Index,
    };
    if (kind.PieceControl is { } control)
      data["pieceControl"] = control;
    if (kind.Spindle is { } spindle)
      data["spindle"] = new JObject {
        ["axis"] = spindle.Axis.ToString(),
        ["through"] = new JArray(Triple(spindle.Through)),
        ["degPerSecond"] = spindle.DegreesPerSecond,
      };
    return new JobMachine(
      kind.Code,
      "test:name",
      "test:action",
      JobRegistry.Shared.Machine(kind.Code)?.Blocks ?? ["test:*"],
      MachiningWork.SchemaId,
      "machining",
      kind.Anchors.ToDictionary(
        a => a.Name,
        a => {
          JobSeat? shipped = JobRegistry
            .Shared.Machine(kind.Code)
            ?.Seats.GetValueOrDefault(a.Name);
          return new JobSeat(
            Triple(a.Origin),
            Triple(a.Rotation),
            Parent: a.Parent,
            Scale: a.Scale,
            Centres: shipped?.Centres ?? false,
            Hides: shipped?.Hides,
            EvenAlong: a.EvenAlong
          );
        }
      ),
      [],
      new JsonObject(data)
    );
  }

  private static Job Convert(
    MachineKind kind,
    MachineKindStep step,
    MachiningJob cut,
    string id,
    CuttingMaterialRegistry materials,
    IWorldAccessor? world
  ) {
    var work = new JObject { ["step"] = cut.Step, ["wear"] = cut.Wear };
    float? removed = cut.Removed;
    string? material = cut.Material;
    if (cut.Energy is { } energy) {
      removed ??= cut.RemovedKg > 0f ? cut.RemovedKg : 1f;
      material = Material(materials, energy / removed.Value);
    }
    if (material is not null)
      work["material"] = material;
    if (removed is { } kg)
      work["removed"] = kg;
    if (cut.Fixture is { } diagram)
      work["diagram"] = diagram;
    if (cut.Length is { } length)
      work["length"] = length;
    if (cut.Across is { } across)
      work["across"] = across;
    if (cut.Strokes is { } strokes)
      work["strokes"] = strokes;
    if (cut.Teeth is { } teeth)
      work["teeth"] = teeth;
    if (cut.TurnAt is { } turnAt)
      work["turnAt"] = turnAt;
    if (cut.Cuts.Count > 0)
      work["cuts"] = new JArray(
        cut.Cuts.Select(c => new JArray(c.From, c.To, c.Radius))
      );

    JobShow? shipped = JobRegistry
      .Shared.JobsOf(kind.Code)
      .FirstOrDefault(j => cut.Clip != null && j.Show.Clip == cut.Clip)
      ?.Show;
    MachineMount? held = MountOf(kind, cut.Input);
    MachineMount? made = MountOf(kind, cut.Output);
    var show = new JobShow(
      Seat: held?.Anchor ?? step.Anchor,
      BlankBoxes: Boxes(kind, held),
      OutputBoxes: Boxes(kind, made),
      Carrier: held?.Carrier,
      Clip: cut.Clip,
      Stroke: shipped?.Stroke,
      Tooling: shipped?.Tooling,
      OutputSeat: made?.Anchor,
      OutputTurn: made is { Rotation: var turn } && turn != Vector3.Zero
        ? Triple(turn)
        : null,
      Hide: shipped?.Hide
    );
    return new Job(
      id,
      kind.Code,
      [Stack(cut.Input, 1, world)],
      [Stack(cut.Output, cut.Count, world)],
      [.. cut.Byproducts.Select(b => Stack(b.Code, b.Count, world))],
      new JobNeeds(Tier: cut.MinTier),
      show,
      new JsonObject(work),
      []
    );
  }

  private static JobStack Stack(
    string code,
    int count,
    IWorldAccessor? world
  ) =>
    new(
      world?.GetBlock(new AssetLocation(code)) is null ? "item" : "block",
      code,
      count
    );

  private static MachineMount? MountOf(MachineKind kind, string item) =>
    kind.Mounts.FirstOrDefault(m =>
      string.Equals(m.Item, item, StringComparison.OrdinalIgnoreCase)
    );

  private static float[][]? Boxes(MachineKind kind, MachineMount? mount) {
    if (mount?.Box is not { } box)
      return null;
    Vector3 at = kind.Anchors.First(a => a.Name == mount.Anchor).Origin;
    return
    [
      [
        at.X + box.X1,
        at.Y + box.Y1,
        at.Z + box.Z1,
        at.X + box.X2,
        at.Y + box.Y2,
        at.Z + box.Z2,
      ],
    ];
  }

  private static float[] Triple(Vector3 v) => [v.X, v.Y, v.Z];

  // One material a figure, both motions alike.
  private static string Material(
    CuttingMaterialRegistry materials,
    float joulesPerKg
  ) {
    string code =
      "test-"
      + joulesPerKg
        .ToString("R", CultureInfo.InvariantCulture)
        .ToLowerInvariant();
    var file = new JObject {
      ["schema"] = 1,
      ["materials"] = new JArray(
        new JObject {
          ["code"] = code,
          ["density"] = 7200,
          ["energy"] = new JObject {
            ["rotary"] = joulesPerKg,
            ["reciprocating"] = joulesPerKg,
          },
        }
      ),
    };
    if (
      !CuttingMaterialSet.TryParse(
        new JsonObject(file),
        out CuttingMaterialSet? set,
        out string? error
      )
    )
      throw new InvalidOperationException(error);
    materials.Contribute(set!);
    return code;
  }
}

/// <summary>Cuts a test machine works, in the order given.</summary>
internal sealed class TestCuts {
  // Machines that share a cut are listed first to last by which one's figures stand.
  private static readonly string[] First =
  [
    "iiex:lathe",
    "iiex:shaper",
    "iiex:drillpress",
  ];

  private static TestCuts? _shipped;
  private static int _shippedAt = -1;

  private readonly List<MachiningJob> _cuts = [];

  /// <summary>The loaded jobs of every machine tool as cuts, one for each step, input, output and diagram, naming
  /// every machine that works it; the same instance until the job registry changes.</summary>
  public static TestCuts Shipped {
    get {
      JobRegistry jobs = JobRegistry.Shared;
      if (_shipped is not null && _shippedAt == jobs.Revision)
        return _shipped;
      var work = (MachiningWork)jobs.Schema(MachiningWork.SchemaId)!;
      var made = new TestCuts();
      made._cuts.AddRange(
        jobs.Machines.OrderBy(m => Rank(m.Key))
          .ThenBy(m => m.Key, StringComparer.Ordinal)
          .SelectMany(m => work.JobsOf(m.Key))
          .GroupBy(c => (c.Step, c.Input, c.Output, c.Fixture))
          .Select(g =>
            g.First() with {
              Machines = [.. g.SelectMany(c => c.Machines).Distinct()],
            }
          )
      );
      _shippedAt = jobs.Revision;
      return _shipped = made;
    }
  }

  public int Revision { get; private set; }

  public IReadOnlyList<MachiningJob> All => _cuts;

  public void Contribute(params MachiningJob[] cuts) {
    _cuts.AddRange(cuts);
    Revision++;
  }

  public void Clear() {
    _cuts.Clear();
    Revision++;
  }

  public IReadOnlyList<MachiningJob> Jobs(string step) =>
    [.. _cuts.Where(c => c.Step == step)];

  public IReadOnlyList<MachiningJob> JobsFor(string step, string input) =>
    [.. _cuts.Where(c => c.Matches(step, input))];

  public MachiningJob? Job(string step, string input, string? diagram = null) =>
    _cuts.FirstOrDefault(c =>
      c.Matches(step, input) && (c.Fixture is null || c.Fixture == diagram)
    );

  private static int Rank(string machine) =>
    Array.IndexOf(First, machine) is var at and >= 0 ? at : First.Length;
}

/// <summary>The loaded machine tools' kinds, each with a mount for every item its jobs seat.</summary>
internal static class TestKinds {
  private static List<MachineKind> _all = [];
  private static int _at = -1;

  public static IReadOnlyList<MachineKind> All {
    get {
      JobRegistry jobs = JobRegistry.Shared;
      if (_at == jobs.Revision)
        return _all;
      var work = (MachiningWork)jobs.Schema(MachiningWork.SchemaId)!;
      var made = new List<MachineKind>();
      foreach (JobMachine machine in jobs.Machines) {
        if (
          machine.Work != MachiningWork.SchemaId
          || work.KindFor(machine) is not { } kind
        )
          continue;
        made.Add(kind with { Mounts = Mounts(machine, jobs) });
      }
      _at = jobs.Revision;
      return _all = made;
    }
  }

  public static bool TryGet(
    string code,
    [NotNullWhen(true)] out MachineKind? kind
  ) {
    kind = All.FirstOrDefault(k => k.Code == code);
    return kind != null;
  }

  private static List<MachineMount> Mounts(JobMachine machine, JobRegistry jobs) {
    var mounts = new Dictionary<string, MachineMount>(
      StringComparer.OrdinalIgnoreCase
    );
    foreach (Job job in jobs.JobsOf(machine.Key)) {
      JobShow show = job.Show;
      Add(job.Piece.Code, show.Seat, show.Carrier, show.BlankBoxes, null);
      Add(
        job.Product.Code,
        show.OutputSeat ?? show.Seat,
        show.Carrier,
        show.OutputBoxes,
        show.OutputTurn
      );
    }
    return [.. mounts.Values];

    void Add(
      string item,
      string? seat,
      string? carrier,
      float[][]? boxes,
      float[]? turn
    ) {
      if (seat == null || mounts.ContainsKey(item))
        return;
      float[] at = machine.Seats[seat].Origin ?? [0f, 0f, 0f];
      mounts[item] = new MachineMount(item, seat, carrier) {
        Box = boxes is [var b, ..]
          ? new Cuboidf(
            b[0] - at[0],
            b[1] - at[1],
            b[2] - at[2],
            b[3] - at[0],
            b[4] - at[1],
            b[5] - at[2]
          )
          : null,
        Rotation =
          turn == null ? Vector3.Zero : new Vector3(turn[0], turn[1], turn[2]),
      };
    }
  }
}

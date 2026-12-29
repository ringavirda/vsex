using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Machining;

/// <summary>
/// The <c>machining</c> work schema: a machine tool is a machine whose seats are its anchors, and a job is one cut.
/// A machine's <see cref="JobMachine.Data"/> gives the figures of its <see cref="MachineKind"/>, its accepted jobs
/// become <see cref="MachiningJob"/>s.
/// </summary>
/// <remarks>
/// <para><c>data</c>: <c>ratedSpeed</c> (rad/s, above 0) and <c>steps</c> by name, each with <c>motion</c>
/// (<c>rotary</c> or <c>reciprocating</c>), <c>power</c> (W, above 0), <c>tooling</c> and optionally <c>envelope</c>
/// (<c>across</c>, <c>length</c> in voxels, above 0). Optional: <c>standing</c> (N m, default 0), <c>feed</c>
/// (<c>held</c>, the default, or <c>self</c>), <c>pieceControl</c>, <c>spindle</c> (<c>axis</c>, <c>through</c> in
/// voxels, <c>degPerSecond</c> above 0), <c>stroke</c> (as <see cref="MachineStroke"/>).</para>
/// <para><c>work</c>: <c>step</c>, and optionally <c>material</c>, <c>removed</c> (kg), <c>length</c> and
/// <c>across</c> (voxels), <c>cuts</c> (<c>[from, to, radius]</c>), <c>strokes</c> and <c>teeth</c> (whole, at least
/// 1), <c>turnAt</c> (above 0, under 1), <c>diagram</c> (held in the off hand) and <c>wear</c> (whole, default 1). A
/// job takes one item or block and gives one code; <c>needs.tier</c> is <see cref="MachiningJob.MinTier"/>.</para>
/// </remarks>
public sealed class MachiningWork
  : IJobWorkSchema,
    IJobWorldAudit,
    IJobWorkWords {
  /// <summary>The schema's <see cref="Id"/>.</summary>
  public const string SchemaId = "machining";

  private static readonly string[] DataKeys =
  [
    "ratedSpeed",
    "standing",
    "feed",
    "pieceControl",
    "spindle",
    "stroke",
    "steps",
  ];
  private static readonly string[] StrokeKeys = ["turns", "index"];
  private static readonly string[] SpindleKeys =
  [
    "axis",
    "through",
    "degPerSecond",
  ];
  private static readonly string[] StepKeys =
  [
    "motion",
    "power",
    "tooling",
    "envelope",
  ];
  private static readonly string[] EnvelopeKeys = ["across", "length"];
  private static readonly string[] WorkKeys =
  [
    "step",
    "material",
    "removed",
    "length",
    "across",
    "cuts",
    "strokes",
    "teeth",
    "turnAt",
    "diagram",
    "wear",
  ];

  private readonly Dictionary<string, MachineKind> _kinds = new(
    StringComparer.OrdinalIgnoreCase
  );
  private readonly Dictionary<string, (Job Job, MachiningJob Cut)[]> _jobs =
    new(StringComparer.OrdinalIgnoreCase);

  /// <inheritdoc />
  public string Id => SchemaId;

  /// <inheritdoc />
  public IReadOnlyList<string> Reads { get; } =
  [
    "needs.tier",
    "show.seat",
    "show.boxes",
    "show.help",
    "show.carrier",
    "show.clip",
    "show.stroke",
    "show.tooling",
    "show.outputSeat",
    "show.outputTurn",
  ];

  /// <summary>False: a cut's line says its step and its machine, not the words of a job.</summary>
  public bool PrintsJobs => false;

  /// <summary>False: a cut is billed once for each block of its machine, its byproducts as ways too.</summary>
  public bool BillsJobs => false;

  // The rank ProcessText gives the cuts goes by this source.
  private const string TextSource = "exlib:machining";

  /// <summary>The kind of a machine whose jobs were accepted; null for any other key, a machine with no accepted job
  /// included, whose kind <see cref="TryKind"/> builds.</summary>
  /// <param name="machine">A <see cref="JobMachine.Key"/>, any case.</param>
  public MachineKind? KindOf(string? machine) =>
    machine != null && _kinds.TryGetValue(machine, out MachineKind? kind)
      ? kind
      : null;

  /// <summary>The accepted jobs of a machine as cuts, in load order, without the later job of each pair
  /// <see cref="Clashes"/> names; empty for an unknown key.</summary>
  /// <param name="machine">A <see cref="JobMachine.Key"/>, any case.</param>
  public IReadOnlyList<MachiningJob> JobsOf(string? machine) =>
    machine != null && _jobs.TryGetValue(machine, out var jobs)
      ? [.. jobs.Select(j => j.Cut)]
      : [];

  // Each cut beside the job it was made from, without the pairs a cleared registry no longer holds.
  internal IEnumerable<(Job Job, MachiningJob Cut)> PairsOf(
    JobRegistry registry,
    string machine
  ) =>
    _jobs.TryGetValue(machine, out var jobs)
      ? jobs.Where(j => ReferenceEquals(registry.Find(j.Job.Id), j.Job))
      : [];

  private readonly ConditionalWeakTable<JobMachine, MachineKind?> _declared =
    new();

  // One instance a declaration, a machine with no job included; null for data that describes no machine tool.
  internal MachineKind? KindFor(JobMachine machine) =>
    _declared.GetValue(
      machine,
      m => TryKind(m, out MachineKind? kind, out _, out _) ? kind : null
    );

  /// <summary>Builds the kind a machining machine is.</summary>
  /// <param name="machine">A machine that names this schema.</param>
  /// <param name="kind">The kind, its <see cref="MachineKind.Code"/> the machine's key, an anchor for each seat and
  /// no <see cref="MachineKind.Mounts"/>; null when refused.</param>
  /// <param name="field">The field at fault, as a path from the file's root; null when it is accepted.</param>
  /// <param name="error">Why the machine is refused; null when it is accepted.</param>
  /// <returns>True when the machine's <see cref="JobMachine.Data"/> describes a machine tool.</returns>
  public static bool TryKind(
    JobMachine machine,
    [NotNullWhen(true)] out MachineKind? kind,
    out string? field,
    out string? error
  ) {
    kind = null;
    if (machine.Data?.Token is not JObject data) {
      (field, error) = ("data", "is missing; it holds the speed and the steps");
      return false;
    }
    (field, error) = DataFault(data);
    if (error != null)
      return false;
    MachineSpindle? spindle = null;
    if (data["spindle"] is JObject turn)
      spindle = new MachineSpindle(
        Enum.Parse<EnumAxis>((string)turn["axis"]!, ignoreCase: true),
        Vector(turn["through"]!.Select(n => (float)n).ToArray()),
        (float)turn["degPerSecond"]!
      );
    kind = new MachineKind(
      machine.Key,
      (float)data["ratedSpeed"]!,
      (float?)data["standing"] ?? 0f,
      [
        .. machine.Seats.Select(s => new MachineAnchor(
          s.Key,
          Vector(s.Value.Origin),
          Vector(s.Value.Rotation),
          s.Value.Scale
        )
        {
          Parent = s.Value.Parent,
          EvenAlong = s.Value.EvenAlong,
        }),
      ],
      [.. ((JObject)data["steps"]!).Properties().Select(Step)],
      Is(data["feed"], "self") ? MachineFeed.Self : MachineFeed.Held,
      Spindle: spindle
    ) {
      PieceControl = (string?)data["pieceControl"],
      Stroke = new MachineStroke(
        (float?)data["stroke"]?["turns"] ?? 1f,
        (float?)data["stroke"]?["index"] ?? 0f
      ),
    };
    return true;
  }

  private static MachineKindStep Step(JProperty step) {
    var held = (JObject)step.Value;
    return new MachineKindStep(
      step.Name,
      Is(held["motion"], "rotary") ? CutMotion.Rotary : CutMotion.Reciprocating,
      (float)held["power"]!,
      (string)held["tooling"]!,
      null,
      held["envelope"] is JObject envelope
        ? new MachineEnvelope(
          (float)envelope["across"]!,
          (float)envelope["length"]!
        )
        : null
    );
  }

  private static Vector3 Vector(float[]? v) =>
    v == null ? Vector3.Zero : new Vector3(v[0], v[1], v[2]);

  private static (string? Field, string? Error) DataFault(JObject data) {
    if (Unknown(data, DataKeys) is { } key)
      return (
        $"data.{key}",
        $"is not a key of 'data' ({string.Join(", ", DataKeys)})"
      );
    if (!Above0(data["ratedSpeed"]))
      return ("data.ratedSpeed", "is not a number above 0");
    if (
      data["standing"] is { } standing
      && !(JobLoader.Number(standing) && (float)standing >= 0f)
    )
      return ("data.standing", "is not a number of 0 or more");
    if (data["feed"] is { } feed && !Is(feed, "held") && !Is(feed, "self"))
      return ("data.feed", "is not held or self");
    if (data["pieceControl"] is { } control && Text(control) == null)
      return ("data.pieceControl", "is not a text");
    if (
      data["spindle"] is { } spindle
      && SpindleFault(spindle) is { Error: { } } bad
    )
      return bad;
    if (
      data["stroke"] is { } stroke
      && StrokeFault(stroke) is { Error: { } } wrong
    )
      return wrong;
    if (data["steps"] is not JObject { Count: > 0 } steps)
      return ("data.steps", "is not an object of at least one step");
    return steps
      .Properties()
      .Select(StepFault)
      .FirstOrDefault(f => f.Error != null);
  }

  private static (string? Field, string? Error) StrokeFault(JToken token) {
    if (token is not JObject stroke)
      return ("data.stroke", "is not an object");
    if (Unknown(stroke, StrokeKeys) is { } key)
      return (
        $"data.stroke.{key}",
        $"is not a key of 'stroke' ({string.Join(", ", StrokeKeys)})"
      );
    if (stroke["turns"] is { } turns && !Above0(turns))
      return ("data.stroke.turns", "is not a number above 0");
    if (
      stroke["index"] is { } index
      && !(JobLoader.Number(index) && (float)index is >= 0f and < 1f)
    )
      return ("data.stroke.index", "is not a number from 0 to under 1");
    return (null, null);
  }

  private static (string? Field, string? Error) SpindleFault(JToken token) {
    if (token is not JObject spindle)
      return ("data.spindle", "is not an object");
    if (Unknown(spindle, SpindleKeys) is { } key)
      return (
        $"data.spindle.{key}",
        $"is not a key of 'spindle' ({string.Join(", ", SpindleKeys)})"
      );
    if (
      !(
        Is(spindle["axis"], "x")
        || Is(spindle["axis"], "y")
        || Is(spindle["axis"], "z")
      )
    )
      return ("data.spindle.axis", "is not x, y or z");
    if (!Triple(spindle["through"]))
      return ("data.spindle.through", "is not three numbers");
    if (!Above0(spindle["degPerSecond"]))
      return ("data.spindle.degPerSecond", "is not a number above 0");
    return (null, null);
  }

  private static (string? Field, string? Error) StepFault(JProperty step) {
    string at = $"data.steps.{step.Name}";
    if (step.Value is not JObject held)
      return (at, "is not an object");
    if (Unknown(held, StepKeys) is { } key)
      return (
        $"{at}.{key}",
        $"is not a key of a step ({string.Join(", ", StepKeys)})"
      );
    if (!(Is(held["motion"], "rotary") || Is(held["motion"], "reciprocating")))
      return ($"{at}.motion", "is not rotary or reciprocating");
    if (!Above0(held["power"]))
      return ($"{at}.power", "is not a number above 0");
    if (Text(held["tooling"]) == null)
      return ($"{at}.tooling", "is missing");
    if (held["envelope"] is not { } token)
      return (null, null);
    if (token is not JObject envelope)
      return ($"{at}.envelope", "is not an object");
    if (Unknown(envelope, EnvelopeKeys) is { } odd)
      return (
        $"{at}.envelope.{odd}",
        $"is not a key of 'envelope' ({string.Join(", ", EnvelopeKeys)})"
      );
    return EnvelopeKeys.FirstOrDefault(k => !Above0(envelope[k])) is { } figure
      ? ($"{at}.envelope.{figure}", "is not a number above 0")
      : (null, null);
  }

  /// <inheritdoc />
  public bool CheckMachine(
    JobMachine machine,
    out string? field,
    out string? error
  ) => TryKind(machine, out _, out field, out error);

  /// <inheritdoc />
  public bool Check(
    Job job,
    JobMachine machine,
    out string? field,
    out string? error
  ) {
    if (!TryKind(machine, out MachineKind? kind, out field, out error)) {
      (field, error) = ("machine", $"{machine.Key}: {field}: {error}");
      return false;
    }
    (field, error) = Fault(job, kind);
    return error == null;
  }

  private static (string? Field, string? Error) Fault(Job job, MachineKind kind) {
    if (job.Inputs is not [{ IsMetal: false, Quantity: 1 }])
      return ("inputs", "a cut works one item or block, a quantity of 1");
    if (job.Outputs is not [{ IsMetal: false }])
      return ("outputs", "a cut makes one item or block");
    if (Array.FindIndex(job.Byproducts, b => b.IsMetal) is >= 0 and var shed)
      return ($"byproducts[{shed}].type", "a cut sheds no molten metal");
    if (job.Work?.Token is not JObject work)
      return ("work", "is missing; it holds the step");
    if (Unknown(work, WorkKeys) is { } key)
      return (
        $"work.{key}",
        $"is not a key of 'work' ({string.Join(", ", WorkKeys)})"
      );
    if (Text(work["step"]) is not { } step)
      return ("work.step", "is missing");
    if (kind.StepOf(step) == null)
      return (
        "work.step",
        $"'{step}' is no step of {kind.Code} ({string.Join(", ", kind.Steps.Select(s => s.Step))})"
      );
    foreach (string text in (string[])["material", "diagram"])
      if (work[text] is { } word && Text(word) == null)
        return ($"work.{text}", "is not a text");
    foreach (string figure in (string[])["removed", "length", "across"])
      if (work[figure] is { } value && !Above0(value))
        return ($"work.{figure}", "is not a number above 0");
    foreach (string count in (string[])["strokes", "teeth"])
      if (work[count] is { } whole && !(JobLoader.WholeNumber(whole) >= 1))
        return (
          $"work.{count}",
          JobLoader.TooLarge(whole) ?? "is not a whole number of at least 1"
        );
    if (work["wear"] is { } wear && !(JobLoader.WholeNumber(wear) >= 0))
      return (
        "work.wear",
        JobLoader.TooLarge(wear) ?? "is not a whole number of 0 or more"
      );
    if (work["turnAt"] is { } turnAt && !(Above0(turnAt) && (float)turnAt < 1f))
      return ("work.turnAt", "is not a number above 0 and under 1");
    if (work["cuts"] is not { } cuts)
      return (null, null);
    if (cuts is not JArray list)
      return ("work.cuts", "is not a list");
    for (int i = 0; i < list.Count; i++)
      if (!(Triple(list[i]) && (float)list[i][2]! > 0f))
        return (
          $"work.cuts[{i}]",
          "is not [from, to, radius] with a radius above 0"
        );
    return (null, null);
  }

  private static string? Unknown(JObject node, string[] keys) =>
    node.Properties().FirstOrDefault(p => !keys.Contains(p.Name))?.Name;

  private static string? Text(JToken? token) =>
    token is { Type: JTokenType.String }
    && !string.IsNullOrWhiteSpace((string?)token)
      ? (string?)token
      : null;

  private static bool Is(JToken? token, string word) =>
    string.Equals(Text(token), word, StringComparison.OrdinalIgnoreCase);

  private static bool Above0(JToken? token) =>
    token != null && JobLoader.Number(token) && (float)token > 0f;

  private static bool Triple(JToken? token) =>
    token is JArray { Count: 3 } list && list.All(JobLoader.Number);

  /// <summary>Always 0: a cut is not worked in hand steps.</summary>
  public int Steps(Job job) => 0;

  /// <inheritdoc />
  public void Accept(JobMachine machine, IReadOnlyList<Job> jobs) {
    if (!TryKind(machine, out MachineKind? kind, out _, out _))
      return;
    _kinds[machine.Key] = kind;
    _jobs[machine.Key] =
    [
      .. jobs.Except(Clashes(machine, jobs).Select(c => c.Later))
        .Select(j => (j, Cut(j))),
    ];
  }

  // A cut is left out when no world block works its machine, or its piece or part is no collectible.
  IEnumerable<ProcessEdge> IJobWorkWords.Text(
    JobRegistry registry,
    IWorldAccessor world
  ) {
    var built = new HashSet<JobMachine>(
      registry.Machines.Where(m => world.Blocks.Any(b => Works(m, b)))
    );
    bool Present(string code) =>
      world.GetItem(new AssetLocation(code)) != null
      || world.GetBlock(new AssetLocation(code)) != null;
    foreach ((JobMachine machine, MachiningJob cut) in Listed(registry)) {
      if (!built.Contains(machine))
        continue;
      if (!(Present(cut.Input) && Present(cut.Output)))
        continue;
      yield return new ProcessEdge(
        cut.Input,
        1,
        cut.Output,
        cut.Count,
        TextSource,
        "exlib:processtext-step-" + cut.Step,
        ProcessText.StationKey(machine.Key),
        false,
        [],
        Action: ProcessText.ActionKey("step-" + cut.Step, machine.Key)
      );
    }
  }

  // One edge a machine block for the part and one for each byproduct, the diagram and the machine kept; seconds at
  // the step's rated power, 0 for a cut that ends on strokes.
  IEnumerable<BillEdge> IJobWorkWords.Bills(
    JobRegistry registry,
    IWorldAccessor world
  ) {
    var listed = Listed(registry).ToList();
    var machined = new List<(Block Block, JobMachine Machine)>();
    foreach (Block block in world.Blocks)
      if (listed.Find(c => Works(c.Machine, block)).Machine is { } worked)
        machined.Add((block, worked));
    foreach (
      var same in listed
        .GroupBy(c => (c.Cut.Input, c.Cut.Output, c.Cut.Step, c.Cut.Fixture))
        .OrderBy(g => g.Key.Input, StringComparer.Ordinal)
        .ThenBy(g => g.Key.Output, StringComparer.Ordinal)
        .ThenBy(g => g.Key.Step, StringComparer.Ordinal)
        .ThenBy(g => g.Key.Fixture, StringComparer.Ordinal)
    )
      foreach ((Block block, JobMachine machine) in machined)
        foreach (
          (JobMachine of, MachiningJob named) in same.Where(c =>
            c.Machine == machine
          )
        ) {
          MachineKindStep step = KindFor(of)!.StepOf(named.Step)!;
          MachiningJob cut =
            MachiningJobs.Resolved(
              named,
              named.Input,
              world,
              CuttingMaterialRegistry.Shared
            ) ?? named;
          double seconds = cut.Strokes is null
            ? MachineCut.JobSeconds(MachineCut.Energy(cut, step.Motion), step.Power)
            : 0;
          var made = new List<(string Code, int Count)> { (cut.Output, cut.Count) };
          made.AddRange(cut.Byproducts.Select(b => (b.Code, b.Count)));
          var inputs = new List<BillInput> { new(cut.Input, 1) };
          if (cut.Fixture is { } fixture)
            inputs.Add(new BillInput(fixture, 1, BillUse.Kept));
          inputs.Add(new BillInput(block.Code.ToString(), 1, BillUse.Kept));
          foreach ((string code, int count) in made)
            yield return new BillEdge(
              code,
              count,
              BillDepartment.MachineShop,
              [.. inputs],
              [
                .. made.Where(m => m.Code != code)
              .Select(m => new BillInput(m.Code, m.Count)),
              ],
              block.Code.ToString(),
              "machining job",
              seconds
            );
        }
  }

  private static bool Works(JobMachine machine, Block? block) =>
    block?.Code != null && machine.IsWorkedBy(block);

  // Every cut of the registry in its jobs' load order, one for each piece the job names.
  private IEnumerable<(JobMachine Machine, MachiningJob Cut)> Listed(
    JobRegistry registry
  ) {
    var cuts = new Dictionary<Job, MachiningJob>(
      ReferenceEqualityComparer.Instance
    );
    foreach (JobMachine machine in registry.Machines)
      if (registry.Schema(machine.Work) == this)
        foreach ((Job job, MachiningJob cut) in PairsOf(registry, machine.Key))
          cuts[job] = cut;
    foreach (Job job in registry.Jobs)
      if (cuts.TryGetValue(job, out MachiningJob? cut))
        foreach (string piece in JobTextSource.Pieces(job.Piece))
          yield return (
            registry.Machine(job.Machine)!,
            cut with {
              Input = piece,
            }
          );
  }

  // The first piece the job takes whose cut cannot be worked out.
  IEnumerable<string> IJobWorldAudit.Audit(Job job, IWorldAccessor world) {
    MachiningJob cut = Cut(job);
    foreach (
      CollectibleObject piece in JobAudit.Matching(
        world,
        job.Piece.Code,
        job.Piece.Type,
        job.Piece.AllowedVariants
      )
    )
      if (
        MachiningJobs.Fault(
          cut,
          piece.Code.ToString(),
          world,
          CuttingMaterialRegistry.Shared
        ) is { } why
      )
        return [$"work: '{piece.Code}': {why}"];
    return [];
  }

  private static MachiningJob Cut(Job job) {
    var work = (JObject)job.Work!.Token!;
    return new MachiningJob(
      (string)work["step"]!,
      job.Piece.Code,
      job.Product.Code,
      job.Product.Quantity,
      (string?)work["material"],
      (float?)work["removed"],
      null,
      job.Needs.Tier,
      (int?)work["wear"] ?? MachiningJob.DefaultWear,
      (string?)work["diagram"],
      [job.Machine],
      [
        .. job.Byproducts.Select(b => new MachiningByproduct(
          b.Code,
          b.Quantity
        )),
      ],
      job.Show.Clip
    ) {
      Length = (float?)work["length"],
      Across = (float?)work["across"],
      Strokes = (int?)work["strokes"],
      Teeth = (int?)work["teeth"],
      TurnAt = (float?)work["turnAt"],
      Cuts =
      [
        .. (work["cuts"] as JArray ?? []).Select(c => new MachiningCut(
          (float)c[0]!,
          (float)c[1]!,
          (float)c[2]!
        )),
      ],
    };
  }

  /// <summary>The jobs that pose an item otherwise than an earlier job of the machine does (seat, carrier, boxes or
  /// the finished part's turn), and the jobs on the step, input and diagram of an earlier one, either diagram absent
  /// included, a copy among them. An earlier job is one not itself named as the later of a pair.</summary>
  public IReadOnlyList<(Job First, Job Later)> Clashes(
    JobMachine machine,
    IReadOnlyList<Job> jobs
  ) {
    var standing = new List<Job>();
    var clashes = new List<(Job, Job)>();
    foreach (Job job in jobs)
      if (
        standing.FirstOrDefault(first =>
          SameCut(first, job) || PosedApart(first, job) != null
        ) is { } earlier
      )
        clashes.Add((earlier, job));
      else
        standing.Add(job);
    return clashes;
  }

  /// <inheritdoc />
  public (string Field, string Text) ClashReport(Job first, Job later) =>
    PosedApart(first, later) is { } posed
      ? (posed.Field, $"which poses '{posed.Item}' differently")
      : ("work", "which works the same piece by the same step and diagram");

  private static bool SameCut(Job a, Job b) {
    string? one = (string?)a.Work?.Token?["diagram"];
    string? other = (string?)b.Work?.Token?["diagram"];
    return Same(
        (string?)a.Work?.Token?["step"],
        (string?)b.Work?.Token?["step"]
      )
      && Same(a.Piece.Code, b.Piece.Code)
      && (one == null || other == null || Same(one, other));
  }

  private static bool Same(string? a, string? b) =>
    string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

  // How a job poses one of its two items.
  private sealed record Posing(
    string Item,
    string Field,
    string? Seat,
    string? Carrier,
    float[][]? Boxes,
    float[]? Turn
  ) {
    public bool SamePose(Posing other) =>
      Seat == other.Seat
      && Carrier == other.Carrier
      && (Turn ?? [0f, 0f, 0f]).SequenceEqual(other.Turn ?? [0f, 0f, 0f])
      && (Boxes ?? [])
        .SelectMany(b => b)
        .SequenceEqual((other.Boxes ?? []).SelectMany(b => b));
  }

  private static Posing[] Posings(Job job) =>
    [
      new(
        job.Piece.Code,
        "show.seat",
        job.Show.Seat,
        job.Show.Carrier,
        job.Show.BlankBoxes,
        null
      ),
      new(
        job.Product.Code,
        "show.outputSeat",
        job.Show.OutputSeat ?? job.Show.Seat,
        job.Show.Carrier,
        job.Show.OutputBoxes,
        job.Show.OutputTurn
      ),
    ];

  // The later job's posing of an item the first job poses another way; null for none.
  private static Posing? PosedApart(Job first, Job later) =>
    Posings(later)
      .FirstOrDefault(l =>
        Posings(first).Any(f => Same(f.Item, l.Item) && !f.SamePose(l))
      );
}

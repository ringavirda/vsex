using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Metals;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace ExpandedLib.Industry.Casting;

/// <summary>
/// The <c>casting</c> work schema: a casting station is a machine, and a job is one pattern pressed at it. The
/// station's code is the machine's key with its domain. The jobs make no process text and no bill edge.
/// </summary>
/// <remarks>
/// A job's metal goes in and its castings come out; <c>needs.tool</c> is the pattern's code, <c>needs.temperature</c>
/// the pour temperature below which a fill is a misrun (0 for none) and <c>show.filling</c> the filling's shape.
/// <para>The one input is metal, its quantity the units all the pieces hold together, a whole number for each piece;
/// the one output's quantity is the number of pieces. The metal's code is the short key of a metal in
/// <see cref="MetalRegistry"/>, such as <c>castiron</c>.</para>
/// </remarks>
public sealed class CastingWork : IJobWorkSchema {
  /// <summary>The schema's <see cref="Id"/>.</summary>
  public const string SchemaId = "casting";

  private static readonly string[] DataKeys = ["moulds", "sand", "surface"];
  private static readonly string[] SandKeys = ["base", "half", "item"];
  private static readonly string[] WorkKeys =
  [
    "metals",
    "mould",
    "fill",
    "core",
    "share",
    "exposure",
    "right",
  ];
  private static readonly string[] RightKeys =
  [
    "pieces",
    "fill",
    "share",
    "exposure",
  ];
  private static readonly string[] Fills = ["chain", "pairs", "rows"];

  /// <inheritdoc />
  public string Id => SchemaId;

  /// <inheritdoc />
  public IReadOnlyList<string> Reads { get; } =
  ["needs.tool", "needs.temperature", "show.filling"];

  /// <summary>False: the pattern's own source words the casting.</summary>
  public bool PrintsJobs => false;

  /// <summary>False: the pattern's own source bills the casting.</summary>
  public bool BillsJobs => false;

  private static readonly ConditionalWeakTable<
    JobMachine,
    CastingStationKind
  > _kinds = new();

  /// <summary>Every station <see cref="JobRegistry.Shared"/> holds, one for each casting machine, in load order. A
  /// machine <see cref="TryKind"/> refuses is no station.</summary>
  public static IReadOnlyList<CastingStationKind> Stations {
    get {
      lock (IndexLock)
        return StationsOf(JobRegistry.Shared);
    }
  }

  /// <summary>The station of the casting machine <see cref="JobRegistry.Shared"/> holds under
  /// <paramref name="code"/>, ignoring case.</summary>
  /// <param name="code">A station code. One without a domain that no casting machine declares names iiex's station of
  /// that word; null names none.</param>
  /// <param name="kind">The station; null when there is none.</param>
  /// <returns>True when a station stands under the code.</returns>
  public static bool TryStation(
    string? code,
    [NotNullWhen(true)] out CastingStationKind? kind
  ) {
    lock (IndexLock)
      return TryStation(JobRegistry.Shared, code, out kind);
  }

  internal static IReadOnlyList<CastingStationKind> StationsOf(
    JobRegistry jobs
  ) => [.. jobs.Machines.Select(KindOf).OfType<CastingStationKind>()];

  internal static bool TryStation(
    JobRegistry jobs,
    string? code,
    [NotNullWhen(true)] out CastingStationKind? kind
  ) {
    kind =
      code == null
        ? null
        : KindOf(jobs.Machine(code))
          ?? (code.Contains(':') ? null : KindOf(jobs.Machine($"iiex:{code}")));
    return kind != null;
  }

  private static CastingStationKind? KindOf(JobMachine? machine) {
    if (machine?.Work != SchemaId)
      return null;
    if (_kinds.TryGetValue(machine, out CastingStationKind? held))
      return held;
    if (!TryKind(machine, out CastingStationKind? kind, out _, out _))
      return null;
    _kinds.AddOrUpdate(machine, kind);
    return kind;
  }

  /// <summary>Builds the station a casting machine is.</summary>
  /// <param name="machine">A machine that names this schema.</param>
  /// <param name="kind">The station, its <see cref="CastingStationKind.Code"/> the machine's key with its domain;
  /// null when refused.</param>
  /// <param name="field">The field at fault, as a path from the file's root; null when it is accepted.</param>
  /// <param name="error">Why the machine is refused; null when it is accepted.</param>
  /// <returns>True when the machine's <see cref="JobMachine.Data"/> describes a station.</returns>
  /// <remarks>A machine's <c>data</c> holds <c>sand</c> (<c>base</c> and <c>half</c>, the shapes of the rammed sand,
  /// and <c>item</c>, the moulding sand's code, wildcards allowed), <c>surface</c> (the surfaces file its metal is
  /// drawn by) and <c>moulds</c> (<c>open</c>, <c>closed</c>; open alone when absent). The first of its <c>blocks</c>
  /// stands as the station; the others are not read.</remarks>
  public static bool TryKind(
    JobMachine machine,
    [NotNullWhen(true)] out CastingStationKind? kind,
    out string? field,
    out string? error
  ) {
    kind = null;
    if (machine.Data?.Token is not JObject data)
      (field, error) = (
        "data",
        "is missing; it holds the sand and the surface"
      );
    else if (Unknown(data, DataKeys) is { } key)
      (field, error) = (
        $"data.{key}",
        $"is not a key of 'data' ({string.Join(", ", DataKeys)}){NameHints.DidYouMean(key, DataKeys)}"
      );
    else if (data["sand"] is not JObject sand)
      (field, error) = ("data.sand", "is missing");
    else if (Unknown(sand, SandKeys) is { } odd)
      (field, error) = (
        $"data.sand.{odd}",
        $"is not a key of 'sand' ({string.Join(", ", SandKeys)}){NameHints.DidYouMean(odd, SandKeys)}"
      );
    else if (SandKeys.FirstOrDefault(k => Text(sand[k]) == null) is { } missing)
      (field, error) = ($"data.sand.{missing}", "is missing");
    else if (Text(data["surface"]) is not { } surface)
      (field, error) = ("data.surface", "is missing");
    else if (Moulds(data["moulds"]) is not { } moulds)
      (field, error) = (
        "data.moulds",
        "is not a list of at least one of 'open' and 'closed'"
      );
    else {
      (field, error) = (null, null);
      kind = new CastingStationKind(
        machine.Key,
        moulds,
        Text(sand["base"])!,
        Text(sand["half"])!,
        Text(sand["item"])!,
        machine.Name,
        machine.Blocks[0],
        surface
      );
    }
    return kind != null;
  }

  /// <summary>Builds the spec a job's pattern has at its station. Reads the filling's shape and its right twin, and
  /// needs the metals loaded into <see cref="MetalRegistry"/>.</summary>
  /// <param name="job">A job of <paramref name="machine"/>.</param>
  /// <param name="machine">Its casting machine.</param>
  /// <param name="spec">The spec, its <see cref="MoldSpec.Station"/> the station's code; null when refused.</param>
  /// <param name="field">The field at fault, as a path from the file's root; null when it is accepted.</param>
  /// <param name="error">Why the job is refused; null when it is accepted.</param>
  /// <returns>True when the job describes a mould the station takes.</returns>
  public static bool TryMold(
    Job job,
    JobMachine machine,
    [NotNullWhen(true)] out MoldSpec? spec,
    out string? field,
    out string? error
  ) {
    spec = null;
    if (!TryKind(machine, out CastingStationKind? kind, out field, out error)) {
      (field, error) = ("machine", $"{machine.Key}: {field}: {error}");
      return false;
    }
    (field, error) = Fault(job, kind!);
    if (error != null)
      return false;

    JObject work = job.Work?.Token as JObject ?? [];
    string[] metals = [];
    if (
      work["metals"] is { } listed
      && !MoldSpec.TryParseMetals(new JsonObject(listed), out metals, out error)
    ) {
      field = "work.metals";
      return false;
    }

    string key = job.Piece.Code;
    if (MetalRegistry.All.FirstOrDefault(m => m.Code == key) is not { } metal) {
      (field, error) = (
        "inputs[0].code",
        $"'{key}' is no registered metal key, such as castiron"
      );
      return false;
    }
    string molten = new AssetLocation(metal.MoltenItem).ToString();
    if (metals.Length > 0 && !metals.Contains(molten)) {
      (field, error) = (
        "work.metals",
        $"does not list '{molten}', the input metal '{key}'"
      );
      return false;
    }

    var station = (JObject)work.DeepClone();
    station.Remove("metals");
    station["shape"] = job.Show.Filling;
    station["pieces"] = job.Product.Quantity;
    if (
      !MoldSpec.TryParseStation(
        new JsonObject(station),
        MoldSpec.CurrentSchema,
        kind!,
        job.Piece.Quantity / job.Product.Quantity,
        job.Needs.Temperature,
        new JsonItemStack {
          Type =
            job.Product.Type == "block"
              ? EnumItemClass.Block
              : EnumItemClass.Item,
          Code = new AssetLocation(job.Product.Code),
        },
        out MoldSpec? parsed,
        out error
      )
    ) {
      // The keys of 'work' are checked above, so what is left is a filling that does not fit them.
      field = "show.filling";
      return false;
    }

    spec = parsed! with {
      Metals = metals,
      Right = parsed.Right is { } right ? right with { Metals = metals } : null,
    };
    return true;
  }

  // Held while the job index is read; a test that files into JobRegistry.Shared beside readers holds it too.
  internal static readonly object IndexLock = new();
  private static readonly ConditionalWeakTable<Job, MoldSpec> _specs = new();
  private static Dictionary<string, List<Job>> _byPattern = [];
  private static int _indexed = -1;

  /// <summary>The specs of a pattern at the stations <see cref="JobRegistry.Shared"/> holds a casting job of it
  /// for.</summary>
  /// <param name="pattern">A pattern item; null or a block has none.</param>
  /// <returns>One spec a station, ordered by <see cref="MoldSpec.Station"/>; empty when no job names the pattern, and
  /// for a job whose mould cannot be built (<see cref="TryMold"/>).</returns>
  public static IReadOnlyList<MoldSpec> SpecsOf(CollectibleObject? pattern) {
    if (pattern?.Code == null || pattern is Block)
      return [];
    if (JobsFor(pattern) is not { } jobs)
      return [];
    var specs = new List<MoldSpec>(jobs.Count);
    foreach (Job job in jobs) {
      if (!_specs.TryGetValue(job, out MoldSpec? spec)) {
        if (
          JobRegistry.Shared.Machine(job.Machine) is not { } machine
          || !TryMold(job, machine, out spec, out _, out _)
        )
          continue;
        _specs.AddOrUpdate(job, spec);
      }
      specs.Add(spec);
    }
    specs.Sort((a, b) => string.CompareOrdinal(a.Station, b.Station));
    return specs;
  }

  /// <summary>The spec a pattern has at one station.</summary>
  /// <param name="pattern">A pattern item; null or a block has none.</param>
  /// <param name="machine">The station.</param>
  /// <returns>Null when the station has no job for the pattern.</returns>
  public static MoldSpec? For(
    CollectibleObject? pattern,
    CastingStationKind machine
  ) =>
    SpecsOf(pattern)
      .FirstOrDefault(s =>
        string.Equals(
          s.Station,
          machine.Code,
          StringComparison.OrdinalIgnoreCase
        )
      );

  // The casting jobs of every domain's files, for a load step that runs before JobRegistry.Shared is filled.
  internal static JobRegistry ReadJobs(ICoreAPI api) {
    var jobs = new JobRegistry();
    jobs.DefineSchema(new CastingWork());
    JobLoader.Load(
      JobLoader.Read(api, JobLoader.MachinePath),
      JobLoader.Read(api, JobLoader.JobPath),
      out _,
      jobs,
      api.ModLoader.IsModEnabled
    );
    return jobs;
  }

  // Whether the collectible, not a block, is a pattern some casting job names.
  internal static bool Names(CollectibleObject pattern) =>
    pattern.Code != null && JobsFor(pattern) != null;

  private static List<Job>? JobsFor(CollectibleObject pattern) {
    lock (IndexLock) {
      JobRegistry registry = JobRegistry.Shared;
      if (_indexed != registry.Revision) {
        _indexed = registry.Revision;
        _byPattern = registry
          .Jobs.Where(j =>
            j.Needs.Tool != null
            && registry.Machine(j.Machine)?.Work == SchemaId
          )
          .GroupBy(j => j.Needs.Tool!, StringComparer.OrdinalIgnoreCase)
          .ToDictionary(
            g => g.Key,
            g => g.ToList(),
            StringComparer.OrdinalIgnoreCase
          );
      }
      return _byPattern.GetValueOrDefault(pattern.Code.ToString());
    }
  }

  /// <inheritdoc />
  public bool CheckMachine(
    JobMachine machine,
    out string? field,
    out string? error
  ) => TryKind(machine, out _, out field, out error);

  /// <inheritdoc />
  /// <remarks>Every key of a job's <c>work</c> block is optional, and so is the block: <c>metals</c> (codes of the
  /// metals that cast the pieces, among them the input metal's molten item; any when absent), <c>mould</c>
  /// (<c>open</c> when absent), <c>fill</c> (<c>chain</c>, the default, <c>pairs</c> or <c>rows</c>), <c>core</c>
  /// (item code of the dry core of each piece), <c>share</c> (units of the pour's head, at least 0),
  /// <c>exposure</c> (surface over volume of one piece, at least 0) and <c>right</c> (what a pour fed from the right
  /// changes: <c>pieces</c>, <c>fill</c>, <c>share</c>, <c>exposure</c>).</remarks>
  public bool Check(
    Job job,
    JobMachine machine,
    out string? field,
    out string? error
  ) => TryMold(job, machine, out _, out field, out error);

  /// <inheritdoc />
  public (string Field, string Text) ClashReport(Job first, Job later) =>
    ("needs.tool", "which presses the same pattern");

  /// <summary>Always 0: a pour is not steps a player makes.</summary>
  public int Steps(Job job) => 0;

  /// <summary>Takes nothing over.</summary>
  public void Accept(JobMachine machine, IReadOnlyList<Job> jobs) { }

  /// <summary>The jobs with the pattern of an earlier job of the station, codes compared ignoring case.</summary>
  public IReadOnlyList<(Job First, Job Later)> Clashes(
    JobMachine machine,
    IReadOnlyList<Job> jobs
  ) =>
    [
      .. jobs.GroupBy(j => j.Needs.Tool!, StringComparer.OrdinalIgnoreCase)
        .SelectMany(g => g.Skip(1).Select(later => (g.First(), later))),
    ];

  private static (string? Field, string? Error) Fault(
    Job job,
    CastingStationKind kind
  ) {
    if (job.Inputs is not [{ IsMetal: true } metal])
      return ("inputs", "a pour takes one metal");
    if (job.Outputs is not [{ IsMetal: false } made])
      return ("outputs", "a pattern casts one item or block");
    if (job.Byproducts.Length > 0)
      return ("byproducts", "a pour sheds what 'share' says and nothing else");
    if (job.Needs.Tool is not { Length: > 0 } pattern || pattern.Contains('*'))
      return ("needs.tool", "is not the code of one pattern");
    if (string.IsNullOrWhiteSpace(job.Show.Filling))
      return ("show.filling", "is missing");
    if (job.Work?.Token is not null and not JObject)
      return ("work", "is not an object");
    JObject work = job.Work?.Token as JObject ?? [];
    if (Unknown(work, WorkKeys) is { } key)
      return (
        $"work.{key}",
        $"is not a key of 'work' ({string.Join(", ", WorkKeys)}){NameHints.DidYouMean(key, WorkKeys)}"
      );
    if (work["mould"] is { } mould) {
      if (
        Text(mould) is not { } name
        || !MoldSpec.TryParseMould(name, out MouldKind how)
      )
        return ("work.mould", $"'{mould}' is not 'open' or 'closed'");
      if (!kind.Takes(how))
        return ("work.mould", $"'{name}' is not taken by '{kind.Code}'");
    } else if (!kind.Takes(MouldKind.Open))
      return ("work.mould", $"'open' is not taken by '{kind.Code}'");
    if (work["core"] is { } core && Text(core) == null)
      return ("work.core", "does not name an item");
    if (
      Figures(work, "work", made.Quantity, metal.Quantity) is { Error: { } } own
    )
      return own;
    if (work["right"] is not { } token)
      return (null, null);
    if (token is not JObject right)
      return ("work.right", "is not an object");
    if (Unknown(right, RightKeys) is { } moved)
      return (
        $"work.right.{moved}",
        $"is not a key of 'right' ({string.Join(", ", RightKeys)}){NameHints.DidYouMean(moved, RightKeys)}"
      );
    var laid = (JObject)work.DeepClone();
    foreach (JProperty p in right.Properties())
      laid[p.Name] = p.Value.DeepClone();
    int units = metal.Quantity / made.Quantity;
    int pieces = made.Quantity;
    if (right["pieces"] is { } other) {
      if (!Count(other, 1))
        return (
          "work.right.pieces",
          JobLoader.TooLarge(other) ?? "is not a whole number of at least 1"
        );
      pieces = JobLoader.WholeNumber(other)!.Value;
      if ((long)pieces * units > int.MaxValue)
        return ("work.right.pieces", "is too large a number");
    }
    return Figures(laid, "work.right", pieces, pieces * units);
  }

  // The figures of one side; 'work' is that side's block with what the side changes laid over it.
  private static (string? Field, string? Error) Figures(
    JObject work,
    string at,
    int pieces,
    int units
  ) {
    if (units % pieces != 0)
      return (
        "inputs[0].quantity",
        $"{units} units do not divide into {pieces} pieces"
      );
    if (work["fill"] is { } fill && !Fills.Contains(Text(fill)))
      return (
        $"{at}.fill",
        $"'{fill}' is not one of {string.Join(", ", Fills)}{NameHints.DidYouMean(fill.ToString(), Fills)}"
      );
    if (Text(work["fill"]) == "rows" && pieces % 2 != 0)
      return (
        $"{at}.fill",
        $"'rows' needs an even number of pieces, not {pieces}"
      );
    if (work["share"] is { } share && !Count(share, 0))
      return (
        $"{at}.share",
        JobLoader.TooLarge(share) ?? "is not a whole number of 0 or more"
      );
    if (
      work["exposure"] is { } exposure
      && !(JobLoader.Number(exposure) && (float)exposure >= 0f)
    )
      return ($"{at}.exposure", "is not a number of 0 or more");
    return (null, null);
  }

  private static bool Count(JToken token, int least) =>
    JobLoader.WholeNumber(token) >= least;

  private static string? Text(JToken? token) =>
    token is { Type: JTokenType.String }
    && (string?)token is { } text
    && !string.IsNullOrWhiteSpace(text)
      ? text
      : null;

  private static List<MouldKind>? Moulds(JToken? token) {
    if (token == null)
      return [MouldKind.Open];
    if (token is not JArray { Count: > 0 } list)
      return null;
    var moulds = new List<MouldKind>();
    foreach (JToken entry in list) {
      if (
        Text(entry) is not { } name
        || !MoldSpec.TryParseMould(name, out MouldKind mould)
      )
        return null;
      moulds.Add(mould);
    }
    return moulds;
  }

  private static string? Unknown(JObject node, string[] keys) =>
    node.Properties().FirstOrDefault(p => !keys.Contains(p.Name))?.Name;
}

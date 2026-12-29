using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

namespace ExpandedLib.Testing;

/// <summary>
/// Checks over the loaded jobs of the machine tools, the machines of the <c>machining</c> schema, one finding per
/// fault, empty when clean; called with no registry after <see cref="TestWorld.LoadAsGame"/>, they
/// read the loaded catalogue.
/// </summary>
public static class MachiningChecks {
  /// <summary>Every anchor that names a parent element names one that a clip of the machine's shape animates, so a piece
  /// mounted there follows it.</summary>
  /// <param name="world">The loaded world whose blocks work the machines.</param>
  /// <param name="jobs">The machines and jobs read; <see cref="JobRegistry.Shared"/> when null.</param>
  /// <param name="shapeFile">Resolves a shape base such as <c>mymod:block/lathe</c> to its file; null reads
  /// <c>game:</c> shapes from the game install and other domains from <see cref="RepoPaths.Assets"/>.</param>
  /// <returns>One finding per machine, item and shape where a job seats the item (<c>show.seat</c>, or
  /// <c>show.outputSeat</c> for what it makes) at a seat whose parent is no element of the shape, or is one that no
  /// animation keyframe moves, itself or through an ancestor; one per machine with such a seat taken that no loaded
  /// block works or whose block has no shape file.</returns>
  public static IReadOnlyList<string> Riding(
    TestWorld world,
    JobRegistry? jobs = null,
    System.Func<string, string>? shapeFile = null
  ) {
    jobs ??= JobRegistry.Shared;
    shapeFile ??= GameShapeFile;
    var findings = new List<string>();
    foreach ((JobMachine machine, _, IReadOnlyList<Job> cuts) in Tools(jobs)) {
      List<(string Item, string Seat, string Parent)> riders =
      [
        .. cuts.SelectMany(j =>
            JobTextSource
              .Pieces(j.Piece)
              .Select(piece => (Item: piece, j.Show.Seat))
              .Append(
                (Item: j.Product.Code, Seat: j.Show.OutputSeat ?? j.Show.Seat)
              )
          )
          .Where(r =>
            r.Seat != null
            && machine.Seats.GetValueOrDefault(r.Seat)?.Parent != null
          )
          .Distinct()
          .Select(r => (r.Item, r.Seat!, machine.Seats[r.Seat!].Parent!)),
      ];
      if (riders.Count == 0)
        continue;
      List<string> shapes =
      [
        .. world
          .World.Blocks.Where(machine.IsWorkedBy)
          .Select(b => b.Shape?.Base?.ToString())
          .OfType<string>()
          .Distinct(),
      ];
      if (shapes.Count == 0)
        findings.Add(
          $"{machine.Key}: no loaded block with a shape works the machine, so its seats' parents cannot be read"
        );
      foreach (string shape in shapes) {
        string path = shapeFile(shape);
        if (!File.Exists(path)) {
          findings.Add($"{machine.Key}: the shape file {path} is missing");
          continue;
        }
        JObject body = JObject.Parse(File.ReadAllText(path));
        HashSet<string> animated =
        [
          .. body["animations"]
            ?.SelectMany(a => a["keyframes"] ?? new JArray())
            .SelectMany(k => k["elements"]?.Children<JProperty>() ?? [])
            .Select(p => p.Name)
            ?? [],
        ];
        foreach ((string item, string seat, string parent) in riders)
          switch (Animates(body["elements"], parent, animated, false)) {
            case null:
              findings.Add(
                $"{machine.Key}: {item} rides '{parent}' at seat '{seat}', which {shape} has no element of"
              );
              break;
            case false:
              findings.Add(
                $"{machine.Key}: {item} rides '{parent}' at seat '{seat}', which no clip of {shape} moves"
              );
              break;
          }
      }
    }
    return findings;
  }

  // Whether the element is moved by a keyframe, itself or through an ancestor; null when no element has the name.
  private static bool? Animates(
    JToken? elements,
    string name,
    HashSet<string> animated,
    bool above
  ) {
    foreach (JToken el in elements ?? new JArray()) {
      string? own = (string?)el["name"];
      bool moved = above || (own is not null && animated.Contains(own));
      if (own == name)
        return moved;
      if (Animates(el["children"], name, animated, moved) is { } found)
        return found;
    }
    return null;
  }

  /// <summary>Every job of a machine tool is one the machine offers: none works the same piece by the same step and
  /// diagram as an earlier job, or poses an item otherwise than one does.</summary>
  /// <param name="jobs">The machines and jobs read; <see cref="JobRegistry.Shared"/> when null.</param>
  /// <returns>One finding per job the machine leaves out.</returns>
  public static IReadOnlyList<string> Offered(JobRegistry? jobs = null) {
    jobs ??= JobRegistry.Shared;
    if (jobs.Schema(MachiningWork.SchemaId) is not MachiningWork work)
      return [];
    return
    [
      .. Tools(jobs)
        .SelectMany(t =>
          work.Clashes(t.Machine, jobs.JobsOf(t.Machine.Key))
            .Select(c =>
              $"{t.Machine.Key}: job '{c.Later.Id}' is not offered, {work.ClashReport(c.First, c.Later).Text}"
            )
        ),
    ];
  }

  /// <summary>The input's drawn extents fit the envelope of the job's step at its machine.</summary>
  /// <param name="world">The loaded world whose items and blocks are read.</param>
  /// <param name="jobs">The machines and jobs read; <see cref="JobRegistry.Shared"/> when null.</param>
  /// <param name="shapeFile">Resolves a shape base such as <c>game:item/ingot</c> to its file; null
  /// reads <c>game:</c> shapes from the game install and other domains from <see cref="RepoPaths.Assets"/>.</param>
  /// <returns>One finding per job and input whose step declares an envelope and whose input's longest
  /// extent in voxels (<see cref="ShapeExtents.Of"/>, any axis) exceeds the envelope's length or whose
  /// second longest exceeds its across; one per input that is no loaded item or block, has no shape
  /// or whose shape file is missing. A step with no envelope accepts any piece.</returns>
  public static IReadOnlyList<string> Envelopes(
    TestWorld world,
    JobRegistry? jobs = null,
    System.Func<string, string>? shapeFile = null
  ) {
    jobs ??= JobRegistry.Shared;
    shapeFile ??= GameShapeFile;
    var findings = new List<string>();
    foreach (
      (JobMachine machine, MachineKind kind, IReadOnlyList<Job> cuts) in Tools(
        jobs
      )
    )
      foreach (Job job in cuts) {
        if (kind.StepOf(Step(job))?.Envelope is not { } envelope)
          continue;
        foreach (string piece in JobTextSource.Pieces(job.Piece)) {
          string name = $"{Step(job)} '{piece}'";
          string? problem = Extents(world, piece, shapeFile, out float[] dims);
          if (problem != null)
            findings.Add($"{name}: {problem}");
          else if (dims[0] > envelope.Length || dims[1] > envelope.Across)
            findings.Add(
              $"{name} at {machine.Key}: the piece is {dims[0]:0.##} x {dims[1]:0.##} voxels, the step takes {envelope.Length:0.##} long and {envelope.Across:0.##} across"
            );
        }
      }
    return findings;
  }

  /// <summary>A job's byproducts hold no more metal than it removes.</summary>
  /// <param name="world">The loaded world whose items and blocks are read.</param>
  /// <param name="jobs">The machines and jobs read; <see cref="JobRegistry.Shared"/> when null.</param>
  /// <returns>One finding per job and input whose byproducts' <c>materialUnits</c> summed over their counts
  /// exceed the input's units less the output's units times its quantity. A job whose input or
  /// output carries no units, or whose byproduct is not loaded, is left to the load's audit of the job.</returns>
  public static IReadOnlyList<string> CuttingsMass(
    TestWorld world,
    JobRegistry? jobs = null
  ) {
    jobs ??= JobRegistry.Shared;
    var findings = new List<string>();
    foreach ((_, _, IReadOnlyList<Job> cuts) in Tools(jobs))
      foreach (Job job in cuts) {
        if (job.Byproducts.Length == 0)
          continue;
        foreach (string piece in JobTextSource.Pieces(job.Piece)) {
          int? input = Units(world, piece);
          int? output = Units(world, job.Product.Code);
          if (input is null || output is null)
            continue;
          int removed = input.Value - job.Product.Quantity * output.Value;
          int cuttings = 0;
          bool known = true;
          foreach (JobStack byproduct in job.Byproducts) {
            int? units = Units(world, byproduct.Code);
            if (units is null)
              known = false;
            else
              cuttings += units.Value * byproduct.Quantity;
          }
          if (known && cuttings > removed)
            findings.Add(
              $"{Step(job)} '{piece}': the byproducts hold {cuttings} units, the cut removes {removed}"
            );
        }
      }
    return findings;
  }

  // Each machine tool with the jobs it offers, clashing ones left out; one with none accepted is absent.
  private static IEnumerable<(
    JobMachine Machine,
    MachineKind Kind,
    IReadOnlyList<Job> Cuts
  )> Tools(JobRegistry jobs) {
    if (jobs.Schema(MachiningWork.SchemaId) is not MachiningWork work)
      yield break;
    foreach (JobMachine machine in jobs.Machines) {
      if (
        machine.Work != MachiningWork.SchemaId
        || work.KindOf(machine.Key) is not { } kind
      )
        continue;
      IReadOnlyList<Job> filed = jobs.JobsOf(machine.Key);
      yield return (
        machine,
        kind,
        [.. filed.Except(work.Clashes(machine, filed).Select(c => c.Later))]
      );
    }
  }

  private static string Step(Job job) => job.Work?["step"].AsString() ?? "";

  private static CollectibleObject? Find(TestWorld world, string code) {
    var location = new AssetLocation(code);
    return (CollectibleObject?)world.GetItem(location)
      ?? world.World.GetBlock(location);
  }

  private static int? Units(TestWorld world, string code) {
    int units =
      Find(world, code)?.Attributes?[MachiningJob.UnitsAttribute].AsInt(0) ?? 0;
    return units > 0 ? units : null;
  }

  // The extents, longest first, or what stops them being read.
  private static string? Extents(
    TestWorld world,
    string code,
    System.Func<string, string> shapeFile,
    out float[] dims
  ) {
    dims = [];
    CollectibleObject? collectible = Find(world, code);
    if (collectible is null)
      return "no such input item";
    AssetLocation? shape = collectible switch {
      Item item => item.Shape?.Base,
      Block block => block.Shape?.Base,
      _ => null,
    };
    if (shape is null)
      return "the input has no shape, so its extents cannot be read";
    string path = shapeFile(shape.ToString());
    if (!File.Exists(path))
      return $"the input's shape file {path} is missing";
    (float width, float thickness, float length) = ShapeExtents.Of(path);
    dims = [.. new[] { width, thickness, length }.OrderDescending()];
    return null;
  }

  [CheckHelper("resolves a shape base to its file")]
  public static string GameShapeFile(string shapeBase) {
    string[] parts = shapeBase.Split(':', 2);
    string relative = Path.Combine(
      "shapes",
      (parts[1] + ".json").Replace('/', Path.DirectorySeparatorChar)
    );
    if (parts[0] != "game")
      return Path.Combine(RepoPaths.Assets(parts[0]), relative);
    string assets = Path.Combine(
      VsAssemblyResolver.InstallPath ?? "",
      "assets"
    );
    string survival = Path.Combine(assets, "survival", relative);
    return File.Exists(survival)
      ? survival
      : Path.Combine(assets, "game", relative);
  }
}

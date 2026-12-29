using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shear;
using IronIndustryExpanded.Structures.Machines.Stock;
using IronIndustryExpanded.Text.Sources;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Everything the shear, the three fastener benches and the rolling mill are told to make, what the item
/// lines say of it and what the bill takes for it, against a golden: moving the data to another source may not
/// change a row.</summary>
/// <remarks>Columns. Jobs: machine | tool | input xN | gauge | set family | output xN | strokes | stocks a pile |
/// tier | torque | cut. Mill schedules: rollingmill | set | form | gaps | passes | stop | set family | output.
/// Text: input xN | output xN | text | station | action | handbook-only, item names written as their codes.
/// Bill: output xN | department | inputs | station | seconds | way. Help: the inputs in the order the shear and each
/// die name them.</remarks>
[Collection(SharedIiex.Name)]
public class FormingJobDumpTests(SharedIiex shared) {
  private static readonly string[] Benches =
  [
    BenchDieItemDefinitions.NailMachine,
    BenchDieItemDefinitions.RivetMachine,
    BenchDieItemDefinitions.BoltCutterMachine,
  ];

  /// <summary>Where the dumped rows come from; a machine that moves to another source swaps its reader.</summary>
  private interface IFormingSource {
    IEnumerable<string> Jobs();
    IEnumerable<ProcessEdge> Edges();
    IEnumerable<BillEdge> Bill();
    IEnumerable<string> Help();
  }

  // Fails when a job, a mill schedule, a process line, a bill edge or the order of a machine's inputs differs from the
  // golden (mutants: one count in shear.json; one die's strokes).
  [Fact]
  public void The_forming_machines_jobs_text_and_bills_match_the_golden() {
    TestWorld world = shared.World;
    var source = new ShippedSource(world);
    Dictionary<string, string> lang = Lang();

    string[] jobs = Sorted(source.Jobs());
    string[] text = Sorted(source.Edges().Select(e => Row(e, lang)));
    string[] bill = Sorted(source.Bill().Select(Row));
    string[] help = [.. source.Help()];
    Premise.NotEmpty(jobs, "forming jobs");
    Premise.NotEmpty(text, "forming process lines");
    Premise.NotEmpty(bill, "forming bill edges");
    Premise.NotEmpty(help, "forming help inputs");

    string actual = string.Concat(
      new[]
      {
        ("JOBS", jobs),
        ("TEXT", text),
        ("BILL", bill),
        ("HELP", help),
      }.Select(s => $"[{s.Item1}]\n{string.Join("\n", s.Item2)}\n")
    );
    Assert.All(actual, c => Assert.True(c < 128, $"not ASCII: U+{(int)c:X4}"));

    string file = DefinitionGoldens.SolutionRelative(
      "mods/iiex/tests/Data/goldens/formingjobs.txt"
    );
    if (DefinitionGoldens.WriteRequested) {
      File.WriteAllText(file, actual);
      return;
    }

    Assert.Equal(File.ReadAllText(file).ReplaceLineEndings("\n"), actual);
  }

  private static string[] Sorted(IEnumerable<string> rows) =>
    [.. rows.Distinct().OrderBy(r => r, StringComparer.Ordinal)];

  private static string Number(double value) =>
    value.ToString("0.####", CultureInfo.InvariantCulture);

  private static string Short(string machine) =>
    machine[(machine.IndexOf(':') + 1)..];

  private static Dictionary<string, string> Lang() {
    var lang = new Dictionary<string, string>();
    foreach (string domain in new[] { "exlib", "iiex" })
      foreach (
        JProperty p in JObject
          .Parse(
            File.ReadAllText(
              Path.Combine(RepoPaths.Assets(domain), "lang", "en.json")
            )
          )
          .Properties()
      )
        lang[p.Name.Contains(':') ? p.Name : domain + ":" + p.Name] = (string)
          p.Value!;
    return lang;
  }

  private static string Say(
    Dictionary<string, string> lang,
    string key,
    params object[] args
  ) {
    Assert.True(lang.ContainsKey(key), $"no English for '{key}'");
    return string.Format(CultureInfo.InvariantCulture, lang[key], args);
  }

  private static string Row(ProcessEdge edge, Dictionary<string, string> lang) {
    string text = "-";
    if (edge.Process.Length > 0) {
      text = Say(lang, edge.Process, edge.Input, edge.Output);
      foreach (ProcessDetail detail in edge.Details)
        text += Say(
          lang,
          detail.Key,
          [
            .. detail.Args.Select(a =>
              a.StartsWith("item:", StringComparison.Ordinal)
                ? a["item:".Length..]
                : a
            ),
          ]
        );
    }
    return string.Join(
      " | ",
      $"{edge.Input} x{edge.InputCount}",
      $"{edge.Output} x{edge.OutputCount}",
      text,
      edge.Station == null ? "-" : Say(lang, edge.Station),
      edge.Action == null ? "-" : Say(lang, edge.Action, edge.ActionArgs ?? []),
      edge.HandbookOnly ? "handbook-only" : "shown"
    );
  }

  private static string Row(BillEdge edge) =>
    string.Join(
      " | ",
      $"{edge.Output} x{edge.Yield}",
      edge.Department,
      string.Join(
        ", ",
        edge.Inputs.Select(i => $"{i.Code} x{Number(i.Quantity)} {i.Use}")
      ),
      edge.Station,
      Number(edge.Seconds),
      edge.Way
    );

  private sealed class ShippedSource(TestWorld world) : IFormingSource {
    private const string Shear = BlockEntityShear.MachineKey;

    private readonly JobRegistry _jobs = BenchJobs.Shipped();

    public IEnumerable<string> Jobs() {
      foreach (StrokeJob job in _jobs.JobsOf(Shear).Select(StrokeJob.Of))
        yield return JobRow(Short(Shear), "-", job, "-");
      foreach (string machine in Benches)
        foreach (string die in BenchJobs.DieCodes(machine))
          foreach (
            StrokeJob job in BenchDieItemDefinitions.JobsOfDie(_jobs, Die(die))
          )
            yield return JobRow(machine, die, job, Cut(job.Cut));
      foreach (string row in Schedules())
        yield return row;
    }

    private static string JobRow(
      string machine,
      string tool,
      StrokeJob job,
      string cut
    ) =>
      string.Join(
        " | ",
        machine,
        tool,
        $"{job.Input} x{job.InputCount}",
        job.Stage is { } stage ? Number(stage) : "-",
        job.Family ?? "-",
        $"{job.Output} x{job.Count}",
        job.Strokes,
        job.StocksPerPile,
        job.MinTier,
        Number(job.MinTorque),
        cut
      );

    private static string Cut(BenchCut? cut) {
      Assert.NotNull(cut);
      return $"{cut.Kind} widthVx={Number(cut.WidthVx)} depthVx={Number(cut.DepthVx)} "
        + $"travelVx={Number(cut.TravelVx)} ratio={Number(cut.Ratio)} volumeVx3={Number(cut.VolumeVx3)}";
    }

    private IEnumerable<string> Schedules() {
      foreach (RollSetItem item in RollSets.Of(world.World))
        foreach (StockForm form in StockFormRegistry.Shared.All.Values) {
          RollSetSpec set = item.Spec;
          if (MillSchedule.For(set, form.Name) is not { } schedule)
            continue;
          ProcessStage last = schedule.Stages[^1];
          yield return string.Join(
            " | ",
            "rollingmill",
            item.Code,
            $"iiex:stock-{form.Name}",
            "gaps " + string.Join(",", schedule.Gaps.Select(g => Number(g))),
            "passes "
              + schedule.Stages.Sum(s => WorkPiece.FeedsAt(form, s.Thickness)),
            "stop " + Number(last.Thickness),
            set.Family,
            last.Code ?? "-"
          );
        }
    }

    public IEnumerable<ProcessEdge> Edges() =>
      new IProcessTextSource[]
      {
        new JobTextSource(_jobs),
        new RouteTextSource(jobs: JobRegistry.Shared),
      }.SelectMany(s => s.Edges(world.World));

    public IEnumerable<BillEdge> Bill() =>
      new ProcessBillSource()
        .Edges(world.World)
        .Where(e => e.Station is "iiex:forming-rollingmill-*")
        .Concat(
          // A job's edge names its machine; the row names the machine's block.
          new JobBillSource(_jobs)
            .Edges(world.World)
            .Select(e =>
              e with {
                Station = _jobs.Machine(e.Station)!.Blocks[0],
                Job = null,
              }
            )
        )
        .Concat(
          new JobBillSource()
            .Edges(world.World)
            .Where(e => e.Station == "iiex:rollingmill")
            .Select(e =>
              e with {
                Station = JobRegistry.Shared.Machine(e.Station)!.Blocks[0],
                Job = null,
              }
            )
        )
        .Concat(new MillFeedBillSource().Edges(world.World));

    public IEnumerable<string> Help() {
      var shear = new BlockEntityShear { Api = world.Api };
      ReflectionHelpers.SetProperty(shear, "Jobs", _jobs);
      yield return $"shear: {shear.TakenNames()}";
      foreach (string machine in Benches) {
        Block block = world.World.Blocks.First(b =>
          b is BlockFastenerBench && b.Variant["type"] == machine
        );
        foreach (string die in BenchJobs.DieCodes(machine)) {
          var bench = new BlockEntityFastenerBench {
            Api = world.Api,
            Block = block,
          };
          ReflectionHelpers.SetProperty(bench, "Jobs", _jobs);
          bench.Inventory[BlockEntityFastenerBench.DieSlot].Itemstack = Die(
            die
          );
          yield return $"{machine} {die}: "
            + string.Join(
              ", ",
              bench
                .InputStacks()
                .Select(s => $"{s.Collectible.Code} x{s.StackSize}")
            );
        }
      }
    }

    private ItemStack Die(string code) =>
      new(world.World.GetItem(new AssetLocation(code)));
  }
}

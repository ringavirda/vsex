using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.Shaper;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Part cut pieces of older saves, as they were written, on the shipped jobs of the lathe, the drilling press
/// and the shaper.</summary>
[Collection(IiexWorldCollection.Name)]
public class MachineToolOldSaveTests : IClassFixture<IiexWorld> {
  private const string Roll = "iiex:castrollerblank";
  private const string Drill = "iiex:castlinegearblank-16";
  private const string Gear = "iiex:linegearblank-16-drilled";
  private const string GroovedTop = "iiex:diagram-item-rollersgrooved-top";
  private const string GroovedTopJob = "iiex:lathe/roll-grooved-top";

  private readonly IiexWorld _shared;
  private readonly TestWorld _world;

  public MachineToolOldSaveTests(IiexWorld shared) {
    _shared = shared;
    _world = shared.World;
    ToolJobBridge.Stock(_world, TestCuts.Shipped.All);
  }

  // The shipped files of the three machines; rewrite changes one job file before it loads.
  private static JobRegistry Shipped(
    System.Func<string, string, string>? rewrite = null
  ) {
    string config = Path.Combine(RepoPaths.Assets("iiex"), "config");
    string[] machines = ["lathe", "drillpress", "shaper"];
    (string, string) Read(string file) {
      string source =
        "iiex:config/" + Path.GetRelativePath(config, file).Replace('\\', '/');
      string json = File.ReadAllText(file);
      return (source, rewrite?.Invoke(source, json) ?? json);
    }

    var registry = new JobRegistry();
    registry.DefineSchema(new MachiningWork());
    Assert.Empty(
      JobLoader.Load(
        [
          .. machines.Select(m =>
            Read(Path.Combine(config, "jobmachines", m + ".json"))
          ),
        ],
        [
          .. machines.SelectMany(m =>
            Directory
              .GetFiles(Path.Combine(config, "jobs", m), "*.json")
              .Order(StringComparer.Ordinal)
              .Select(Read)
          ),
        ],
        out _,
        registry
      )
    );
    return registry;
  }

  internal interface IOldMachine {
    BlockEntityMachineTool Tool { get; }
    IReadOnlyList<ResolvedJob> Listed { get; }
  }

  internal sealed class OldLathe(JobRegistry jobs)
    : BlockEntityLathe,
      IOldMachine {
    protected override JobRegistry Jobs => jobs;
    public BlockEntityMachineTool Tool => this;
    public IReadOnlyList<ResolvedJob> Listed => MachineJobs;
  }

  internal sealed class OldPress(JobRegistry jobs)
    : BlockEntityDrillingPress,
      IOldMachine {
    protected override JobRegistry Jobs => jobs;
    public BlockEntityMachineTool Tool => this;
    public IReadOnlyList<ResolvedJob> Listed => MachineJobs;
  }

  internal sealed class OldShaper(JobRegistry jobs)
    : BlockEntityShaper,
      IOldMachine {
    protected override JobRegistry Jobs => jobs;
    public BlockEntityMachineTool Tool => this;
    public IReadOnlyList<ResolvedJob> Listed => MachineJobs;
  }

  private IOldMachine Stood(
    string machine,
    JobRegistry jobs,
    ITreeAttribute? saved = null
  ) {
    (IOldMachine made, string code, string bit) = machine switch {
      "lathe" => (
        (IOldMachine)new OldLathe(jobs),
        "iiex:forming-lathe-n",
        "cutter"
      ),
      "drillpress" => (
        new OldPress(jobs),
        "iiex:forming-drillingpress-n",
        "bit"
      ),
      _ => (new OldShaper(jobs), "iiex:forming-shaper-n", "cutter"),
    };
    BlockPos at = _shared.Cell(6);
    var pos = new BlockPos(at.X + 4, 0, at.Z + 2);
    Block block = _world.World.GetBlock(new AssetLocation(code));
    BlockEntityMachineTool tool = made.Tool;
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, tool);
    if (saved != null)
      tool.FromTreeAttributes(saved, _world.World);
    _world.Initialize(tool);
    Item fitted = _world.RegisterItem("test:oldsave-" + bit);
    fitted.Durability = 3;
    fitted.Attributes = new JsonObject(
      JObject.FromObject(MachineTool.Tier(2, bit, null, 1))
    );
    tool.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack = new ItemStack(
      fitted
    );
    return made;
  }

  private ItemStack Stack(string code) =>
    new(_world.World.GetItem(new AssetLocation(code))!);

  private static void Mount(IOldMachine machine, ItemStack piece) {
    ItemSlot slot = machine.Tool.Inventory[BlockEntityMachineTool.WorkSlot];
    slot.Itemstack = piece;
    slot.MarkDirty();
  }

  // A piece as a save wrote it: the route names the machine and the step, the diagram rides beside it.
  private ItemStack Old(
    string piece,
    string route,
    float within,
    string? diagram = null,
    bool turned = false
  ) {
    ItemStack stack = Stack(piece);
    stack.Attributes.SetString("workRoute", route);
    stack.Attributes.SetFloat("workWithin", within);
    if (diagram != null)
      stack.Attributes.SetString("workFixture", diagram);
    if (turned)
      stack.Attributes.SetBool("workTurned", true);
    return stack;
  }

  public static TheoryData<
    string,
    string,
    string,
    float,
    string?,
    bool,
    double,
    int,
    int
  > OldPieces =>
    new()
    {
      {
        "lathe",
        Roll,
        "machine:iiex:lathe:turn",
        RollHalf,
        GroovedTop,
        false,
        0.5d,
        50,
        100
      },
      {
        "drillpress",
        Drill,
        "machine:iiex:drillpress:drill",
        DrillThreeQuarters,
        null,
        true,
        0.75d,
        75,
        100
      },
      {
        "shaper",
        Gear,
        "machine:iiex:shaper:slot",
        7f,
        null,
        false,
        7d / 24d,
        7,
        24
      },
    };

  // Half of the joules the grooved top roll took on the save's build, and three quarters of the line gear's.
  private const float RollHalf = 99934.74f;
  private const float DrillThreeQuarters = 47663.455f;

  // Fails when the machine: route finds no job (mutant: its branch removed from JobOf) or, on the roll, when the
  // diagram does not choose it (mutant: JobOf takes the first that fits).
  [Theory]
  [MemberData(nameof(OldPieces))]
  public void An_old_part_cut_piece_resumes_at_its_progress(
    string machine,
    string piece,
    string route,
    float within,
    string? diagram,
    bool turned,
    double progress,
    int done,
    int total
  ) {
    JobRegistry jobs = Shipped();
    ItemStack old = Old(piece, route, within, diagram, turned);
    var reader = new MachineProgressReader(_world.World, jobs);
    Assert.True(reader.TryRead(old, out ProgressState? state));
    Assert.Equal((done, total), (state.Done, state.Total));
    if (diagram != null)
      Assert.Equal("iiex:roll-grooved-top", state.Output);

    IOldMachine stood = Stood(machine, jobs);
    Mount(stood, old);

    Assert.Equal(progress, stood.Tool.Progress, 4);
    Assert.Equal(turned, stood.Tool.IsTurned);
    var tree = new TreeAttribute();
    stood.Tool.ToTreeAttributes(tree);
    Assert.Equal(diagram, tree.GetString("toolDiagram"));

    ItemStack taken = stood.Tool.TakeWork()!;
    Assert.False(taken.Attributes.HasAttribute("workFixture"));
    Assert.NotNull(jobs.Find(taken.Attributes.GetString("workRoute")));

    IOldMachine again = Stood(machine, jobs);
    Mount(again, taken);

    Assert.Equal(progress, again.Tool.Progress, 4);
    Assert.Equal(turned, again.Tool.IsTurned);
  }

  // Fails when a saved machine's cut is not read back as it was written (mutant: toolDiagram or toolTurned renamed).
  [Theory]
  [MemberData(nameof(OldPieces))]
  public void An_old_machine_mid_cut_loads_at_its_progress(
    string machine,
    string piece,
    string route,
    float within,
    string? diagram,
    bool turned,
    double progress,
    int done,
    int total
  ) {
    var slots = new TreeAttribute();
    slots["0"] = new ItemstackAttribute(Stack(piece));
    var inventory = new TreeAttribute();
    inventory.SetInt("qslots", 3);
    inventory["slots"] = slots;
    var saved = new TreeAttribute();
    saved["inventory"] = inventory;
    saved.SetString("toolPiece", piece);
    saved.SetString("toolStep", route[(route.LastIndexOf(':') + 1)..]);
    if (diagram != null)
      saved.SetString("toolDiagram", diagram);
    if (total == 24)
      saved.SetDouble("toolTurns", within);
    else
      saved.SetDouble("toolJoules", within);
    saved.SetBool("toolTurned", turned);

    IOldMachine stood = Stood(machine, Shipped(), saved);

    Assert.Equal(progress, stood.Tool.Progress, 4);
    Assert.Equal(turned, stood.Tool.IsTurned);
    Assert.Equal(total == 24 ? done : 0, stood.Tool.StrokesDone);
  }

  // Fails when a job's old id finds nothing (mutant: aliases ignored by the registry).
  [Fact]
  public void A_renamed_job_resumes_under_its_alias() {
    const string renamed = "iiex:lathe/roll-grooved-top-renamed";
    JobRegistry jobs = Shipped(
      (source, json) => {
        if (!source.EndsWith("lathe/roll-3-grooved-top.json"))
          return json;
        JObject job = JObject.Parse(json);
        job["id"] = renamed;
        job["aliases"] = new JArray(GroovedTopJob);
        return job.ToString();
      }
    );
    IOldMachine stood = Stood("lathe", jobs);

    Mount(stood, Old(Roll, GroovedTopJob, RollHalf));

    Assert.Equal(0.5d, stood.Tool.Progress, 4);
    Assert.Equal(
      renamed,
      stood.Tool.TakeWork()!.Attributes.GetString("workRoute")
    );
  }

  // Fails when a piece no diagram tells apart is read as one of its jobs (mutant: JobOf takes the first that fits).
  [Fact]
  public void An_old_piece_with_no_diagram_and_several_jobs_shows_no_progress() {
    JobRegistry jobs = Shipped();
    ItemStack old = Old(Roll, "machine:iiex:lathe:turn", RollHalf);

    Assert.False(
      new MachineProgressReader(_world.World, jobs).TryRead(old, out _)
    );

    IOldMachine stood = Stood("lathe", jobs);
    Mount(stood, old);

    Assert.Equal(0d, stood.Tool.Progress);
    Assert.Equal(5, stood.Tool.DiagramsNeeded().Count);
    string line = Lang.Get(
      "exlib:machine-tool-info-nofixture",
      string.Join(" / ", stood.Tool.DiagramsNeeded())
    );
    Assert.Equal(line, stood.Tool.InfoLine());
    var info = new StringBuilder();
    stood.Tool.GetBlockInfo(Substitute.For<IPlayer>(), info);
    Assert.Contains(line, info.ToString());
  }

  // Fails when the machine keeps the list it made (mutant: ListedJobs ignores the registry's revision).
  [Fact]
  public void A_job_added_later_is_listed_by_a_standing_machine() {
    JobRegistry jobs = Shipped();
    IOldMachine stood = Stood("lathe", jobs);
    int before = stood.Listed.Count;
    _world.RegisterItem("test:oldsave-blank");
    Job added = jobs.Find(GroovedTopJob)! with {
      Id = "test:lathe/roll-added",
      Inputs = [new JobStack("item", "test:oldsave-blank")],
      Aliases = [],
    };

    Assert.Empty(jobs.Contribute([added]));

    Assert.Equal(before + 1, stood.Listed.Count);
    Assert.Same(added, stood.Listed[^1].Job);
  }
}

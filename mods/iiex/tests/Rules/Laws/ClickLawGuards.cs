using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex block answers its click through one pipeline, only the named held rules come
/// before construction, the iiex and exlib blocks that answer any part of a click themselves are listed
/// with a reason, and the click dumps under <c>goldens/clicks</c> show both sides agreeing.</summary>
[GuardOf(typeof(ClickLaw), nameof(ClickLaw.Unhosted))]
[GuardOf(typeof(ClickLaw), nameof(ClickLaw.StrayBefore))]
[GuardOf(typeof(ClickLaw), nameof(ClickLaw.Holding))]
[GuardOf(typeof(ClickLaw), nameof(ClickLaw.OwnStarts))]
[GuardOf(typeof(ClickLaw), nameof(ClickLaw.Disagreements))]
[GuardOf(typeof(ClickLaw), nameof(ClickLaw.LostControls))]
[Collection(HarmonyCollection.Name)]
public class ClickLawGuards {
  private const string Dumps = "mods/iiex/tests/Data/goldens/clicks";

  private static readonly HashSet<string> BeforeNames =
  [
    "band",
    "cap",
    "chain",
    "course",
    "crowbar",
    "paddle",
    "unbuilt",
    "uncap",
    "unhoop",
  ];

  /// <summary>Block class, and what it answers without a pipeline.</summary>
  private static readonly Dictionary<string, string> Unpiped = new();

  private static readonly Dictionary<string, string> None = new();

  /// <summary>Block class and control id of a box that only marks something to look at, and why a click
  /// there may be lost.</summary>
  private static readonly Dictionary<string, string> LookedAtOnly = new();

  private const string Held =
    "a held verb; the pipeline answers the start of a click only";
  private const string Bar =
    "holds the crowbar on molten metal; the pipeline answers starts only";
  private const string Unhoop =
    "holds the crowbar on a hoop; the pipeline answers starts only";

  /// <summary>Block class, and why it may hold a click itself.</summary>
  private static readonly Dictionary<string, string> OwnHolds = new() {
    ["BlockBandedBrick"] = Unhoop,
    ["BlockBoiler"] = "holds a hatch; the pipeline answers starts only",
    ["BlockCastAnvil"] = Held,
    ["BlockCupolaHearth"] = Unhoop,
    ["BlockDrillingPress"] = Held,
    ["BlockFastenerBench"] = Held,
    ["BlockFilledMegastructure"] = "the library base: keeps a spent press",
    ["BlockHearthMetal"] = Bar,
    ["BlockHoopedBrick"] = Unhoop,
    ["BlockLadle"] = Bar,
    ["BlockLadleSupport"] = Bar,
    ["BlockLathe"] = Held,
    ["BlockManualFluidPump"] = Held,
    ["BlockMoltenCanal"] =
      "holds the crowbar or the paddle; the pipeline answers starts only",
    ["BlockMoltenCanalSlopeRunner"] = Bar,
    ["BlockMoltenPuddle"] = Bar,
    ["BlockNetworkNode"] =
      "the library base: keeps a spent press for its subclasses",
    ["BlockPuddlingHearth"] = Held,
    ["BlockPuddlingPull"] =
      "holds the crowbar on a hung chain; the pipeline answers starts only",
    ["BlockSandCastingSmallFlask"] =
      "a plain block: keeps a spent press itself",
    ["BlockShankLadle"] = Bar,
    ["BlockShaftTop"] = Unhoop,
    ["BlockShaper"] = "holds its construction stage and its verbs",
    ["BlockStructureFiller"] =
      "the library filler: forwards a hold to its principal",
    ["BlockWorkbench"] = Held,
  };

  /// <summary>Block class, and why it may start a click itself.</summary>
  private static readonly Dictionary<string, string> OwnStart = new() {
    ["BlockCastAnvil"] =
      "a direct click ends the previous hold before the pipeline",
    ["BlockFilledMegastructure"] =
      "the library base: passes its own cell to the pipeline",
    ["BlockStructureFiller"] =
      "the library filler: forwards a start to its principal",
  };

  // Fails when a block answers a click itself and is not listed, or a listed one became a host
  // (mutant: a block added that answers its click itself).
  [Fact]
  public void Every_block_answers_its_click_through_a_pipeline() {
    Type[] types = typeof(IronIndustryExpandedModSystem).Assembly.GetTypes();
    Premise.NotEmpty(
      types.Where(t => typeof(Block).IsAssignableFrom(t)),
      "iiex blocks"
    );
    FindingLists.Assert(ClickLaw.Unhosted(types), None, Unpiped);
  }

  // Fails when a hold or start of a block's own is not listed for it, or a listed one is gone (mutants:
  // BlockValve given an OnBlockInteractStop, BlockWorkbench given an OnBlockInteractStart).
  [Fact]
  public void Every_own_click_answer_is_listed_with_a_reason() {
    Type[] types =
    [
      .. typeof(IronIndustryExpandedModSystem).Assembly.GetTypes(),
      .. typeof(ClickPipeline).Assembly.GetTypes(),
      .. typeof(IndustryModule).Assembly.GetTypes(),
    ];
    string[] files =
    [
      .. new[]
      {
        RepoPaths.Src("iiex"),
        Path.Combine(RepoPaths.Root, "lib", "src", "ExpandedLib"),
        Path.Combine(RepoPaths.Root, "lib", "src", "ExpandedLib.Industry"),
      }.SelectMany(d =>
        Directory.GetFiles(d, "*.cs", SearchOption.AllDirectories)
      ),
    ];
    Premise.NotEmpty(files, "iiex and exlib sources");
    List<string> holds = ClickLaw.Holding(types);
    List<string> starts =
    [
      .. files.SelectMany(f =>
        ClickLaw.OwnStarts(
          Path.GetFileNameWithoutExtension(f),
          File.ReadAllText(f)
        )
      ),
    ];
    FindingLists.Assert(holds, OwnHolds, None);
    FindingLists.Assert(starts, OwnStart, None);
    Assert.Empty(OwnHolds.Keys.Except(holds));
    Assert.Empty(OwnStart.Keys.Except(starts));
  }

  // Fails when a Before rule carries a name outside the list (mutant: a Before rule added to BlockValve).
  [Fact]
  public void Only_the_named_rules_come_before_construction() {
    string src = Path.Combine(RepoPaths.Mod("iiex"), "src");
    string[] files = Directory.GetFiles(
      src,
      "*.cs",
      SearchOption.AllDirectories
    );
    Premise.NotEmpty(files, "iiex sources");
    FindingLists.Assert(
      files.SelectMany(f =>
        ClickLaw.StrayBefore(
          Path.GetRelativePath(src, f),
          File.ReadAllText(f),
          BeforeNames
        )
      ),
      None,
      None
    );
  }

  // Fails when a recorded click reaches one side only and is not listed (mutant: a client "takes" of
  // the cold blast top's dump turned into "passes" against a server line).
  [Fact]
  public void Both_sides_of_every_recorded_click_agree() {
    string[] files = Directory.GetFiles(
      DefinitionGoldens.SolutionRelative(Dumps),
      "*.txt"
    );
    Premise.NotEmpty(files, "iiex click dumps");
    FindingLists.Assert(
      files.SelectMany(f =>
        ClickLaw.Disagreements(
          Path.GetFileNameWithoutExtension(f),
          File.ReadLines(f)
        )
      ),
      None,
      None,
      f => f.Split(':')[0]
    );
  }

  // Fails when a control box of a machine with a body handler has no handler and its click does not
  // reach the body (mutant: ControlRouter.GoesToBody is ids.Count == 0, which loses the shear's nest).
  [Fact]
  public void No_control_box_loses_its_click() {
    using TestWorld world = BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare,
      BlockLawGuards.Defs.Value.OfType<ExItemDef>()
    );
    var asked = new SortedSet<string>(StringComparer.Ordinal);
    var lost = new SortedSet<string>(StringComparer.Ordinal);
    foreach (Block block in world.World.Blocks.OfType<Block>())
      foreach (ControlRouter router in Routers(block).Where(r => r.HasBody)) {
        string machine = block.GetType().Name;
        foreach (BlockControl control in BlockControls.Of(block))
          asked.Add($"{machine} {control.Id}");
        lost.UnionWith(
          ClickLaw.LostControls(
            machine,
            BlockControls.Of(block),
            router.Answers,
            router.GoesToBody
          )
        );
      }
    Premise.NotEmpty(asked, "control boxes of machines with a body handler");
    FindingLists.Assert(lost, None, LookedAtOnly);
  }

  // The routers a block holds: its pipeline's, and one it calls from a rule of its own.
  private static IEnumerable<ControlRouter> Routers(Block block) {
    if (
      block is ExpandedLib.Blocks.IClickPipelineHost {
        Clicks.Router: { } piped
      }
    )
      yield return piped;
    for (Type? type = block.GetType(); type != null; type = type.BaseType)
      foreach (
        FieldInfo field in type.GetFields(
          BindingFlags.Instance
            | BindingFlags.NonPublic
            | BindingFlags.Public
            | BindingFlags.DeclaredOnly
        )
      )
        if (field.GetValue(block) is ControlRouter held)
          yield return held;
  }

  // Fails when an answered box, a box sent to the body or a part is found, or a lost one is not, its
  // alsoIds included.
  [Fact]
  [PlantedDefect(typeof(ClickLaw), nameof(ClickLaw.LostControls))]
  public void A_lost_control_is_found() =>
    Assert.Equal(
      ["m lost"],
      ClickLaw.LostControls(
        "m",
        [
          new BlockControl("answered", "control", [], 0),
          new BlockControl("also", "control", ["answered"], 0),
          new BlockControl("body", "control", [], 0),
          new BlockControl("lost", "control", [], 0),
          new BlockControl("frame", "part", [], 0),
        ],
        ids => ids.Contains("answered"),
        ids => ids.Contains("body")
      )
    );

  // Fails when a block with its own answer passes, or a host or a silent block is named.
  [Fact]
  [PlantedDefect(typeof(ClickLaw), nameof(ClickLaw.Unhosted))]
  public void A_block_that_answers_without_a_pipeline_is_found() =>
    Assert.Equal(
      [nameof(Answering), nameof(Forwarded)],
      ClickLaw.Unhosted([
        typeof(Forwarded),
        typeof(Answering),
        typeof(Silent),
        typeof(Piped),
      ])
    );

  // Fails when an unlisted or unreadable Before name passes, or a listed one is found.
  [Fact]
  [PlantedDefect(typeof(ClickLaw), nameof(ClickLaw.StrayBefore))]
  public void A_stray_before_rule_is_found() =>
    Assert.Equal(
      ["a.cs: Before(fettle)", "a.cs: Before(Name)"],
      ClickLaw.StrayBefore(
        "a.cs",
        "p.Before(\"band\", A).Before(\n  \"fettle\", B).Before(Name, C);",
        BeforeNames
      )
    );

  // Fails when either disagreement passes, or an agreeing row or a held item's own line is found.
  [Fact]
  [PlantedDefect(typeof(ClickLaw), nameof(ClickLaw.Disagreements))]
  public void A_one_sided_click_is_found() {
    static string Row(string client, string server, string held) =>
      $"built | body | no key | empty | client {client} | server {server} | hand kept | changed no | held {held} | cells: its cell";

    string unsent = Row("passes", "passes [a-line]", "reached");
    string swallowed = Row("takes", "passes", "took");

    Assert.Equal(
      [$"m, line unsent: {unsent}", $"m, swallowed: {swallowed}"],
      ClickLaw.Disagreements(
        "m",
        [
          unsent,
          swallowed,
          Row("passes", "passes [a-line]", "took"),
          Row("takes [a-line]", "takes [a-line]", "not reached"),
          Row("passes", "passes", "reached"),
          "placed | not stood",
        ]
      )
    );
  }

  // Fails when a block with a held answer passes, or a start-only block is named.
  [Fact]
  [PlantedDefect(typeof(ClickLaw), nameof(ClickLaw.Holding))]
  public void A_block_that_holds_a_click_itself_is_found() =>
    Assert.Equal(
      [nameof(Cancelling), nameof(Stepping), nameof(Stopping)],
      ClickLaw.Holding([
        typeof(Stopping),
        typeof(Stepping),
        typeof(Answering),
        typeof(Cancelling),
        typeof(Silent),
      ])
    );

  // Fails when a start that does more than run the pipeline passes, or a plain forward or a
  // behaviour's start is found.
  [Fact]
  [PlantedDefect(typeof(ClickLaw), nameof(ClickLaw.OwnStarts))]
  public void A_start_that_does_more_than_run_the_pipeline_is_found() {
    const string head =
      "public override bool OnBlockInteractStart(\n  IWorldAccessor world,\n  IPlayer byPlayer,\n  BlockSelection blockSel\n)";
    static List<string> Found(string source) => ClickLaw.OwnStarts("a", source);

    foreach (string field in new[] { "Clicks", "clicks", "_clicks" })
      Assert.Empty(
        Found($"{head} => {field}.Run(world, byPlayer, blockSel, null);")
      );
    Assert.Empty(
      Found(
        "public override bool OnBlockInteractStart(IWorldAccessor world, ref EnumHandling handling) { }"
      )
    );
    Assert.Equal(["a"], Found($"{head} {{ return true; }}"));
    Assert.Equal(["a"], Found($"{head} => true;"));
    Assert.Equal(
      ["a"],
      Found($"{head} => Clicks.Run(world, byPlayer, blockSel, null) || true;")
    );
  }

  private class Stopping : Block {
    public override void OnBlockInteractStop(
      float secondsUsed,
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) { }
  }

  private class Stepping : Block {
    public override bool OnBlockInteractStep(
      float secondsUsed,
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => false;
  }

  private class Cancelling : Block {
    public override bool OnBlockInteractCancel(
      float secondsUsed,
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel,
      EnumItemUseCancelReason cancelReason
    ) => true;
  }

  private class Answering : Block {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => true;
  }

  private class Forwarded : Block {
    public bool OnFillerInteractStart() => true;
  }

  private class Silent : Block { }

  private interface IClickPipelineHost { }

  private class Piped : Answering, IClickPipelineHost {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => false;
  }
}

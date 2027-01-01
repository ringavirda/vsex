using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Blocks;
using ExpandedLib.DevTools;
using ExpandedLib.Scenarios;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Scenarios.Live;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Setups;

internal sealed class SetupRefitBlock
  : BlockFilledMegastructure,
    IClickPipelineHost {
  public ClickPipeline Clicks { get; } = new();
}

internal sealed class SetupRefitHearth : BlockEntity;

/// <summary>How a <c>refit</c> builds a refit of a machine on the harness and in the live runner.</summary>
[Collection("Setups")]
public class SetupRefitTests {
  private const string Hood = "setuprefit:hood";
  private const string Cap = "setuprefit:cap";

  private const string Place =
    "{\"place\": {\"id\": \"host\", \"code\": \"setuprefit:hearth\", \"at\": [0, 0, 0]}}";

  internal static readonly string Fixture = Path.Combine(
    RepoPaths.Root,
    "lib",
    "tests",
    "ExpandedLib.Tests",
    "Data",
    "Setups",
    "SetupRefit"
  );

  // Both bills of the hearth and its hood, their tool and their diagram.
  private static readonly Dictionary<string, int> Bill = new() {
    ["setuprefit:hearth"] = 1,
    ["game:stick"] = 3,
    ["game:plate"] = 3,
    ["game:wrench-iron"] = 1,
    ["game:diagram-hood"] = 1,
  };

  private static string Pack(Dictionary<string, int> gathered) =>
    "\"pack\": {\"scope\": \"all\", \"gathered\": {"
    + string.Join(", ", gathered.Select(g => $"\"{g.Key}\": {g.Value}"))
    + "}}";

  private static Dictionary<string, int> Short(string code) =>
    Bill.Select(b => (b.Key, Left: b.Key == code ? b.Value - 1 : b.Value))
      .Where(b => b.Left > 0)
      .ToDictionary(b => b.Key, b => b.Left);

  private static string Complete(string keys) =>
    "{\"complete\": {\"of\": \"host\", " + keys + "}}";

  private static SetupFile File(string steps, string extra) =>
    SetupFile.Parse(Text(steps, extra), "t.json");

  private static string Text(string steps, string extra) =>
    "{\"setup\": \"t\", \"description\": \"d\", \"mods\": [\"setuprefit\"], \"steps\": ["
    + steps
    + "], \"seconds\": 10, \"record\": {}"
    + (extra == "" ? "" : ", " + extra)
    + "}";

  internal static void Items(TestWorld world) {
    foreach (
      string code in new[] { "stick", "plate", "diagram-hood", "diagram-cap" }
    )
      world.RegisterItem($"game:{code}");
    world.RegisterItem("game:wrench-iron").Durability = 100;
  }

  internal static void Classes(TestWorld world) =>
    world
      .RegisterClass(
        "ExRightClickConstructable",
        typeof(ExRightClickConstructable)
      )
      .RegisterClass(
        "BlockEntityInteract",
        typeof(Vintagestory.GameContent.BlockBehaviorBlockEntityInteract)
      )
      .RegisterClass("SetupRefitBlock", typeof(SetupRefitBlock))
      .RegisterClass("SetupRefitHearth", typeof(SetupRefitHearth));

  private static SetupScene Build(string steps, string extra = "") =>
    SetupScene.Build(File(steps, extra), [Fixture], Items, Classes);

  private static string Refused(string steps, string extra = "") =>
    Assert
      .Throws<InvalidOperationException>(() => Build(steps, extra).Dispose())
      .Message;

  private static ExRightClickConstructable Hearth(SetupScene scene) =>
    scene
      .World.GetBlockEntity(scene.PositionOf("host"))!
      .GetBehavior<ExRightClickConstructable>()!;

  #region Harness

  // Fails when the step stops at the base, or counts a refit's stages from another number.
  [Theory]
  [InlineData("", ExRefitState.Complete, 2)]
  [InlineData(", \"to\": \"all\"", ExRefitState.Complete, 2)]
  [InlineData(", \"to\": \"collar\"", ExRefitState.Complete, 2)]
  [InlineData(", \"to\": 2", ExRefitState.Complete, 2)]
  [InlineData(", \"to\": \"sheets\"", ExRefitState.Begun, 1)]
  [InlineData(", \"to\": 0", ExRefitState.Marked, 0)]
  public void A_complete_builds_the_base_and_the_refit_to_its_stage(
    string to,
    ExRefitState state,
    int built
  ) {
    using SetupScene scene = Build(
      Place + ", " + Complete($"\"refit\": \"{Hood}\"{to}")
    );

    ExRightClickConstructable hearth = Hearth(scene);
    Assert.True(hearth.IsComplete);
    Assert.Equal(state, hearth.RefitStateOf(Hood));
    Assert.Equal(built, hearth.RefitStagesBuilt(Hood));
    Assert.Equal(ExRefitState.None, hearth.RefitStateOf(Cap));
  }

  // Fails when a marked refit is clicked with its diagram again, which takes the mark off.
  [Fact]
  public void A_later_complete_goes_on_from_the_mark_and_the_stage_reached() {
    using SetupScene scene = Build(
      string.Join(
        ", ",
        Place,
        Complete($"\"refit\": \"{Hood}\", \"to\": 0"),
        Complete($"\"refit\": \"{Hood}\", \"to\": 1"),
        Complete($"\"refit\": \"{Hood}\""),
        Complete($"\"refit\": \"{Hood}\""),
        Complete($"\"refit\": \"{Cap}\"")
      )
    );

    Assert.Equal(ExRefitState.Complete, Hearth(scene).RefitStateOf(Hood));
    Assert.Equal(ExRefitState.Complete, Hearth(scene).RefitStateOf(Cap));
  }

  // Fails when a place or a drawn block passes its refit over.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_placed_and_a_drawn_hearth_take_a_refit(bool drawn) {
    string keys =
      "\"id\": \"host\", \"code\": \"setuprefit:hearth\", \"complete\": \"all\", \"refit\": \""
      + Hood
      + "\"";
    using SetupScene scene = drawn
      ? Build(
        "",
        "\"layout\": {\"legend\": {\"H\": {"
          + keys
          + "}, \"h\": {\"cells\": \"host\"}}, \"layers\": {\"1\": [\"Hh\"]}}"
      )
      : Build("{\"place\": {" + keys + ", \"at\": [0, 0, 0]}}");

    Assert.Equal(ExRefitState.Complete, Hearth(scene).RefitStateOf(Hood));
  }

  // Fails when the machine's refusal of the mark is passed over.
  [Fact]
  public void A_refit_whose_need_is_not_built_fails_the_step() {
    Assert.Equal(
      $"t.json: steps[1]: refit {Cap} of (0, 0, 0) was not marked: exlib-refit-need.",
      Refused(Place + ", " + Complete($"\"refit\": \"{Cap}\""))
    );
  }

  // Fails when a stage or a refit the block lacks is read as another.
  [Theory]
  [InlineData(
    "\"refit\": \"setuprefit:flue\"",
    "has no refit setuprefit:flue; its refits are setuprefit:hood, setuprefit:cap."
  )]
  [InlineData(
    "\"refit\": \"setuprefit:hood\", \"to\": 3",
    "\"to\" 3 is not a stage of the refit setuprefit:hood: 0 to 2, or sheets, collar."
  )]
  [InlineData(
    "\"refit\": \"setuprefit:hood\", \"to\": \"lid\"",
    "\"to\" lid is not a stage of the refit setuprefit:hood: 0 to 2, or sheets, collar."
  )]
  public void An_unknown_refit_or_stage_fails_the_step(string keys, string why) {
    Assert.EndsWith(why, Refused(Place + ", " + Complete(keys)));
    Assert.EndsWith(
      why,
      Assert.Throws<StepFailure>(() => new Live(Bill).Run(keys)).Message
    );
  }

  // Fails when a stage name is taken without a refit, or a placed block's refit without a complete.
  [Fact]
  public void The_reader_ties_a_refit_to_its_complete() {
    string Fault(string steps, string extra = "") =>
      Assert.ThrowsAny<Exception>(() => File(steps, extra)).Message;

    Assert.EndsWith(
      "takes \"all\" or a whole number.",
      Fault(Place + ", " + Complete("\"to\": \"sheets\""))
    );
    Assert.EndsWith(
      "goes with \"complete\".",
      Fault(Place.Replace("\"at\"", $"\"refit\": \"{Hood}\", \"at\""))
    );
    Assert.EndsWith(
      "goes with \"complete\".",
      Fault(
        "",
        "\"layout\": {\"legend\": {\"H\": {\"code\": \"setuprefit:hearth\", \"refit\": \""
          + Hood
          + "\"}}, \"layers\": {\"1\": [\"H\"]}}"
      )
    );
  }

  public static TheoryData<string> Billed => [.. Bill.Keys.Skip(1)];

  // Fails when the refit's stages, its tool or its diagram are not asked of the pack.
  [Theory]
  [MemberData(nameof(Billed))]
  public void A_pack_short_of_either_bill_fails_the_step(string code) {
    string steps = Place + ", " + Complete($"\"refit\": \"{Hood}\"");
    Build(steps, Pack(Bill)).Dispose();

    Assert.Contains(
      code.Replace("-iron", ""),
      Refused(steps, Pack(Short(code)))
    );
    Assert.Contains(
      code.Replace("-iron", ""),
      Assert
        .Throws<StepFailure>(() =>
          new Live(Short(code)).Run($"\"refit\": \"{Hood}\"")
        )
        .Message
    );
  }

  // Fails when the unplayed walk leaves out a refit's bill, diagram or stages, or draws a stage twice.
  [Theory]
  [InlineData("game:stick", "\"to\": 1", null)]
  [InlineData("game:stick", "\"to\": \"all\"", "game:stick")]
  [InlineData("game:plate", "\"to\": 1", "game:plate")]
  [InlineData("game:diagram-hood", "\"to\": 0", "game:diagram-hood")]
  [InlineData("game:wrench-iron", "\"to\": 1", "game:wrench")]
  [InlineData("game:wrench-iron", "\"to\": 0", null)]
  [InlineData("game:clay", "\"to\": \"all\"", null)]
  [InlineData("game:clay", "\"to\": 3", "is not a stage of the refit")]
  public void The_start_check_reads_the_bill_of_a_refit(
    string lacks,
    string to,
    string? fault
  ) {
    DirectoryInfo folder = Directory.CreateTempSubdirectory("exlib-refit-");
    try {
      string path = Path.Combine(folder.FullName, "t.json");
      System.IO.File.WriteAllText(
        path,
        Text(
          string.Join(
            ", ",
            Place,
            Complete($"\"refit\": \"{Hood}\", \"to\": 0"),
            Complete($"\"refit\": \"{Hood}\", {to}"),
            Complete($"\"refit\": \"{Hood}\", {to}")
          ),
          Pack(Short(lacks))
        )
      );
      using SetupStarts starts = SetupStarts.Load(
        folder.FullName,
        new SetupRunOptions {
          ModFolder = _ => Fixture,
          Recordings = "unread",
          ExlibVersion = "0.8.4",
          BeforeLoad = w => {
            Items(w);
            Classes(w);
          },
        }
      );
      IReadOnlyList<string> faults = starts.Faults(path);

      if (fault == null)
        Assert.Empty(faults);
      else
        Assert.Contains(faults, f => f.Contains(fault));
    } finally {
      folder.Delete(true);
    }
  }

  #endregion

  #region Live

  // The live steps over the fixture's hearth, a click of the scenario player made by the fake world's.
  private sealed class Live {
    public readonly LiveFixture Rig = new();
    public readonly List<string> Clicks;
    private readonly ScenarioCase _case;

    public Live(Dictionary<string, int> gathered) {
      TestWorld world = Rig.Test;
      Classes(world);
      world.LoadAssets([Fixture]);
      Items(world);
      _case = LiveFixture.Case("[]", "{" + Pack(gathered) + "}");
      Rig.Context.Pack = SetupPack.Start(_case.Model, _ => null);
      Clicks = Rig.HandClicks();
    }

    public SetupPack Pack => Rig.Context.Pack!;

    public ExRightClickConstructable Hearth =>
      Rig
        .Test.GetBlockEntity(LiveFixture.Origin)!
        .GetBehavior<ExRightClickConstructable>()!;

    public void Run(string keys) {
      IReadOnlyList<SetupStep> steps = LiveFixture
        .Case("[" + Place + ", " + Complete(keys) + "]")
        .Model.Steps;
      Rig.Run([steps[0]]);
      // The uninitialised player only stands for a joined one; placing would ask it for the server.
      Rig.Context.Player = (ScenarioPlayer)
        RuntimeHelpers.GetUninitializedObject(typeof(ScenarioPlayer));
      Rig.Run([steps[1]]);
    }
  }

  // Fails when the live walk stops at the base, skips the mark, or keeps the diagram and the tool.
  [Theory]
  [InlineData("", 2, 0, 0)]
  [InlineData(", \"to\": \"sheets\"", 1, 1, 0)]
  [InlineData(", \"to\": 0", 0, 1, 3)]
  public void The_live_walk_marks_the_refit_and_pays_its_stages(
    string to,
    int built,
    int sticks,
    int plates
  ) {
    var live = new Live(Bill);

    live.Run($"\"refit\": \"{Hood}\"{to}");

    string[] clicks =
    [
      "2 stick",
      "1 diagram-hood",
      "1 wrench-iron, 3 plate",
      "1 stick",
    ];
    Assert.Equal(clicks.Take(2 + built), live.Clicks);
    Assert.Equal(built, live.Hearth.RefitStagesBuilt(Hood));
    Assert.NotEqual(ExRefitState.None, live.Hearth.RefitStateOf(Hood));
    Assert.Equal(1, live.Pack.Held("game:diagram-hood"));
    Assert.Equal(1, live.Pack.Held("game:wrench-iron"));
    Assert.Equal(sticks, live.Pack.Held("game:stick"));
    Assert.Equal(plates, live.Pack.Held("game:plate"));
  }

  // Fails when the machine's refusal of the mark is passed over.
  [Fact]
  public void The_live_walk_fails_on_a_refit_whose_need_is_not_built() {
    var bill = new Dictionary<string, int>(Bill) { ["game:diagram-cap"] = 1 };

    Assert.Equal(
      $"refit {Cap} of [0, 0, 0] was not marked: exlib-refit-need.",
      Assert
        .Throws<StepFailure>(() => new Live(bill).Run($"\"refit\": \"{Cap}\""))
        .Message
    );
  }

  // Fails when a break at a refit's stage gives the pack less than the two bills, or a lost stack is not
  // missed.
  [Theory]
  [InlineData("", null, 3, 3)]
  [InlineData(", \"to\": 1", null, 3, 3)]
  [InlineData(", \"to\": 1", "plate", 3, 0)]
  public void A_broken_refit_gives_both_bills_to_the_pack(
    string to,
    string? lost,
    int sticks,
    int plates
  ) {
    var live = new Live(Bill);
    live.Run($"\"refit\": \"{Hood}\"{to}");
    TestWorld world = live.Rig.Test;

    world.Accessor.BreakBlock(LiveFixture.Origin, world.Player().Player);
    long id = 1;
    Entity[] spawned =
    [
      .. world
        .Drops.Where(d => d.Collectible.Code.Path != lost)
        .Select(d =>
        {
          var item = new EntityItem { EntityId = id++, Itemstack = d };
          item.Pos.SetPos(LiveFixture.Origin.ToVec3d().Add(0.5, 0.5, 0.5));
          return item;
        }),
    ];
    world
      .World.GetEntitiesInsideCuboid(
        Arg.Any<BlockPos>(),
        Arg.Any<BlockPos>(),
        Arg.Any<ActionConsumable<Entity>>()
      )
      .Returns(spawned);
    PackLedger.GiveSpawns(live.Rig.Context);

    Assert.Equal(sticks, live.Pack.Held("game:stick"));
    Assert.Equal(plates, live.Pack.Held("game:plate"));
  }

  #endregion
}

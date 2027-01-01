using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The help law against small machines whose help and clicks disagree one way each, and
/// one whose help and clicks agree.</summary>
public class HelpLawTests {
  private static readonly System.Reflection.Assembly[] Exlib =
  [
    typeof(BlockStructureFiller).Assembly,
  ];

  private static readonly Cuboidf Slab = new(0f, 0f, 0f, 1f, 0.5f, 1f);
  private static readonly Cuboidf Tap = new(
    0.25f,
    0.5f,
    0.25f,
    0.75f,
    1f,
    0.75f
  );
  private static readonly Cuboidf Bell = new(0f, 0.5f, 0f, 0.2f, 1f, 0.2f);
  private static readonly Cuboidf Gear = new(0.8f, 0.5f, 0.8f, 1f, 1f, 1f);
  private static readonly Cuboidf Valve = new(0f, 0.5f, 0.8f, 0.2f, 1f, 1f);

  private static void Prepare(TestWorld world) {
    world.RegisterClass("test-switchboard", typeof(Switchboard));
    world.RegisterClass("test-windowed", typeof(Windowed));
    world.RegisterItem("test:plank");
    world.RegisterItem("test:nail");
    RegisterFlames(world);
  }

  private const string Torch = "game:torch-probe-lit-up";
  private const string Firestarter = "game:firestarter";

  private static void RegisterFlames(TestWorld world) {
    var torch = TestBlocks.Configure(
      new BlockTorch(),
      Torch,
      940,
      ("state", "lit")
    );
    var canIgnite = new BlockBehaviorCanIgnite(torch);
    torch.BlockBehaviors = [canIgnite];
    torch.CollectibleBehaviors = [canIgnite];
    world.Register(torch);
    torch.OnLoaded(world.Api);
    var firestarter = new ItemFirestarter {
      Code = new AssetLocation(Firestarter),
      ItemId = 7001,
      Durability = 10,
      Attributes = JsonObject.FromJson("{\"igniteAnimation\":\"startfire\"}"),
    };
    world.Register(firestarter);
    firestarter.OnLoadedNative(world.Api);
    firestarter.OnLoaded(world.Api);
  }

  private sealed class HighRoll : Random {
    public override double NextDouble() => 0.9;
  }

  // A machine whose tap, and nothing else, lights after four seconds of flame on the looked-at box.
  private static ExBlockDef Kindled(string flame) =>
    Machine("kindled", [], [])
      .Attribute("lights", new JArray("tap"))
      .Attribute("stacks", new JArray(flame))
      .Attribute(
        "lines",
        new JArray(
          new JObject {
            ["id"] = "tap",
            ["action"] = "test:light",
            ["key"] = "shift",
          }
        )
      );

  private static BlockLaws.Law Run(ExBlockDef def) =>
    HelpLaw.Run(BlockLaws.Stand([def], Exlib, Prepare), "test");

  private static JArray Table() =>
    new(
      new[]
      {
        ("tap", "hud"),
        ("bell", "hud"),
        ("gear", "part"),
        ("valve", "hud"),
      }.Select(r => new JObject {
        ["id"] = r.Item1,
        ["kind"] = r.Item2,
        ["alsoIds"] = new JArray(),
        ["stage"] = 0,
      })
    );

  private static ExBlockDef Machine(
    string code,
    string[] acts,
    string[] errors,
    params (string Id, string Action)[] lines
  ) => Machine(code, acts, errors, [], lines);

  private static ExBlockDef Machine(
    string code,
    string[] acts,
    string[] errors,
    string[] opens,
    params (string Id, string Action)[] lines
  ) {
    var principal = new CellBoxes(
      [Slab],
      [Slab, Tap, Bell, Gear, Valve],
      [
        new ControlBox("tap", Tap),
        new ControlBox("bell", Bell),
        new ControlBox("gear", Gear),
        new ControlBox("valve", Valve),
      ]
    );
    var row = new JObject();
    principal.WriteTo(row);
    return ExBlockDef
      .Create("test", code)
      .Class("test-switchboard")
      .EntityClass("test-windowed")
      .SideVariant()
      .FillerOffsets([new FillerCellSpec(1, 0, 0)])
      .Attribute("controls", Table())
      .Attribute("principalCell", row)
      .Attribute("acts", new JArray(acts))
      .Attribute("errors", new JArray(errors))
      .Attribute("opens", new JArray(opens))
      .Attribute(
        "lines",
        new JArray(
          lines.Select(l => new JObject {
            ["id"] = l.Id,
            ["action"] = l.Action,
          })
        )
      );
  }

  private static bool Names(BlockLaws.Law law, params string[] parts) =>
    law.Findings.Any(f => parts.All(f.Contains));

  // Fails when the law stops asking a control that answers an empty hand for a help line.
  [Fact]
  [PlantedDefect(typeof(HelpLaw), nameof(HelpLaw.Run))]
  public void A_control_that_answers_an_empty_hand_with_no_help_line_is_named() {
    BlockLaws.Law law = Run(
      Machine("silent", ["valve", "tap"], [], ("tap", "test:tap"))
    );

    Assert.Equal(1, law.Blocks);
    Assert.Single(law.Findings);
    Assert.True(
      Names(law, "control valve", "offers no help line", "up", "north")
    );
  }

  // Fails when the law stops clicking the lines a part or a box with no id offers.
  [Fact]
  [PlantedDefect(typeof(HelpLaw), nameof(HelpLaw.Run))]
  public void A_line_on_a_part_whose_click_changes_nothing_is_named() {
    BlockLaws.Law law = Run(Machine("spins", [], [], ("gear", "test:spin")));

    Assert.Single(law.Findings);
    Assert.True(
      Names(law, "\"test:spin\"", "control gear", "(part)", "up face")
    );
  }

  // Fails when the law stops clicking the lines a control offers, or counts an ingame error as a
  // change.
  [Fact]
  [PlantedDefect(typeof(HelpLaw), nameof(HelpLaw.Run))]
  public void A_line_on_a_control_whose_click_changes_nothing_is_named() {
    BlockLaws.Law law = Run(
      Machine(
        "idle",
        ["valve"],
        ["bell"],
        ("tap", "test:take"),
        ("bell", "test:ring"),
        ("valve", "test:open")
      )
    );

    Assert.Equal(2, law.Findings.Count(f => f.Contains("changed nothing")));
    Assert.True(Names(law, "\"test:take\"", "control tap"));
    Assert.True(Names(law, "\"test:ring\"", "control bell"));
    Assert.DoesNotContain(law.Findings, f => f.Contains("test:open"));
  }

  // Fails when the law asks a control that refuses an empty hand, a held-item control, for a line, or
  // judges a line that works.
  [Fact]
  [PlantedDefect(typeof(HelpLaw), nameof(HelpLaw.Run))]
  public void Lines_that_work_and_controls_that_refuse_are_left_alone() {
    BlockLaws.Law law = Run(Machine("tidy", ["tap"], [], ("tap", "test:tap")));

    Assert.Equal(1, law.Blocks);
    Assert.True(law.Cases > 0);
    Assert.Empty(law.Findings);
  }

  // Fails when the law stops counting a click that reaches the station's window toggle as an answer
  // to the line that opens the window, or counts a click that does not reach it.
  [Fact]
  [PlantedDefect(typeof(HelpLaw), nameof(HelpLaw.Run))]
  public void A_line_that_opens_a_station_window_is_answered_at_the_toggle() {
    BlockLaws.Law law = Run(
      Machine(
        "opener",
        [],
        [],
        ["valve"],
        ("valve", "test:open"),
        ("bell", "test:shut")
      )
    );

    Assert.Single(law.Findings);
    Assert.True(Names(law, "\"test:shut\"", "control bell"));
  }

  // Fails when a place line that lists no items is clicked empty-handed instead of judged by a
  // placeable block landing, or when a landing is not what answers it.
  [Fact]
  [PlantedDefect(typeof(HelpLaw), nameof(HelpLaw.Run))]
  public void A_place_line_with_no_items_is_answered_when_a_block_lands() {
    BlockLaws.Law law = Run(
      Machine(
        "placer",
        [],
        [],
        ("bell", "test:bench-place"),
        ("tap", "test:bench-put")
      )
    );

    Assert.Single(law.Findings);
    Assert.True(Names(law, "\"test:bench-put\"", "control tap"));
  }

  // Fails when a cell that declares no selection box is left unclicked, so the lines it offers
  // are never asked to change anything.
  [Fact]
  [PlantedDefect(typeof(HelpLaw), nameof(HelpLaw.Run))]
  public void A_line_on_a_cell_with_no_selection_box_is_still_judged() {
    var row = new JObject();
    new CellBoxes([Slab], [], [new ControlBox("tap", Tap)]).WriteTo(row);
    ExBlockDef def = Machine("bare", [], [], ("", "test:flat"))
      .Attribute("principalCell", row);

    BlockLaws.Law law = Run(def);

    Assert.True(Names(law, "\"test:flat\"", "box with no id"));
  }

  // Fails when a line is clicked without the stacks listed beside it under its action, or with those of
  // another action.
  [Fact]
  [PlantedDefect(typeof(HelpLaw), nameof(HelpLaw.Run))]
  public void A_line_is_clicked_with_the_stacks_of_its_own_action_carried() {
    ExBlockDef def = Machine(
        "payer",
        [],
        [],
        ("tap", "test:pay"),
        ("tap", "test:pay"),
        ("bell", "test:lone"),
        ("bell", "test:other")
      )
      .Attribute(
        "stacks",
        new JArray("test:plank", "test:nail", "test:plank", "test:nail")
      )
      .Attribute("needsNail", new JArray("tap", "bell"));

    BlockLaws.Law law = Run(def);

    Assert.DoesNotContain(law.Findings, f => f.Contains("\"test:pay\""));
    Assert.True(Names(law, "\"test:lone\"", "control bell"));
  }

  #region Held flames

  // Fails when a flame line is pressed as another click or held too short (mutants: Press's flame branch
  // dropped, IgniteSeconds 1), or the firestarter rolls (mutant: Light's Returns(new LowRoll()) dropped).
  [Theory]
  [InlineData(Torch)]
  [InlineData(Firestarter)]
  [PlantedDefect(typeof(HelpLaw), nameof(HelpLaw.Run))]
  public void A_flame_line_is_held_on_the_box_it_is_aimed_at(string flame) {
    BlockLaws.Law law = HelpLaw.Run(
      BlockLaws.Stand(
        [Kindled(flame)],
        Exlib,
        world => {
          Prepare(world);
          world.World.Rand.Returns(new HighRoll());
        }
      ),
      "test"
    );

    Assert.True(law.Cases > 0);
    Assert.Empty(law.Findings);
  }

  // Fails when a flame is held for a line that is not shown (mutant: the IsFlame filter in Named dropped), or its
  // line is pressed with an empty hand instead (mutant: the continue on a line left with no stack dropped).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_flame_line_that_is_not_shown_is_not_clicked(bool hidden) {
    using TestWorld world = BlockLaws.Stand(
      [
        Machine("unlit", [], [])
          .Attribute("lights", new JArray())
          .Attribute("stacks", new JArray(Firestarter))
          .Attribute(
            "lines",
            new JArray(
              new JObject
              {
                ["id"] = "",
                ["action"] = "test:light",
                ["key"] = "shift",
                ["hidden"] = hidden,
              }
            )
          ),
      ],
      Exlib,
      Prepare
    );
    Block block = world.World.Blocks.First(b =>
      b?.Code is { Domain: "test" } code && code.Path.StartsWith("unlit")
    );
    BlockLaws.EntityCase step = InteractionLaw.StandUp(
      world,
      block,
      new BlockPos(0, 16, 0),
      BlockLaws.Solid(world),
      null,
      null
    )!;

    Assert.Equal(
      !hidden,
      InteractionLaw
        .Clicks(world, InteractionLaw.User(world).Player, step)
        .Any(c => c.Keys == InteractionLaw.Keys.Sneak)
    );
  }

  // Fails when a held flame leaves the world's roll replaced or its box looked at (mutant: either line of the
  // finally in Light dropped).
  [Fact]
  public void A_held_flame_puts_back_the_roll_and_looks_away() {
    using TestWorld world = BlockLaws.Stand([Kindled(Torch)], Exlib, Prepare);
    Block block = world.World.Blocks.First(b =>
      b?.Code is { Domain: "test" } code && code.Path.StartsWith("kindled")
    );
    TestPlayer player = InteractionLaw.User(world);
    BlockLaws.EntityCase step = InteractionLaw.StandUp(
      world,
      block,
      new BlockPos(0, 16, 0),
      BlockLaws.Solid(world),
      null,
      null
    )!;
    Random roll = world.World.Rand;

    InteractionLaw.Press(
      world,
      player,
      step,
      new InteractionLaw.Click(
        new Vec3i(),
        InteractionLaw.Keys.Sneak,
        world.World.GetBlock(new AssetLocation(Torch)),
        1,
        "test:light"
      ),
      judged: false
    );

    Assert.Same(roll, world.World.Rand);
    Assert.Null(player.Player.CurrentBlockSelection);
  }

  // Fails when the dump clicks a flame with nothing looked at, or leaves it looked at for the wrench
  // (mutants: the LookAt or the LookAway in ClickDump's Make dropped).
  [Fact]
  public void The_click_dump_looks_at_what_it_holds_a_flame_to() {
    SortedDictionary<string, string[]> dump = ClickDump.Run(
      () =>
        BlockLaws.Stand(
          [Kindled(Torch).Attribute("peeks", true)],
          Exlib,
          Prepare
        ),
      "test",
      [],
      [],
      [],
      new SortedSet<string>(),
      new Dictionary<string, string[]> { ["kindled"] = [Torch] }
    );

    Assert.Contains(
      dump["kindled"],
      row => row.Contains("| tap |") && row.Contains(Torch)
    );
    Assert.DoesNotContain(
      dump["kindled"],
      row =>
        row.Contains("| tap |") && row.Contains(Torch) && row.Contains("takes")
    );
    Assert.DoesNotContain(
      dump["kindled"],
      row => row.Contains("wrench") && row.Contains("server takes")
    );
  }

  #endregion

  #region Text and icon rows

  private static readonly HashSet<string> Tools =
  [
    "shovel",
    "hammer",
    "wrench",
    "iron hammer",
  ];

  private static List<(string Name, string? Tool)> Stacks(
    params (string Name, string? Tool)[] stacks
  ) => [.. stacks];

  // Fails when the row named is dropped from the law, or any other row also reads the input.
  [Theory]
  [InlineData("Lower the top roll to working position", "HT1")]
  [InlineData("Take the key, then the face", "HT2")]
  [InlineData("Open or shut the door", "HT3")]
  [InlineData("Add coke up to 8", "HT4")]
  [InlineData("Free stuck stock (wrench)", "HT5")]
  [InlineData("Click to fix the part", "HT6")]
  [InlineData("Hold to feed the cut", "HT6")]
  [InlineData("Lift the leaf when lit", "HT7")]
  [InlineData("The job's diagram in off hand", "HT8")]
  [InlineData("Needs the lever", "HT8")]
  [InlineData("Pull the lever: one cut", "HT9")]
  [InlineData("Set it up on the bed by it", "HT10")]
  public void Each_text_row_names_only_its_own_input(string text, string row) =>
    Assert.Equal([row], HelpLaw.TextFindings(text, Tools));

  // Fails when the exempt parenthesis is read as text: counted in HT1, a bracket for HT5, "hold"
  // for HT6, "off hand" for HT8.
  [Theory]
  [InlineData("Drive in a plate (hammer in off hand)")]
  [InlineData("Feed the cut (hold)")]
  [InlineData("Set it on the bed by it (hold)")]
  [InlineData("Fit the part")]
  public void The_exempt_parenthesis_and_a_clean_line_break_no_text_row(
    string text
  ) => Assert.Empty(HelpLaw.TextFindings(text, Tools));

  // Fails when a parenthesis naming no tool word is exempted.
  [Fact]
  public void An_off_hand_parenthesis_naming_no_tool_is_a_bracket() =>
    Assert.Equal(
      ["HT5"],
      HelpLaw.TextFindings("Fit it (bucket in off hand)", Tools)
    );

  // Fails when the HT8 row is dropped from the public rows, which every help key of a mod is read through.
  [Fact]
  [PlantedDefect(typeof(HelpLaw), nameof(HelpLaw.TextFindings))]
  public void Text_findings_name_ht8() =>
    Assert.Equal(["HT8"], HelpLaw.TextFindings("Needs a key", Tools));

  // Fails when HI1 is dropped, or reads a line whose stacks could show the tool.
  [Fact]
  public void A_tool_named_in_words_with_no_stack_to_show_it_is_named() {
    Assert.Equal(
      ["HI1"],
      HelpLaw.IconRows("Dig with a shovel", Stacks(), Tools)
    );
    Assert.Empty(
      HelpLaw.IconRows("Dig with a shovel", Stacks(("Flint", null)), Tools)
    );
  }

  // Fails when HI2 is dropped, or reads a name the stacks do not show.
  [Fact]
  public void An_item_named_in_words_that_its_own_stacks_show_is_named() {
    Assert.Equal(
      ["HI2"],
      HelpLaw.IconRows("Add charcoal", Stacks(("Charcoal", null)), Tools)
    );
    Assert.Empty(
      HelpLaw.IconRows("Add fuel", Stacks(("Charcoal", null)), Tools)
    );
  }

  // Fails when HI3 is dropped, or names a line whose stacks are not the off-hand tool.
  [Fact]
  public void An_off_hand_tool_the_stacks_show_is_named() {
    Assert.Equal(
      ["HI3"],
      HelpLaw.IconRows(
        "Fit the gear (hammer in off hand)",
        Stacks(("Iron hammer", "hammer")),
        Tools
      )
    );
    Assert.Empty(
      HelpLaw.IconRows(
        "Fit the gear (hammer in off hand)",
        Stacks(("Iron gear", null)),
        Tools
      )
    );
  }

  // Fails when the law stops reading the text of a line it finds on a box, or reads it without the row id.
  [Fact]
  [PlantedDefect(typeof(HelpLaw), nameof(HelpLaw.Run))]
  public void A_line_whose_text_breaks_a_row_is_named() {
    BlockLaws.Law law = Run(
      Machine("wordy", ["tap"], [], ("tap", "Click to fix the part"))
    );

    Assert.Single(law.Findings);
    Assert.True(Names(law, "\"Click to fix the part\"", "HT6"));
  }

  // Fails when a help line naming sneak or sprint passes, one naming shift is reported, or a line is
  // reported once per face.
  [Fact]
  [PlantedDefect(typeof(HelpLaw), nameof(HelpLaw.Run))]
  public void A_line_that_names_a_body_key_is_named_once() {
    ExBlockDef def = Machine("ducks", ["tap", "bell", "valve"], [])
      .Attribute(
        "lines",
        new JArray(
          new JObject {
            ["id"] = "tap",
            ["action"] = "test:tap",
            ["key"] = "sneak",
          },
          new JObject {
            ["id"] = "bell",
            ["action"] = "test:ring",
            ["keys"] = new JArray("shift", "sprint"),
          },
          new JObject {
            ["id"] = "valve",
            ["action"] = "test:turn",
            ["key"] = "shift",
          }
        )
      );

    BlockLaws.Law law = Run(def);

    Assert.Equal(2, law.Findings.Count);
    Assert.True(Names(law, "\"test:tap\"", "body key sneak"));
    Assert.True(Names(law, "\"test:ring\"", "body key sprint"));
  }

  #endregion

  private sealed class Windowed : BlockEntityMachineStation {
    protected override MachineSlotSpec[] SlotSpecs => [];

    public override string InventoryClassName => "test-windowed";
  }

  private sealed class Switchboard : BlockFilledMegastructure, IIgnitable {
    public EnumIgniteState OnTryIgniteBlock(
      EntityAgent byEntity,
      BlockPos pos,
      float secondsIgniting
    ) {
      string? aimed = (byEntity as EntityPlayer)
        ?.Player
        ?.CurrentBlockSelection
        ?.SelectionBoxId;
      if (!Lists("lights", aimed))
        return EnumIgniteState.NotIgnitable;
      return secondsIgniting >= 4f
        ? EnumIgniteState.IgniteNow
        : EnumIgniteState.Ignitable;
    }

    public void OnTryIgniteBlockOver(
      EntityAgent byEntity,
      BlockPos pos,
      float secondsIgniting,
      ref EnumHandling handling
    ) {
      handling = EnumHandling.PreventDefault;
      byEntity.World.PlaySoundAt(
        new AssetLocation("game:sounds/effect/latch"),
        pos,
        0,
        (byEntity as EntityPlayer)?.Player
      );
    }

    public EnumIgniteState OnTryIgniteStack(
      EntityAgent byEntity,
      BlockPos pos,
      ItemSlot slot,
      float secondsIgniting
    ) => EnumIgniteState.NotIgnitable;

    private bool Lists(string key, string? id) =>
      id != null && Attributes[key].AsArray<string>()?.Contains(id) == true;

    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) {
      string? id = blockSel.SelectionBoxId;
      // "peeks" takes a flame click with nothing looked at, and any other click with something looked at.
      if (
        Attributes["peeks"].AsBool()
        && FlameLaw.IsFlame(
          byPlayer.InventoryManager.ActiveHotbarSlot?.Itemstack?.Collectible
        ) == (byPlayer.CurrentBlockSelection == null)
      )
        return true;
      if (Lists("acts", id)) {
        world.PlaySoundAt(
          new AssetLocation("game:sounds/effect/latch"),
          blockSel.Position,
          0,
          byPlayer
        );
        return true;
      }
      if (
        Lists("opens", id)
        && world.BlockAccessor.GetBlockEntity(blockSel.Position)
          is BlockEntityMachineStation station
      ) {
        station.ToggleWindow(byPlayer);
        return true;
      }
      if (Lists("errors", id)) {
        (byPlayer as IServerPlayer)?.SendIngameError("test-jammed");
        return true;
      }
      if (
        Lists("needsNail", id)
        && byPlayer
          .InventoryManager.GetHotbarInventory()[1]
          .Itemstack?.Collectible.Code.Path == "nail"
      ) {
        world.PlaySoundAt(
          new AssetLocation("game:sounds/effect/latch"),
          blockSel.Position,
          0,
          byPlayer
        );
        return true;
      }
      return false;
    }

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(
      IWorldAccessor world,
      BlockSelection selection,
      IPlayer forPlayer
    ) {
      string[] stacks = Attributes["stacks"].AsArray<string>() ?? [];
      return
      [
        .. Attributes["lines"]
          .AsArray()
          .Select((line, at) => (line, at))
          .Where(l =>
            l.line["id"].AsString() == (selection.SelectionBoxId ?? "")
          )
          .Select(l => new WorldInteraction
          {
            ActionLangCode = l.line["action"].AsString(),
            MouseButton = EnumMouseButton.Right,
            HotKeyCode = l.line["key"].AsString(),
            HotKeyCodes = l.line["keys"].AsArray<string>(),
            Itemstacks =
              l.at < stacks.Length
                ?
                [
                  world.GetItem(new AssetLocation(stacks[l.at])) is { } item
                    ? new ItemStack(item)
                    : new ItemStack(
                      world.GetBlock(new AssetLocation(stacks[l.at]))
                    ),
                ]
                : [],
            GetMatchingStacks = l.line["hidden"].AsBool()
              ? (_, _, _) => null
              : null,
          }),
      ];
    }
  }
}

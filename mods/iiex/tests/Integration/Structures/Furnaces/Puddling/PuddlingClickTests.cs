using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every click the puddling hearth answers over its working states, on both sides, against a
/// golden.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class PuddlingClickTests {
  private const string Golden =
    "mods/iiex/tests/Data/goldens/puddling-clicks.txt";

  private static readonly string[] States =
  [
    "unbuilt",
    "hot empty",
    "fettled",
    "charged cold",
    "melting",
    "boiling",
    "balls to draw",
    "worked out",
    "open tap",
    "open tap, bare bed",
    "set bath",
  ];

  private static readonly string[] Doors = ["shut", "small open", "main open"];

  private static readonly string[] Items =
  [
    "empty",
    "rabble",
    "paddle",
    "crowbar",
    "chisel",
    "clay",
    "short clay",
    "fettle",
    "short fettle",
    "pig",
    "chunk",
    "casing iron",
    "held block",
    "stick",
  ];

  // Up is the cell's height over the principal and East its step along x; null Up is a click on the
  // principal's own cell, -1 the bed's cell.
  private static readonly (
    string Name,
    int? Up,
    int East,
    string? Box
  )[] Targets =
  [
    ("bed cell", -1, 0, BlockPuddlingHearth.BedControl),
    ("own bed", null, 0, BlockPuddlingHearth.BedControl),
    ("opening, main leaf", 1, 0, BlockPuddlingHearth.MainDoorControl),
    ("opening, small door", 1, 0, BlockPuddlingHearth.SmallDoorControl),
    ("leaf cell", 2, 0, BlockPuddlingHearth.MainDoorControl),
    ("lever", 3, 0, BlockPuddlingHearth.LeverControl),
    ("lever chain", 2, 1, BlockPuddlingHearth.LeverControl),
    ("tap", null, 0, BlockPuddlingHearth.TapControl),
    ("board", 1, 1, BlockPuddlingHearth.BoardControl),
    ("body", null, 0, null),
  ];

  private static readonly (string Name, bool Shift, bool Ctrl)[] Keys =
  [
    ("", false, false),
    ("+shift", true, false),
    ("+ctrl", false, true),
  ];

  // Fails when a click of the table is answered otherwise than recorded (mutants: TryFettle takes fettle over
  // an open tap; the unbuilt rule registered after the construction).
  [Fact]
  public void Every_click_over_the_working_states_answers_as_recorded() {
    var text = new StringBuilder();
    foreach (string state in States)
      foreach (string doors in state == "unbuilt" ? Doors[..1] : Doors)
        foreach (var target in Targets) {
          var answers = new List<(string Outcome, string Click)>();
          foreach (string item in Items)
            answers.AddRange(Answers(state, doors, target, item));
          text.Append($"{state} | {doors} | {target.Name}\n");
          foreach (var group in answers.GroupBy(a => a.Outcome))
            text.Append(
              $"  {group.Key} <= {string.Join(", ", group.Select(a => a.Click))}\n"
            );
        }

    string actual = text.ToString();
    string golden = DefinitionGoldens.SolutionRelative(Golden);
    if (DefinitionGoldens.WriteRequested)
      File.WriteAllText(golden, actual);

    string[] recorded = File.ReadAllLines(golden);
    string[] now = actual.TrimEnd('\n').Split('\n');
    string[] moved =
    [
      .. Enumerable
        .Range(0, Math.Max(recorded.Length, now.Length))
        .Where(i => recorded.ElementAtOrDefault(i) != now.ElementAtOrDefault(i))
        .Take(10)
        .Select(i =>
          $"line {i + 1}: recorded '{recorded.ElementAtOrDefault(i)}' now '{now.ElementAtOrDefault(i)}'"
        ),
    ];
    Assert.True(moved.Length == 0, string.Join('\n', moved));
  }

  // Fails when the lever's cells offer nothing, or offer the small door's verb.
  [Theory]
  [InlineData(1, 2)]
  [InlineData(0, 3)]
  [InlineData(1, 3)]
  public void The_lever_and_its_chain_offer_the_main_door(int east, int up) {
    PuddlingTapTests.Rig rig = PuddlingTapTests.StoodComplete();
    BlockEntityPuddlingFurnace furnace = rig.Furnace;
    var principal = new BlockSelection {
      Position = furnace.Pos.Copy(),
      SelectionBoxId = BlockPuddlingHearth.LeverControl,
    };
    string[] Help() =>
      [
        .. ((IFillerInteractionTarget)furnace.Block)
          .GetFillerInteractionHelp(
            rig.World.World,
            principal,
            null!,
            furnace.Pos.AddCopy(east, up, 0)
          )
          .Select(wi => wi.ActionLangCode),
      ];

    Assert.Equal([IiexLang.ChargedoorHelpOpen], Help());
    furnace.ToggleMain();
    Assert.Equal([IiexLang.ChargedoorHelpShut], Help());
  }

  // One entry for the item when every key combination answers alike, else one a combination.
  private static IEnumerable<(string Outcome, string Click)> Answers(
    string state,
    string doors,
    (string Name, int? Up, int East, string? Box) target,
    string item
  ) {
    var answers = Keys.Select(k =>
        (
          Outcome: $"client {Click(state, doors, target, item, k, EnumAppSide.Client)}; "
            + $"server {Click(state, doors, target, item, k, EnumAppSide.Server)}",
          Click: item + k.Name
        )
      )
      .ToArray();
    return answers.Select(a => a.Outcome).Distinct().Count() == 1
      ? [(answers[0].Outcome, item)]
      : answers;
  }

  private static string Click(
    string state,
    string doors,
    (string Name, int? Up, int East, string? Box) target,
    string item,
    (string Name, bool Shift, bool Ctrl) keys,
    EnumAppSide side
  ) {
    PuddlingTapTests.Rig rig = PuddlingTapTests.Stood();
    BlockEntityPuddlingFurnace furnace = rig.Furnace;
    TestWorld world = rig.World;
    world.World.ElapsedMilliseconds.Returns(60_000L);
    world.World.Rand.Returns(new Random(1));
    foreach (
      string path in new[]
      {
        ItemPig.ChunkCode,
        WroughtBallItemDefinitions.Code,
        FettleItemDefinitions.Code,
      }
    )
      world.RegisterItem("iiex:" + path);

    using IDisposable? construction = Stage(rig, state);
    if (doors == "small open")
      furnace.ToggleSmall();
    if (doors == "main open")
      furnace.ToggleMain();

    ItemStack? stack = Stack(world, item);
    IServerPlayer player = PuddlingTapTests.Player(stack);
    player.Entity.Controls.ShiftKey = keys.Shift;
    player.Entity.Controls.CtrlKey = keys.Ctrl;
    if (item == "chisel") {
      var hammer = new DummySlot(
        new ItemStack(Tool(world, "game:hammer-iron", EnumTool.Hammer))
      );
      player.Entity.LeftHandItemSlot.Returns(hammer);
    }
    var given = new List<string>();
    player
      .InventoryManager.TryGiveItemstack(Arg.Any<ItemStack>())
      .Returns(call => {
        ItemStack stack = call.Arg<ItemStack>();
        given.Add($"given {stack.StackSize}x{stack.Collectible.Code.Path}");
        stack.StackSize = 0;
        return true;
      });
    world.World.Side.Returns(side);

    string before = Snapshot(furnace, stack);
    var selection = new BlockSelection {
      Position = furnace.Pos.Copy(),
      SelectionBoxId = target.Box,
    };
    bool taken = target.Up is not { } up
      ? furnace.Block.OnBlockInteractStart(world.World, player, selection)
      : ((IFillerInteractionTarget)furnace.Block).OnFillerInteractStart(
        world.World,
        player,
        selection,
        up < 0 ? furnace.BedCell : furnace.Pos.AddCopy(target.East, up, 0)
      );

    var outcome = new List<string> { taken ? "takes" : "passes" };
    outcome.AddRange(
      player
        .ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == "SendIngameError")
        .Select(c => $"[{c.GetArguments()[0]}]")
    );
    string after = Snapshot(furnace, player.Entity.RightHandItemSlot.Itemstack);
    outcome.AddRange(
      before
        .Split(';')
        .Zip(after.Split(';'))
        .Where(p => p.First != p.Second)
        .Select(p => p.Second)
    );
    outcome.AddRange(given);
    if (ControlPress.Holds(player, furnace.Pos))
      outcome.Add("press taken");
    return string.Join(' ', outcome);
  }

  private static IDisposable? Stage(PuddlingTapTests.Rig rig, string state) {
    BlockEntityPuddlingFurnace furnace = rig.Furnace;
    PuddlingHearth bed = rig.Bed;
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1500f);
    if (state == "unbuilt") {
      IDisposable built = BuiltClickRig.Stand(furnace, furnace.Block, 3);
      ReflectionHelpers.SetField(
        (ExRightClickConstruction)
          ReflectionHelpers.GetField(
            furnace.GetBehavior<ExRightClickConstructable>()!,
            "rcc"
          )!,
        "CurrentCompletedStage",
        0
      );
      furnace.GetBehavior<ExRightClickConstructable>()!.Api = furnace.Api;
      Assert.False(furnace.IsConstructed);
      return built;
    }
    if (state == "hot empty")
      return null;
    if (state == "open tap, bare bed") {
      furnace.SetPlugged(false);
      return null;
    }
    Assert.True(bed.TryFettle());
    if (state == "fettled")
      return null;
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        Assert.True(bed.TryChargePig(row));
    if (state == "charged cold")
      return null;
    if (state == "melting") {
      bed.MeltDown(0.5f);
      return null;
    }
    Assert.True(bed.MeltDown(1f));
    if (state == "set bath")
      bed.FreezeBath();
    if (state is "balls to draw" or "worked out" or "open tap") {
      PuddlingBoil.ToNature(bed);
      Assert.True(bed.TryRabble());
    }
    if (state is "worked out" or "open tap") {
      while (bed.BallsRemaining > 0 || bed.BallsOnBed > 0) {
        bed.TryRabble();
        bed.TryDrawBall();
      }
    }
    if (state == "open tap")
      furnace.SetPlugged(false);
    return null;
  }

  private static Item Tool(TestWorld world, string code, EnumTool tool) {
    Item item = world.RegisterItem(code);
    item.Tool = tool;
    item.Durability = 100;
    return item;
  }

  private static ItemStack? Stack(TestWorld world, string item) {
    ItemStack Of(string code, int size = 1) =>
      new(world.RegisterItem(code), size);
    return item switch {
      "empty" => null,
      "rabble" => Of("iiex:" + PuddlingToolItemDefinitions.RabbleCode),
      "paddle" => Of("iiex:" + PuddlingToolItemDefinitions.PaddleCode),
      "crowbar" => Of("game:crowbar-iron"),
      "chisel" => new(Tool(world, "game:chisel-iron", EnumTool.Chisel)),
      "clay" => Of("game:clay-fire", IiexValues.TapPlugClayCost + 1),
      "short clay" => Of("game:clay-fire", IiexValues.TapPlugClayCost - 1),
      "fettle" => Of(
        "iiex:" + FettleItemDefinitions.Code,
        FettleItemDefinitions.PerBed + 1
      ),
      "short fettle" => Of("iiex:" + FettleItemDefinitions.Code),
      "pig" => Of("iiex:" + ItemPig.Code, 2),
      "chunk" => Of("iiex:" + ItemPig.ChunkCode, 2),
      "casing iron" => Of("iiex:castplate-casing"),
      "held block" => new(
        TestBlocks.Configure(new Block(), "game:rock-granite", 906)
      ),
      _ => Of("game:stick"),
    };
  }

  private static string Snapshot(
    BlockEntityPuddlingFurnace furnace,
    ItemStack? hand
  ) {
    PuddlingHearth bed = furnace.Hearth;
    return string.Join(
      ';',
      $"main={furnace.MainDoorOpen}",
      $"small={furnace.SmallDoorOpen}",
      $"plugged={furnace.IsPlugged}",
      $"fettled={!bed.NeedsFettle}",
      $"pigs={bed.PigCount}",
      $"chunks={bed.ChunkCount}",
      $"balls={bed.BallsOnBed}/{bed.BallsRemaining}",
      $"bath={bed.HasBath}",
      $"working={furnace.Working}",
      $"hand={hand?.StackSize ?? 0}",
      $"wear={hand?.Attributes.GetInt("durability", 100) ?? 100}"
    );
  }
}

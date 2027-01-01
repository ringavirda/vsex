using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A sneaking click with a stage's tool takes the last stage of a refit back.</summary>
[Collection("WorldState")]
public class RefitTakeBackTests {
  private const string Hood = "takeback:hood";
  private const string Cap = "takeback:cap";
  private const string Arm = "takeback:arm";
  private const string Port = "\"portFace\": \"e\", \"portNetwork\": \"steam\"";

  private const string Layout = """
    {
      "schema": 1,
      "stages": [
        { "name": "placed", "elements": ["Root/Bed", "Root/Lid"] },
        { "name": "takeback:hood/sheets", "elements": ["Root/Hood"], "removes": ["Root/Lid"] },
        { "name": "takeback:hood/collar", "elements": ["Root/Collar"] },
        { "name": "takeback:cap/lid", "elements": ["Root/Cap"] },
        { "name": "takeback:arm/arm", "elements": ["Root/Arm"] }
      ],
      "cells": [
        { "at": [0, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 8, 16] }] },
        { "at": [1, 0, 0], "collision": [
          { "box": [0, 0, 0, 16, 4, 16], "until": "takeback:hood/sheets" },
          { "box": [0, 0, 0, 16, 8, 16], "stage": "takeback:hood/sheets" }] },
        { "at": [0, 0, 1], "collision": [{ "box": [0, 0, 0, 16, 8, 16], "stage": "takeback:hood/sheets" }] }
      ]
    }
    """;

  private static readonly BlockPos At = new(10, 1, 10, 0);
  private static readonly BlockPos Side = At.AddCopy(1, 0, 0);
  private static readonly BlockPos Added = At.AddCopy(0, 0, 1);

  static RefitTakeBackTests() {
    System.Func<AssetLocation, string?>? repository = LayoutTexts.Fallback;
    LayoutTexts.Fallback = at =>
      at.ToString() == "takeback:layouts/hearth.json"
        ? Layout
        : repository?.Invoke(at);
  }

  private sealed class Machine : BlockEntity, IRefitHost {
    public string? Held;

    public string? RefitHeldBy(ExRefit refit, ExConstructionStage stage) =>
      Held;
  }

  private sealed class HostBlock : BlockFilledMegastructure, IClickPipelineHost {
    public int Asked;

    public HostBlock() =>
      Clicks = new ClickPipeline().Rule(
        "count",
        _ => {
          Asked++;
          return ClickAnswer.Pass;
        }
      );

    public ClickPipeline Clicks { get; }
  }

  private sealed class Site {
    public readonly TestWorld World = new();
    public readonly TestPlayer Player;
    public readonly HostBlock Block = new();
    public readonly Machine Entity = new();
    public readonly ExRightClickConstructable Rcc;

    public Site() {
      foreach (string code in new[] { "plate", "clay", "junk" })
        World.RegisterItem($"test:{code}");
      foreach (string code in new[] { "wrench", "file", "chisel", "hammer" })
        World.RegisterItem($"test:{code}").Durability = 100;
      World.World.GetItem(new AssetLocation("test:chisel")).Tool =
        EnumTool.Chisel;
      Item hammer = World.World.GetItem(new AssetLocation("test:hammer"));
      hammer.Tool = EnumTool.Hammer;
      hammer.StorageFlags |= EnumItemStorageFlags.Offhand;
      foreach (string metal in new[] { "iron", "brass" })
        World.RegisterItem($"test:trim-{metal}").Variant = new(
          new Dictionary<string, string> { ["metal"] = metal }
        );
      LayoutTexts.ResetForWorld();
      World.Register(World.Filler);
      World.RegisterBlockEntityFactory(
        "test.Filler",
        () => new BlockEntityStructureFiller()
      );
      World.Filler.EntityClass = "test.Filler";
      Player = World.Player();
      Player.GameMode = EnumGameMode.Survival;
      var properties = new JsonObject(
        new ConstructionStages()
          .Stage("placed", _ => { })
          .Refit(
            Hood,
            "smoke",
            "test:diagram-hood",
            r =>
              r.ComesOff()
                .ClosesPortAt(1, 0, 0)
                .Stage(
                  "sheets",
                  s =>
                    s.Require("test:plate", 3)
                      .Require("test:clay", 2, spent: true)
                      .Tool("test:wrench")
                )
                .Stage(
                  "collar",
                  s =>
                    s.Require("test:trim-*", 1, storeWildCard: "metal")
                      .Tool("test:chisel")
                )
          )
          .Refit(
            Cap,
            "cap",
            "test:diagram-cap",
            r =>
              r.Needs(Hood)
                .ComesOff()
                .Stage("lid", s => s.Require("test:plate", 1))
          )
          .Refit(
            Arm,
            "rabble",
            "test:diagram-arm",
            r => r.Stage("arm", s => s.Tool("test:file"))
          )
          .Build()
      );
      TestBlocks.Configure(Block, "takeback:hearth", 743);
      Block.Attributes = new JsonObject(
        new JObject {
          ["layout"] = "takeback:hearth",
          ["fillerOffsets"] = JArray.Parse(
            $$"""[{ "x": 1, "y": 0, "z": 0, {{Port}} }, { "x": 0, "y": 0, "z": 1, {{Port}} }]"""
          ),
        }
      );
      Block.BlockEntityBehaviors =
      [
        new BlockEntityBehaviorType
        {
          Name = nameof(ExRightClickConstructable),
          properties = properties,
        },
      ];
      Block.CollectibleBehaviors = Block.BlockBehaviors = [
        new BlockBehaviorBlockEntityInteract(Block),
      ];
      World.Place(At, Block, Entity);
      World.Initialize(Entity);
      Block.EntityClass = "test.Machine";
      Rcc = new ExRightClickConstructable(Entity);
      Entity.Behaviors.Add(Rcc);
      Rcc.Initialize(World.Api, properties);
      StructureFillers.PlaceFillers(
        World.World,
        At,
        Block.ReservedCellsAt(World.World, At)
      );
    }

    public ItemStack Of(string code, int count = 1) =>
      new(World.World.GetItem(new AssetLocation($"test:{code}")), count);

    public bool Click(string? held, bool sneak) {
      Player.Hold(held == null ? null : Of(held));
      Player.HoldOffHand(held == "chisel" ? Of("hammer") : null);
      return Press(sneak);
    }

    public bool Press(bool sneak) {
      Player.Entity.Controls.ShiftKey = sneak;
      bool handled = Block.Clicks.Run(
        World.World,
        Player.Player,
        new BlockSelection { Position = At.Copy(), Face = BlockFacing.UP },
        null
      );
      Player.Entity.Controls.ShiftKey = false;
      return handled;
    }

    /// <summary>Marks the hood and pays <paramref name="stages"/> of it, its bill put in the pack first.</summary>
    public void Pay(int stages) {
      Player.Hotbar[1].Itemstack = Of("plate", 3);
      Player.Hotbar[2].Itemstack = Of("clay", 2);
      Player.Hotbar[3].Itemstack = Of("trim-brass");
      Assert.Null(Rcc.MarkRefit(Hood).Code);
      for (int i = 0; i < stages; i++)
        Assert.True(Click(i == 0 ? "wrench" : "chisel", false));
      Assert.Equal(stages, Rcc.RefitStagesBuilt(Hood));
    }

    /// <summary>The hotbar past the held slot, summed by item.</summary>
    public string Pack =>
      Sum(Player.Hotbar.Skip(1).Take(9).Select(s => s.Itemstack));

    public string Dropped => Sum(World.Drops);

    private static string Sum(IEnumerable<ItemStack?> stacks) =>
      string.Join(
        ", ",
        stacks
          .OfType<ItemStack>()
          .GroupBy(s => s.Collectible.Code.Path)
          .Select(g => $"{g.Sum(s => s.StackSize)} {g.Key}")
          .Order()
      );

    public BlockEntityStructureFiller? Cell(BlockPos at) =>
      World.Accessor.GetBlockEntity(at) as BlockEntityStructureFiller;

    /// <summary>The saved tree, the drawn elements, the cells, a port and the boxes of a cell.</summary>
    public string Stands() {
      var tree = new TreeAttribute();
      Rcc.ToTreeAttributes(tree);
      return string.Join(
        " | ",
        tree.ToJsonToken(),
        string.Join(",", (Rcc.shape.SelectiveElements ?? []).Order()),
        World.Accessor.GetBlock(Added).Id,
        Cell(Side)?.PortFace,
        string.Join(
          ",",
          (
            ControlBoxes.Collision(World.Filler, World.Accessor, Side) ?? []
          ).Select(b => b.Y2)
        )
      );
    }

    public string?[] Lines =>
      [
        .. Player
          .ServerPlayer!.ReceivedCalls()
          .Where(c =>
            c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
          )
          .Select(c => c.GetArguments()[0] as string),
      ];

    public string? Help() {
      var handling = EnumHandling.PassThrough;
      return Rcc.GetPlacedBlockInteractionHelp(
          World.World,
          new BlockSelection { Position = At },
          Player.Player,
          ref handling
        )
        ?.FirstOrDefault()
        ?.ActionLangCode;
    }
  }

  private static Dictionary<string, (float Low, float High)> PaidBy(
    Site site,
    string refit,
    int built,
    StructureBreaks.Payment payment
  ) {
    var expected = new Dictionary<string, (float Low, float High)>();
    StructureBreaks.PayRefit(
      site.World,
      At,
      site.Block,
      site.Rcc,
      site.Rcc.Refits.First(r => r.Name == refit),
      built,
      payment,
      expected
    );
    return expected;
  }

  // Fails when PayRefit skips the need, stops short of the stage asked, or leaves a refit's bill out of the refund.
  [Theory]
  [InlineData(StructureBreaks.Payment.Survival)]
  [InlineData(StructureBreaks.Payment.Creative)]
  [InlineData(StructureBreaks.Payment.CreativeWithCtrl)]
  public void The_harness_pays_a_refit_after_the_one_it_needs(
    StructureBreaks.Payment payment
  ) {
    var site = new Site();
    Dictionary<string, (float Low, float High)> expected = PaidBy(
      site,
      Cap,
      1,
      payment
    );
    Assert.Equal(ExRefitState.Complete, site.Rcc.RefitStateOf(Hood));
    Assert.Equal(ExRefitState.Complete, site.Rcc.RefitStateOf(Cap));
    Assert.Equal(
      ["test:clay 2", "test:plate 4", "test:trim-iron 1"],
      expected.Select(e => $"{e.Key} {e.Value.High}").Order()
    );

    site.World.Drops.Clear();
    site.World.Accessor.BreakBlock(At, site.Player.Player);
    Assert.Equal("1 trim-iron, 2 clay, 4 plate", site.Dropped);
  }

  // Fails when stage 0 pays the first stage, or a mark the machine refuses is passed over.
  [Fact]
  public void The_harness_marks_a_refit_at_stage_0_and_throws_when_it_is_refused() {
    var site = new Site();
    Assert.Empty(PaidBy(site, Arm, 0, StructureBreaks.Payment.Survival));
    Assert.Equal(ExRefitState.Marked, site.Rcc.RefitStateOf(Arm));

    Assert.Contains(
      $"refit {Hood} could not be marked: ",
      Assert
        .Throws<System.InvalidOperationException>(() =>
          PaidBy(site, Hood, 1, StructureBreaks.Payment.Survival)
        )
        .Message
    );
  }

  private const string TakeHelp = "exlib:blockhelp-refit-takeback";

  // Fails when the stored key stays, the cells are not laid back, the clay is given or the mark stays.
  [Fact]
  public void All_stages_taken_back_leave_the_machine_as_it_was() {
    var site = new Site();
    string before = site.Stands();
    Assert.Contains("Root/Lid", before);
    site.Pay(2);
    Assert.Equal("", site.Pack);
    Assert.Equal(ExRefitState.Complete, site.Rcc.RefitStateOf(Hood));
    Assert.NotEqual(before, site.Stands());

    Assert.True(site.Click("chisel", true));
    Assert.Equal("1 trim-brass", site.Pack);
    Assert.Equal(1, site.Rcc.RefitStagesBuilt(Hood));
    Assert.DoesNotContain("brass", site.Stands());
    Assert.True(ControlPress.Holds(site.Player.Player, At));
    Assert.NotNull(site.Cell(Added));

    Assert.True(site.Click("wrench", true));
    Assert.Equal("1 trim-brass, 3 plate", site.Pack);
    Assert.Equal(ExRefitState.None, site.Rcc.RefitStateOf(Hood));
    Assert.Equal(before, site.Stands());
    Assert.Empty(site.World.Drops);

    Assert.False(site.Click("wrench", true));
    Assert.Equal("1 trim-brass, 3 plate", site.Pack);
  }

  // Fails when the stage gives back the metal of its first payment.
  [Fact]
  public void Stage_taken_back_is_paid_again_in_another_metal() {
    var site = new Site();
    site.Pay(2);
    site.Click("chisel", true);
    site.Player.Hotbar[1].Itemstack = null;
    site.Player.Hotbar[3].Itemstack = site.Of("trim-iron");
    site.Click("chisel", false);
    site.Click("chisel", true);
    Assert.Equal("1 trim-iron", site.Pack);
  }

  // Fails when the last stage's tool, its off hand or the host is not asked, or the click pays instead.
  [Theory]
  [InlineData("wrench", true, null)]
  [InlineData("chisel", false, null)]
  [InlineData("chisel", true, "Put the fire out")]
  public void Wrong_hands_or_a_lit_host_take_nothing_back(
    string held,
    bool hammer,
    string? lit
  ) {
    var site = new Site();
    site.Pay(2);
    site.Entity.Held = lit;
    string before = site.Stands();
    site.Player.Hold(site.Of(held));
    site.Player.HoldOffHand(hammer ? site.Of("hammer") : null);

    Assert.NotEqual(TakeHelp, site.Help());
    Assert.True(site.Press(true));

    Assert.Equal(before, site.Stands());
    Assert.Equal("", site.Pack);
    Assert.Equal(1, site.Block.Asked);
  }

  // Fails when a begun refit's stage is paid by a sneaking click with the next tool.
  [Fact]
  public void Sneaking_with_the_next_stages_tool_neither_pays_nor_takes() {
    var site = new Site();
    site.Pay(1);
    Assert.True(site.Click("chisel", true));
    Assert.Equal(1, site.Rcc.RefitStagesBuilt(Hood));
    Assert.Equal("1 trim-brass", site.Pack);
  }

  // Fails when ComesOff is not asked, or a refit another one needs comes off under it.
  [Fact]
  public void Refit_that_stays_or_is_needed_is_refused_with_its_line() {
    var site = new Site();
    site.Rcc.MarkRefit(Arm);
    site.Click("file", false);
    Assert.Equal(ExRefitState.Complete, site.Rcc.RefitStateOf(Arm));
    Assert.Null(site.Help());
    Assert.True(site.Click("file", true));
    Assert.Equal(ExRefitState.Complete, site.Rcc.RefitStateOf(Arm));
    Assert.Equal(["exlib-refit-stays"], site.Lines);

    site.Pay(2);
    site.Rcc.MarkRefit(Cap);
    site.Click("plate", false);
    Assert.Equal(ExRefitState.Complete, site.Rcc.RefitStateOf(Cap));
    Assert.True(site.Click("chisel", true));
    Assert.Equal(ExRefitState.Complete, site.Rcc.RefitStateOf(Hood));
    Assert.Equal(["exlib-refit-stays", "exlib-refit-slot"], site.Lines);

    Assert.True(site.Click(null, true));
    Assert.Equal(ExRefitState.None, site.Rcc.RefitStateOf(Cap));
    Assert.True(site.Click("chisel", true));
    Assert.Equal(ExRefitState.Begun, site.Rcc.RefitStateOf(Hood));
  }

  // Fails when only the machine's own cell is asked, or no claim is.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  public void Strangers_claim_refuses_the_taking_back(int z) {
    var site = new Site();
    site.Pay(1);
    string before = site.Stands();
    site.World.World.Claims.TestAccess(
        site.Player.Player,
        At.AddCopy(0, 0, z),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(EnumWorldAccessResponse.LandClaimed);

    Assert.True(site.Click("wrench", true));

    Assert.Equal(before, site.Stands());
    Assert.Equal("1 trim-brass", site.Pack);
    Assert.Equal(["exlib-refit-claimed"], site.Lines);
    Assert.NotEqual(TakeHelp, site.Help());
  }

  // Fails when parts that do not fit are lost, or a creative player is given them.
  [Theory]
  [InlineData(EnumGameMode.Survival, "3 plate")]
  [InlineData(EnumGameMode.Creative, "")]
  public void Full_pack_drops_at_the_machine_and_creative_gets_nothing(
    EnumGameMode mode,
    string dropped
  ) {
    var site = new Site();
    site.Pay(1);
    site.Player.GameMode = mode;
    for (int i = 0; i < site.Player.Hotbar.Count; i++)
      site.Player.Hotbar[i].Itemstack = site.Of("junk", 64);
    site.World.Drops.Clear();

    Assert.True(site.Click("wrench", true));

    Assert.Equal(ExRefitState.None, site.Rcc.RefitStateOf(Hood));
    Assert.Equal(dropped, site.Dropped);
  }

  // Fails when a stage taken back is still among the drops of the machine.
  [Fact]
  public void Break_after_a_stage_came_back_gives_each_part_once() {
    var site = new Site();
    site.Pay(2);
    site.Click("chisel", true);
    site.World.Drops.Clear();

    site.World.Accessor.BreakBlock(At, site.Player.Player);

    Assert.Equal("1 trim-brass", site.Pack);
    Assert.Equal("2 clay, 3 plate", site.Dropped);
  }

  // Fails when the help is shown for another tool, before a stage is paid, or not for the stage's own.
  [Fact]
  public void Help_is_shown_with_the_tool_of_the_last_stage() {
    var site = new Site();
    site.Pay(0);
    site.Player.Hold(site.Of("wrench"));
    Assert.NotEqual(TakeHelp, site.Help());
    site.Click("wrench", false);
    Assert.Equal(TakeHelp, site.Help());
    site.Player.Hold(site.Of("chisel"));
    Assert.NotEqual(TakeHelp, site.Help());
  }
}

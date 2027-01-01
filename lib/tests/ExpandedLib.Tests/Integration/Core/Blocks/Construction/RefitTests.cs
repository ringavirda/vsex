using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Migrations;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A finished machine takes a refit: marked, paid stage by stage, drawn, dropped and saved apart from the base build.</summary>
public class RefitTests {
  private const string Hood = "test:hood";
  private const string Puddler = "test:puddler";
  private const string Flue = "test:flue";
  private const string Rake = "test:rake";
  private const string Trim = "test:trim";

  private sealed class Machine : BlockEntity, IRefitHost {
    public string? Held;
    public bool Broken;
    public int Water = 7;

    public bool RefitNeedsMending => Broken;

    public string? RefitHeldBy(ExRefit refit, ExConstructionStage stage) =>
      Held;

    public override void ToTreeAttributes(ITreeAttribute tree) {
      base.ToTreeAttributes(tree);
      tree.SetInt("water", Water);
    }
  }

  private static ConstructionStages Declared() =>
    new ConstructionStages()
      .GatesProduction(false)
      .Stage("placed", s => s.AddElements("Bed"))
      .Stage(
        "frame",
        s => s.AddElements("Frame", "Lid").Require("test:beam", 2)
      )
      .Refit(
        Hood,
        "smoke",
        "test:diagram-hood",
        r =>
          r.ComesOff()
            .Stage(
              "sheets",
              s =>
                s.AddElements("Hood")
                  .RemoveElements("Lid")
                  .Require("test:plate", 3)
                  .Tool("test:wrench")
            )
            .Stage(
              "collar",
              s => s.AddElements("Collar").Require("test:plate", 1)
            )
      )
      .Refit(
        Flue,
        "smoke",
        "test:diagram-flue",
        r => r.Stage(s => s.AddElements("Flue").Require("test:beam", 1))
      )
      .Refit(
        Puddler,
        "rabble",
        "test:diagram-puddler",
        r => r.Stage(s => s.AddElements("Arm").Require("test:beam", 1))
      )
      .Refit(
        Rake,
        "rake",
        "test:diagram-rake",
        r =>
          r.Needs(Puddler)
            .Stage(s => s.RemoveElements("Arm").Require("test:beam", 1))
      )
      .Refit(
        Trim,
        "trim",
        "test:diagram-trim",
        r =>
          r.Stage(s => s.Require("test:trim-*", 2, storeWildCard: "metal"))
            .Stage(s => s.Require("test:cap-{metal}", 1))
      );

  private sealed class Site {
    public readonly TestWorld World = new();
    public readonly TestPlayer Player;
    public readonly Machine Entity = new();
    public readonly ExRightClickConstructable Rcc;

    public Site(
      bool finished = true,
      TreeAttribute? saved = null,
      JArray? lost = null
    ) {
      World.RegisterItem("test:beam");
      World.RegisterItem("test:plate");
      World.RegisterItem("test:wrench");
      foreach (string metal in new[] { "iron", "brass" }) {
        World.RegisterItem($"test:trim-{metal}").Variant = new(
          new Dictionary<string, string> { ["metal"] = metal }
        );
        World.RegisterItem($"test:cap-{metal}");
      }
      Player = World.Player();
      Player.GameMode = EnumGameMode.Survival;
      World.Place(
        new BlockPos(10, 1, 10, 0),
        TestBlocks.Configure(new Block(), "test:refithost", 740),
        Entity
      );
      World.Initialize(Entity);
      Rcc = new ExRightClickConstructable(Entity);
      Entity.Behaviors.Add(Rcc);
      if (saved != null)
        Rcc.FromTreeAttributes(saved, World.World);
      JObject properties = Declared().Build();
      if (lost != null)
        properties["brokenDropsLost"] = lost;
      Rcc.Initialize(World.Api, new JsonObject(properties));
      if (finished && saved == null)
        Click(("test:beam", 2));
    }

    public bool Click(params (string Code, int Count)[] hotbar) {
      for (int i = 0; i < Player.Hotbar.Count; i++)
        Player.Hotbar[i].Itemstack =
          i < hotbar.Length
            ? new ItemStack(
              World.World.GetItem(new AssetLocation(hotbar[i].Code)),
              hotbar[i].Count
            )
            : null;
      var handling = EnumHandling.PassThrough;
      Rcc.OnBlockInteractStart(
        World.World,
        Player.Player,
        new BlockSelection { Position = Entity.Pos },
        ref handling
      );
      return Player.Hotbar[0].Empty
        || Player.Hotbar[1].Itemstack?.StackSize
          != hotbar.ElementAtOrDefault(1).Count;
    }

    public void Build(string refit) {
      Assert.Null(Rcc.MarkRefit(refit).Code);
      for (int i = 0; i < 2 && Rcc.OpenRefit != null; i++)
        if (refit == Hood && i == 0)
          Click(("test:wrench", 1), ("test:plate", 3));
        else
          Click((refit == Hood ? "test:plate" : "test:beam", 1));
      Assert.Equal(ExRefitState.Complete, Rcc.RefitStateOf(refit));
    }

    public string[] Drawn =>
      [.. Rcc.shape.SelectiveElements.Select(e => e[..^2]).Order()];

    public string[] Dropped =>
      [
        .. Rcc.GetConstructionDrops(1f, new Random(1))
          .Select(s => $"{s.StackSize} {s.Collectible.Code.Path}"),
      ];

    public string Saved() {
      var tree = new TreeAttribute();
      Entity.ToTreeAttributes(tree);
      return tree.ToJsonToken();
    }
  }

  #region Work

  [Fact]
  public void Machine_works_while_marked_stands_from_stage_1_and_works_after_the_last() {
    var site = new Site();
    Assert.Null(site.Rcc.MarkRefit(Hood).Code);
    Assert.True(site.Rcc.IsReadyToProduce);

    site.Click(("test:wrench", 1), ("test:plate", 3));
    Assert.Equal(ExRefitState.Begun, site.Rcc.RefitStateOf(Hood));
    Assert.False(site.Rcc.IsReadyToProduce);
    Assert.True(site.Rcc.StopsProductionWhenNotReady);

    site.Click(("test:plate", 1));
    Assert.Equal(ExRefitState.Complete, site.Rcc.RefitStateOf(Hood));
    Assert.True(site.Rcc.IsReadyToProduce);
  }

  [Fact]
  public void Refit_leaves_the_base_build_and_the_machines_own_state() {
    var site = new Site();
    JObject before = JObject.Parse(site.Saved());
    site.Build(Hood);
    JObject after = JObject.Parse(site.Saved());

    Assert.True(after.Remove("refits"));
    Assert.Equal(before.ToString(), after.ToString());
    Assert.Equal(
      (true, 1, 1),
      (site.Rcc.IsComplete, site.Rcc.StageCount, site.Rcc.CurrentCompletedStage)
    );
  }

  [Fact]
  public void Machine_that_holds_the_work_is_paid_nothing() {
    var site = new Site();
    site.Rcc.MarkRefit(Hood);
    site.Entity.Held = "Stop the engine first";
    Assert.False(site.Click(("test:wrench", 1), ("test:plate", 3)));
    Assert.Equal(ExRefitState.Marked, site.Rcc.RefitStateOf(Hood));

    site.Entity.Held = null;
    Assert.True(site.Click(("test:wrench", 1), ("test:plate", 3)));
  }

  // Fails when the mark or the payment stops asking RefitNeedsMending.
  [Fact]
  public void Machine_broken_down_is_neither_marked_nor_paid() {
    var site = new Site();
    site.Entity.Broken = true;
    Assert.Equal("exlib-refit-broken", site.Rcc.MarkRefit(Hood).Code);
    Assert.Equal(ExRefitState.None, site.Rcc.RefitStateOf(Hood));

    site.Entity.Broken = false;
    site.Rcc.MarkRefit(Hood);
    site.Entity.Broken = true;
    Assert.False(site.Click(("test:wrench", 1), ("test:plate", 3)));
    Assert.Equal(ExRefitState.Marked, site.Rcc.RefitStateOf(Hood));
  }

  // Fails when a stage's items are listed apart, or a variant not chosen yet is named by its placeholder.
  [Fact]
  public void Held_diagram_lists_the_whole_bill_until_a_stage_is_paid() {
    var site = new Site();
    string Info(string? held) {
      site.Player.Hotbar[0].Itemstack =
        held == null
          ? null
          : new ItemStack(site.World.World.GetItem(new AssetLocation(held)));
      var text = new System.Text.StringBuilder();
      site.Rcc.GetBlockInfo(site.Player.Player, text);
      return text.ToString();
    }
    foreach (string diagram in new[] { "hood", "trim", "other" })
      site.World.RegisterItem($"test:diagram-{diagram}");

    Assert.Equal("", Info(null));
    Assert.Equal("", Info("test:diagram-other"));
    Assert.Equal(2, Info("test:diagram-hood").Trim().Split('\n').Length);
    string trim = Info("test:diagram-trim");
    Assert.Equal(3, trim.Trim().Split('\n').Length);
    Assert.DoesNotContain("{metal}", trim);

    site.Build(Hood);
    Assert.Equal("", Info("test:diagram-hood"));
  }

  // Fails when a missing off-hand tool leaves the click to the refit, or a begun refit stands back.
  [Fact]
  public void Refit_stands_back_only_marked_and_short_of_a_material_or_the_off_hand_tool() {
    var site = new Site();
    ItemStack Of(string code, int count = 1) =>
      new(site.World.World.GetItem(new AssetLocation(code)), count);
    site.Rcc.MarkRefit(Hood);
    site.Player.Hotbar[0].Itemstack = Of("test:wrench");
    site.Player.Hotbar[1].Itemstack = Of("test:plate", 2);
    Assert.True(site.Rcc.RefitStandsBack(site.Player.Player));
    site.Player.Hotbar[1].Itemstack = Of("test:plate", 3);
    Assert.False(site.Rcc.RefitStandsBack(site.Player.Player));

    site.Rcc.OpenRefit!.Stages[0].OffHandTool = "test:beam";
    site.Player.HoldOffHand(null);
    Assert.True(site.Rcc.RefitStandsBack(site.Player.Player));
    site.World.World.GetItem(new AssetLocation("test:beam")).StorageFlags |=
      EnumItemStorageFlags.Offhand;
    site.Player.HoldOffHand(Of("test:beam"));
    Assert.False(site.Rcc.RefitStandsBack(site.Player.Player));

    site.Rcc.OpenRefit!.Stages[0].OffHandTool = null;
    site.Click(("test:wrench", 1), ("test:plate", 3));
    Assert.Equal(ExRefitState.Begun, site.Rcc.RefitStateOf(Hood));
    Assert.False(site.Rcc.RefitStandsBack(site.Player.Player));
  }

  [Fact]
  public void Click_without_the_stages_tool_stays_the_machines() {
    var site = new Site();
    site.Rcc.MarkRefit(Hood);
    site.Player.Hotbar[0].Itemstack = null;
    Assert.False(site.Rcc.RefitTakesClick(site.Player.Player));

    site.Player.Hotbar[0].Itemstack = new ItemStack(
      site.World.World.GetItem(new AssetLocation("test:wrench"))
    );
    Assert.True(site.Rcc.RefitTakesClick(site.Player.Player));
  }

  #endregion

  #region Slots

  [Fact]
  public void Mark_is_refused_unfinished_beside_an_open_refit_in_a_held_slot_and_before_its_need() {
    Assert.Equal(
      "exlib-refit-unfinished",
      new Site(finished: false).Rcc.RefitRefusal(Hood).Code
    );
    var site = new Site();
    Assert.Equal("exlib-refit-need", site.Rcc.MarkRefit(Rake).Code);

    site.Rcc.MarkRefit(Hood);
    Assert.Equal("exlib-refit-open", site.Rcc.MarkRefit(Puddler).Code);
    Assert.True(site.Rcc.UnmarkRefit(Hood));

    site.Build(Hood);
    Assert.False(site.Rcc.UnmarkRefit(Hood));
    Assert.Equal("exlib-refit-has", site.Rcc.MarkRefit(Hood).Code);
    Assert.Equal("exlib-refit-slot", site.Rcc.MarkRefit(Flue).Code);
    site.Build(Puddler);
    Assert.Equal("exlib-refit-has", site.Rcc.MarkRefit(Puddler).Code);
    Assert.Null(site.Rcc.MarkRefit(Rake).Code);
  }

  [Fact]
  public void Two_refits_in_two_slots_draw_and_drop_both_in_either_order() {
    foreach (
      string[] order in new[]
      {
        new[] { Hood, Puddler },
        new[] { Puddler, Hood },
      }
    ) {
      var site = new Site();
      foreach (string refit in order)
        site.Build(refit);
      Assert.Equal(["Arm", "Bed", "Collar", "Frame", "Hood"], site.Drawn);
      Assert.Equal(["2 beam", "3 plate", "1 plate", "1 beam"], site.Dropped);
    }
  }

  [Fact]
  public void Refits_in_two_slots_that_share_an_element_fail_unless_one_needs_the_other() {
    ExRefit Of(
      string name,
      string slot,
      string? need,
      string element = "Pipe"
    ) =>
      new() {
        Name = name,
        Slot = slot,
        Need = need,
        Diagram = "test:diagram",
        Stages =
        [
          new ExConstructionStage
          {
            AddElements = [element],
            Tool = "test:wrench",
          },
        ],
      };
    var fault = Assert.Throws<InvalidOperationException>(() =>
      ExRefit.Check([Of("test:a", "one", null), Of("test:b", "two", null)], "x")
    );
    Assert.Contains("'Pipe'", fault.Message);
    foreach (
      (string one, string two) in new[]
      {
        ("Pipe", "Pipe/Bend"),
        ("Pipe/Bend", "Pipe"),
      }
    )
      Assert.Throws<InvalidOperationException>(() =>
        ExRefit.Check(
          [Of("test:a", "one", null, one), Of("test:b", "two", null, two)],
          "x"
        )
      );
    ExRefit.Check(
      [Of("test:a", "one", null), Of("test:b", "two", null, "Pipework")],
      "x"
    );
    ExRefit.Check(
      [Of("test:a", "one", null), Of("test:b", "two", "test:a")],
      "x"
    );
    ExRefit.Check([Of("test:a", "one", null), Of("test:b", "one", null)], "x");
  }

  [Fact]
  public void Refit_with_a_missing_field_a_late_need_or_a_stage_it_cannot_have_fails() {
    ExRefit Of(System.Action<ExRefit> change) {
      var refit = new ExRefit {
        Name = "test:a",
        Slot = "one",
        Diagram = "test:diagram",
        Stages = [new ExConstructionStage { Tool = "test:wrench" }],
      };
      change(refit);
      return refit;
    }
    ExRefit.Check([Of(_ => { })], "x");
    foreach (
      ExRefit[] refits in new ExRefit[][]
      {
        [Of(r => r.Slot = "")],
        [Of(r => r.Stages = [])],
        [Of(r => r.Stages[0].Tool = null)],
        [Of(_ => { }), Of(_ => { })],
        [Of(r => r.Need = "test:b"), Of(r => r.Name = "test:b")],
        [Of(r => r.Stages[0].OpensPorts = true)],
        [Of(r => r.Stages[0].Optional = true)],
        [Of(r => r.Stages[0].ReturnStacks = [new()])],
      }
    )
      Assert.Throws<InvalidOperationException>(() =>
        ExRefit.Check(refits, "x")
      );
  }

  // Fails when one more refit or stage than the key holds is let in, or the last of each is not told apart.
  [Fact]
  public void Five_refits_of_fifteen_stages_are_the_most() {
    ExRefit[] Of(int refits, int stages) =>
      [
        .. Enumerable
          .Range(0, refits)
          .Select(i => new ExRefit
          {
            Name = $"test:r{i}",
            Slot = $"s{i}",
            Diagram = "test:diagram",
            Stages =
            [
              .. Enumerable
                .Range(0, stages)
                .Select(_ => new ExConstructionStage { Tool = "test:wrench" }),
            ],
          }),
      ];
    ExRefit.Check(Of(5, 15), "x");
    Assert.Throws<InvalidOperationException>(() =>
      ExRefit.Check(Of(6, 1), "x")
    );
    Assert.Throws<InvalidOperationException>(() =>
      ExRefit.Check(Of(1, 16), "x")
    );

    int key = StagePoint.With(3, 4, 15);
    Assert.True(StagePoint.Reached(StagePoint.Of(4, 15), key));
    Assert.False(StagePoint.Reached(StagePoint.Of(3, 1), key));
    Assert.False(StagePoint.Reached(4, key));
    Assert.False(
      StagePoint.Reached(StagePoint.Of(4, 15), StagePoint.With(key, 4, 14))
    );
  }

  // Fails when the refits are bound unchecked.
  [Fact]
  public void Machine_whose_refits_break_a_rule_fails_when_it_initialises() {
    var site = new Site();
    JObject declared = Declared().Build();
    ((JObject)declared["refits"]![0]!).Remove("slot");
    Assert.Throws<InvalidOperationException>(() =>
      site.Rcc.Initialize(site.World.Api, new JsonObject(declared))
    );
  }

  #endregion

  #region Drops

  // Fails when a begun refit's paid stage is left out, or a wreck spares a refit's parts.
  [Fact]
  public void Begun_refit_drops_what_was_paid_and_a_wreck_loses_it_by_the_ratio() {
    var site = new Site(lost: []);
    site.Rcc.MarkRefit(Hood);
    Assert.Equal(["2 beam"], site.Dropped);
    site.Click(("test:wrench", 1), ("test:plate", 3));

    Assert.Equal(["2 beam", "3 plate"], site.Dropped);
    Assert.Equal(
      5,
      site.Rcc.GetConstructionDrops(0f, new Random(1)).Sum(s => s.StackSize)
    );
    Assert.Equal(2, site.Rcc.GetWreckDrops(1f, new Random(1)).Length);
    Assert.All(
      site.Rcc.GetWreckDrops(0f, new Random(1)),
      s => Assert.Equal(0, s.StackSize)
    );
  }

  [Theory]
  [InlineData(EnumGameMode.Survival, 2)]
  [InlineData(EnumGameMode.Creative, 0)]
  public void Break_scatters_a_begun_refits_parts_but_for_a_creative_player(
    EnumGameMode mode,
    int stacks
  ) {
    var site = new Site(lost: []);
    site.Rcc.MarkRefit(Hood);
    site.Click(("test:wrench", 1), ("test:plate", 3));
    site.World.Drops.Clear();
    site.Player.GameMode = mode;
    site.Rcc.OnBlockBroken(site.Player.Player);
    Assert.Equal(stacks, site.World.Drops.Count);
  }

  #endregion

  #region Save

  // Fails when the refit's stored material is lost over a save, or a stage takes two materials.
  [Fact]
  public void Stored_material_of_a_refit_holds_over_save_and_load() {
    var first = new Site();
    first.Rcc.MarkRefit(Trim);
    first.Click(("test:trim-iron", 1), ("test:trim-brass", 1));
    Assert.Equal(ExRefitState.Marked, first.Rcc.RefitStateOf(Trim));
    first.Click(("test:trim-iron", 2));
    var tree = new TreeAttribute();
    first.Entity.ToTreeAttributes(tree);

    var loaded = new Site(
      saved: (TreeAttribute)TreeAttribute.CreateFromBytes(tree.ToBytes())
    );
    Assert.Equal(1, loaded.Rcc.RefitStagesBuilt(Trim));
    loaded.Click(("test:cap-brass", 1));
    Assert.Equal(1, loaded.Rcc.RefitStagesBuilt(Trim));
    loaded.Click(("test:cap-iron", 1));
    Assert.Equal(ExRefitState.Complete, loaded.Rcc.RefitStateOf(Trim));
    Assert.Equal(["2 beam", "2 trim-iron", "1 cap-iron"], loaded.Dropped);
  }

  [Fact]
  public void Remap_reaches_a_refits_stored_material() {
    var site = new Site();
    site.Rcc.MarkRefit(Trim);
    site.Click(("test:trim-brass", 2));

    int changed = ((IStoredCodeHolder)site.Rcc).RelocateStored(
      code => code == "brass" ? "iron" : null,
      _ => null
    );

    Assert.Equal(1, changed);
    site.Click(("test:cap-iron", 1));
    Assert.Equal(ExRefitState.Complete, site.Rcc.RefitStateOf(Trim));
  }

  [Fact]
  public void Machine_without_a_refit_saves_no_refits_key() {
    var site = new Site();
    Assert.DoesNotContain("refits", site.Saved());
    site.Rcc.MarkRefit(Hood);
    Assert.Contains("refits", site.Saved());
    site.Rcc.UnmarkRefit(Hood);
    Assert.DoesNotContain("refits", site.Saved());
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Refit_begun_and_an_unknown_one_load_and_save_unchanged(
    bool unknown
  ) {
    var first = new Site();
    first.Rcc.MarkRefit(Hood);
    first.Click(("test:wrench", 1), ("test:plate", 3));
    var tree = new TreeAttribute();
    first.Entity.ToTreeAttributes(tree);
    if (unknown)
      tree.GetTreeAttribute("refits")
        .GetOrAddTreeAttribute("gone:mod")
        .SetInt("currentStage", 4);
    string saved = tree.ToJsonToken();

    var loaded = new Site(
      saved: (TreeAttribute)TreeAttribute.CreateFromBytes(tree.ToBytes())
    );
    Assert.Equal(1, loaded.Rcc.RefitStagesBuilt(Hood));
    Assert.Equal(["Bed", "Frame", "Hood"], loaded.Drawn);
    Assert.False(loaded.Rcc.IsReadyToProduce);
    Assert.True(
      JToken.DeepEquals(
        JObject.Parse(saved)["refits"],
        JObject.Parse(loaded.Saved())["refits"]
      )
    );
    if (unknown)
      loaded.World.Log.Expect(EnumLogType.Warning, "gone:mod");
  }

  [Fact]
  public void Refit_stage_past_a_shorter_list_reads_as_its_last() {
    var tree = new TreeAttribute();
    tree.SetInt("currentStage", 1);
    tree.GetOrAddTreeAttribute("refits")
      .GetOrAddTreeAttribute(Puddler)
      .SetInt("currentStage", 9);
    var site = new Site(saved: tree);
    Assert.Equal(ExRefitState.Complete, site.Rcc.RefitStateOf(Puddler));
    site.World.Log.Expect(EnumLogType.Warning, "past the last stage");
  }

  #endregion
}

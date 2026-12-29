using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every wearing member of the shipped iron ladder against the loaded game's own item data: No. 3 is
/// meteoric iron's value for a stat, No. 2 the midpoint, and neither is below iron's or above steel's.</summary>
[Collection(IiexWorldCollection.Name)]
public class GradeAnchorValuesTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private sealed record Stat(
    string Name,
    double Own,
    double? Twin,
    double? Steel,
    double Grade2,
    double Grade3
  );

  private List<Item> Wearing() {
    CollectibleBehaviorGrade.Attach(_world.Api);
    return
    [
      .. _world
        .Api.World.Items.Where(i =>
          GradeLadders.Shared.For(i)?.Code == "iron" && i.Durability > 1
        )
        .OrderBy(i => i.Code.ToString(), StringComparer.Ordinal),
    ];
  }

  private Item? Other(Item item, string metal) =>
    _world.World.GetItem(
      new AssetLocation(
        item.Code.Domain,
        string.Join(
          '-',
          item.Code.Path.Split('-').Select(p => p == "iron" ? metal : p)
        )
      )
    );

  private static ItemStack Stack(Item item, int grade) {
    var stack = new ItemStack(item);
    if (grade > 1)
      stack.Attributes.SetInt(Grades.Attribute, grade);
    return stack;
  }

  private Dictionary<string, double> Read(Item item, int grade) {
    ItemStack stack = Stack(item, grade);
    var stats = new Dictionary<string, double> {
      ["durability"] = item.GetMaxDurability(stack),
    };
    if (item.Class == "ItemWearable")
      return stats;
    stats["attack"] = item.GetAttackPower(stack);
    var behavior = item.GetCollectibleBehavior<CollectibleBehaviorGrade>(false);
    foreach (
      (EnumBlockMaterial material, float speed) in item.MiningSpeed ?? []
    ) {
      var handling = EnumHandling.PassThrough;
      stats[$"speed:{material}"] =
        speed
        * (
          grade == 1
            ? 1f
            : behavior!.GetMiningSpeed(
              stack,
              new BlockSelection { Position = new BlockPos(1, 1, 1) },
              new Block { BlockMaterial = material },
              null!,
              ref handling
            )
        );
    }
    return stats;
  }

  private List<Stat> Stats(Item item) {
    Dictionary<string, double> own = Read(item, 1);
    Item? twin = Other(item, "meteoriciron");
    Item? steel = Other(item, "steel");
    Dictionary<string, double>? twinStats = twin == null ? null : Read(twin, 1);
    Dictionary<string, double>? steelStats =
      steel == null ? null : Read(steel, 1);
    Dictionary<string, double> two = Read(item, 2);
    Dictionary<string, double> three = Read(item, 3);
    return
    [
      .. own.Select(o => new Stat(
        o.Key,
        o.Value,
        twinStats?.GetValueOrDefault(o.Key),
        steelStats?.GetValueOrDefault(o.Key),
        two[o.Key],
        three[o.Key]
      )),
    ];
  }

  private static bool Follows(Stat s) =>
    s.Twin is { } t && t >= s.Own && s.Own > 0;

  private static double Factor(GradeStep step, string stat) =>
    stat == "durability" ? step.Durability
    : stat == "attack" ? step.Attack
    : step.Speed;

  private Dictionary<string, List<Stat>> All() =>
    Wearing().ToDictionary(i => i.Code.ToString(), Stats);

  // Fails when a stat leaves its twin or flat value (mutant: the ladder file's No. 3 "toward" removed).
  [Fact]
  public void Every_stat_follows_its_twin_or_the_flat_factor() {
    var wrong = new List<string>();
    foreach ((string code, List<Stat> stats) in All()) {
      GradeLadder ladder = GradeLadders.Shared.For(
        _world.World.GetItem(new AssetLocation(code))
      )!;
      foreach (Stat s in stats) {
        double tolerance = s.Name == "durability" ? 0.51 : 0.001;
        (double two, double three) = Follows(s)
          ? ((s.Own + s.Twin!.Value) / 2, s.Twin.Value)
          : (
            s.Own * Factor(ladder.Step(2), s.Name),
            s.Own * Factor(ladder.Step(3), s.Name)
          );
        if (
          Math.Abs(s.Grade2 - two) > tolerance
          || Math.Abs(s.Grade3 - three) > tolerance
        )
          wrong.Add(
            $"{code} {s.Name}: {s.Grade2} / {s.Grade3}, want {two} / {three}"
          );
      }
    }

    Assert.Empty(wrong);
  }

  // Fails when a grade is below iron's or above steel's (mutants: No. 2 attack factor 0.9, No. 3 durability factor 3.0).
  [Fact]
  public void No_grade_is_below_iron_or_above_steel() {
    var wrong = new List<string>();
    foreach ((string code, List<Stat> stats) in All())
      foreach (Stat s in stats) {
        double cap =
          s.Steel is { } steel && steel > s.Own ? steel : double.MaxValue;
        if (
          s.Grade2 < s.Own - 0.001
          || s.Grade3 < s.Grade2 - 0.001
          || s.Grade3 > cap + 0.001
        )
          wrong.Add(
            $"{code} {s.Name}: {s.Own} / {s.Grade2} / {s.Grade3}, steel {s.Steel}"
          );
      }

    Assert.Empty(wrong);
  }

  // Fails when a member gains or loses its twin (mutant: the trowel entry removed from the list).
  [Fact]
  public void The_members_on_the_flat_factors_are_these() {
    var noTwin = new List<string>();
    var lowerTwin = new List<string>();
    foreach (Item item in Wearing()) {
      if (Other(item, "meteoriciron") == null)
        noTwin.Add(item.Code.ToString());
      else
        lowerTwin.AddRange(
          Stats(item)
            .Where(s => !Follows(s))
            .Select(s => $"{item.Code} {s.Name}")
        );
    }

    Assert.Equal(
      [
        "game:blade-blackguard-iron",
        "game:blade-forlorn-iron",
        "iiex:file-iron",
        "iiex:handdrill-iron",
        "iiex:machinecutter-iron",
        "iiex:machinedrill-iron",
        "iiex:scraper-iron",
        "iiex:trowel-iron",
      ],
      noTwin
    );
    Assert.Equal(["game:hoe-iron attack"], lowerTwin);
  }

  // Fails when a figure of the ruling moves: each row is one of the values it names.
  [Theory]
  [InlineData("game:blade-falx-iron", "attack", 5.125, 5.25)]
  [InlineData("game:spear-generic-iron", "attack", 4.25, 4.3)]
  [InlineData("game:pickaxe-iron", "durability", 1150, 1300)]
  [InlineData("game:pickaxe-iron", "speed:Stone", 7.75, 8.0)]
  [InlineData("game:hoe-iron", "durability", 550, 600)]
  [InlineData("game:hoe-iron", "speed:Soil", 4.625, 4.75)]
  [InlineData("game:hoe-iron", "attack", 2.295, 2.34)]
  public void The_ruled_figures(
    string code,
    string stat,
    double two,
    double three
  ) {
    Stat s = All()[code].Single(x => x.Name == stat);

    Assert.Equal(two, s.Grade2, 3);
    Assert.Equal(three, s.Grade3, 3);
  }
}

using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The flasks on the casting jobs of a world loaded as the game loads it.</summary>
[Collection(ItemViewsCollection.Name)]
public class CastingJobReaderTests : IDisposable {
  public void Dispose() => ItemViewsCollection.Reseed();

  private const string Pattern = "iiex:pattern-castbellyhelvestandard";
  private const string Casting = "iiex:cast-bellyhelve-standard";

  // Three pieces of 502 units, and the right pour's head of 214; the left pour's is 213.
  private const int Pieces = 1506;
  private const int Capacity = 1720;

  private static TestWorld Load() {
    var world = new TestWorld();
    world.LoadAsGame([RepoPaths.Mod("iiex")]);
    return world;
  }

  // Fails when the job's right side is not read: the head of a right pour is 213 units.
  [Fact]
  public void A_half_poured_long_flask_fed_from_the_right_takes_the_rest() {
    using TestWorld world = Load();
    var rig = CastingCellScenes.RammedFullLongFlask();
    TapPourTests.ServeShipped(rig.World.Api);
    rig.World.RegisterItem(Pattern);
    rig.World.RegisterItem(Casting);
    rig.World.RegisterItem(CastingCellScenes.Metal, 950f);
    var tree = new TreeAttribute();
    tree.SetInt("posx", rig.Cell.Pos.X);
    tree.SetInt("posy", rig.Cell.Pos.Y);
    tree.SetInt("posz", rig.Cell.Pos.Z);
    tree.SetInt("cc_sand", (int)SandStationLevel.Half);
    tree.SetString("cc_pattern", Pattern);
    tree.SetInt("cc_pressed", 3);
    tree.SetInt("cc_feedside", (int)FeedSide.Right);
    tree.SetBool("cc_copefitted", true);
    tree.SetInt("cc_copesand", (int)SandLevel.Full);
    tree.SetBool("cc_wedged1", true);
    tree.SetBool("cc_wedged2", true);
    tree.SetInt("mc_amount", 860);
    tree.SetString("mc_type", CastingCellScenes.Metal);
    tree.SetFloat("mc_temp", 1500f);
    tree.SetInt("mc_patcap", Capacity);

    rig.Cell.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(214, rig.Cell.Spec!.Share);
    Assert.EndsWith("-right", rig.Cell.FillingShapeRef);
    var canal = rig.CanalAt(FeedSide.Right);
    for (int tick = 0; tick < 100; tick++) {
      canal.PushMetalRaw(100, CastingCellScenes.Metal, 1500f, rig.World.World);
      rig.Tick();
    }
    var molten = rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!;
    Assert.Equal(Capacity, molten.CellAmount);
    rig.CoolToHardened();
    ReflectionHelpers.SetField(rig.Cell, "_copeOpen", true);
    rig.InteractEmptyHanded();
    ItemStack castings = Assert.Single(
      rig.Harvested,
      s => s.Collectible.Code.ToString() == Casting
    );
    Assert.Equal(Pieces, castings.StackSize * (Pieces / 3));
  }

  // Fails when a pattern's refusal names other flasks than its job files name, or in another order than
  // small, floor, pit, long.
  [Fact]
  public void The_wrong_flask_text_of_every_pattern_is_that_of_its_job_files() {
    using TestWorld world = Load();
    string[] order = ["smallflask", "floorflask", "pitflask", "longflask"];
    int patterns = 0;
    var faults = new List<string>();

    foreach (CollectibleObject pattern in world.Api.World.Collectibles) {
      if (
        pattern?.Code?.Domain != "iiex"
        || !CastingPatterns.IsPattern(pattern)
      )
        continue;
      patterns++;
      string type = pattern.Code.Path["pattern-".Length..];
      HashSet<string> sizes =
      [
        .. CastingJobSpecs
          .Casts()
          .Where(c => c.Type == type)
          .Select(c => c.Size),
      ];
      string[] names =
      [
        .. order
          .Where(sizes.Contains)
          .Select(s => Lang.Get($"iiex:castingstation-{s}")),
      ];
      string expected =
        names.Length < 2
          ? names[0]
          : $"{string.Join(", ", names[..^1])} {Lang.Get("iiex:castingstation-or")} {names[^1]}";
      string actual = BlockEntitySandCastingCell.FlasksOf(
        CastingWork.SpecsOf(pattern)
      );
      if (actual != expected)
        faults.Add($"{pattern.Code}: {actual}, not {expected}");
    }

    Assert.Equal(164, patterns);
    Assert.Empty(faults);
  }
}

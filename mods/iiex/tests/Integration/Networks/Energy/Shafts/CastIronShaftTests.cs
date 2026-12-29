using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the cast-iron shaft: axis-only connectors, its small buffer inertia, and network formation on placement.</summary>
public class CastIronShaftTests {
  private static BlockCastIronShaft ShaftBlock(string orientation) {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      $"iiex:mpenergy-shaft-main-{orientation}",
      200,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", orientation)
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest(orientation);
    return block;
  }

  [Fact]
  public void An_ns_shaft_connects_north_and_south_only() {
    var shaft = ShaftBlock("ns");
    Assert.True(shaft.HasConnectorAt(BlockFacing.NORTH));
    Assert.True(shaft.HasConnectorAt(BlockFacing.SOUTH));
    Assert.False(shaft.HasConnectorAt(BlockFacing.EAST));
    Assert.False(shaft.HasConnectorAt(BlockFacing.WEST));
  }

  [Fact]
  public void A_we_shaft_connects_east_and_west_only() {
    var shaft = ShaftBlock("we");
    Assert.True(shaft.HasConnectorAt(BlockFacing.EAST));
    Assert.True(shaft.HasConnectorAt(BlockFacing.WEST));
    Assert.False(shaft.HasConnectorAt(BlockFacing.NORTH));
    Assert.False(shaft.HasConnectorAt(BlockFacing.SOUTH));
  }

  [Fact]
  public void The_shaft_is_a_small_buffer_node() {
    var be = new BlockEntityCastIronShaft();

    Assert.IsAssignableFrom<IMpEnergyStorage>(be);
    Assert.Equal(IiexValues.ShaftInertia, be.Inertia, 3);
    Assert.True(
      IiexValues.ShaftInertia < IiexValues.FlywheelInertiaNormal,
      "a shaft buffers a little, far less than a dedicated flywheel"
    );
  }

  // Fails when the size group is dropped, so the shaft's codes lose `main`.
  [Fact]
  public void Main_shaft_codes_carry_the_size() {
    ExBlockDef def = BlockCastIronShaft
      .Definitions("iiex")
      .First(d => d.Location.Path.EndsWith("/shaft.json"));

    Assert.Equal(["main"], def.VariantStates("size"));
    Assert.Equal(
      "iiex:mpenergy-shaft-main-ns",
      ShaftBlock("ns").Code.ToString()
    );
  }

  // Fails when the Shafting grid recipe is kept, so a rod and a plate again make a shaft.
  [Fact]
  public void Rod_and_plate_no_longer_make_a_shaft() {
    var shaftOutputs = EnergyRecipeDefinitions
      .Definitions("iiex")
      .SelectMany(d => d.ToJson() is JArray a ? a : [d.ToJson()])
      .Where(r => !((string?)r["name"] ?? "").EndsWith("(at the Vice)"))
      .Select(r => (string?)r["output"]?["code"])
      .Where(c => c != null && c.StartsWith("iiex:mpenergy-shaft"));

    Assert.Empty(shaftOutputs);
  }

  [Fact]
  public void A_placed_shaft_forms_an_mpshaft_network() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));

    var pos = new BlockPos(0, 0, 0);
    world.Place(pos, ShaftBlock("ns"), new BlockEntityCastIronShaft());
    world.AddNode(pos, "mpshaft");

    Assert.IsType<MpShaftNetwork>(world.NetworkAt(pos));
    Assert.Equal("mpshaft", ShaftBlock("ns").NetworkType);
  }

  // Fails when the rating is read as the old shaft's 3400 N*m or the standing torque is dropped.
  [Fact]
  public void Main_shaft_reports_its_rating_and_standing_torque() {
    var be = new BlockEntityCastIronShaft();

    Assert.Equal(MpShaftSize.Main, be.Size);
    Assert.Equal(17000f, be.RatingNm);
    Assert.Equal(32.5f, be.StandingNm);
    Assert.Equal(IiexValues.ShaftRatingNm, be.RatingNm);
    Assert.Equal(IiexValues.ShaftStandingNm, be.StandingNm);
  }

  // Fails when the side check is dropped and the client swaps the shaft for a bevel itself.
  [Fact]
  public void A_client_gear_click_leaves_the_shaft_and_the_gear_to_the_server() {
    var world = new TestWorld();
    var shaft = ShaftBlock("ns");
    var pos = new BlockPos(0, 0, 0);
    world.Place(pos, shaft);
    world.Register(
      TestBlocks.Configure(new Block(), "iiex:mpenergy-bevel-ns", 210)
    );
    var player = world.Player();
    player.Hold(
      new ItemStack(TestBlocks.Configure(new Block(), "iiex:bevelgear", 211))
    );

    Assert.True(
      shaft.OnBlockInteractStart(
        world.ClientApi.World,
        player.Player,
        new BlockSelection { Position = pos }
      )
    );
    Assert.Same(shaft, world.GetBlock(pos));
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when the inventory form is the whole drawing (keys or both lip halves on a held shaft) or loses a lap cut or
  // the barrel.
  [Fact]
  public void The_inventory_shape_is_the_free_form_without_keys() {
    JToken def = BlockCastIronShaft
      .Definitions("iiex")
      .First(d => d.Location.Path.EndsWith("/shaft.json"))
      .ToJson();
    Assert.Equal(
      "iiex:mpenergy/shaft",
      (string)def["shapeInventory"]!["base"]!
    );
    string[] keep =
    [
      .. def["shapeInventory"]!["selectiveElements"]!.Select(e => (string)e!),
    ];
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "mpenergy",
          "shaft.json"
        )
      )
    );
    string[] drawn =
    [
      .. Paths(shape["elements"]!)
        .Where(p => Vanilla(shape["elements"]!, keep).Contains(p)),
    ];

    Assert.DoesNotContain(drawn, p => p.Contains("Key"));
    Assert.Equal(13, drawn.Count(p => p.StartsWith("Shaft1/EndNLipN/")));
    Assert.Equal(2, drawn.Count(p => p.StartsWith("Shaft1/EndNJoint/")));
    Assert.Equal(13, drawn.Count(p => p.StartsWith("Shaft1/EndSLipS/")));
    Assert.Equal(2, drawn.Count(p => p.StartsWith("Shaft1/EndSJoint/")));
    Assert.Contains("Shaft1/EndNJoint/EndNJointSeamW", drawn);
    Assert.DoesNotContain(drawn, p => p.StartsWith("Shaft1/EndNLipS"));
    Assert.DoesNotContain(drawn, p => p.StartsWith("Shaft1/EndSLipN"));
    Assert.DoesNotContain("Shaft1/KeyN", drawn);
    Assert.DoesNotContain(
      drawn,
      p => p.StartsWith("Shaft1/KeyN/") || p.StartsWith("Shaft1/KeyS/")
    );
    Assert.Contains("Shaft1", drawn);
    Assert.Contains("Shaft1/Shaft2", drawn);
  }

  /// <summary>The element paths the game's selective tesselation keeps: an exact name keeps the element and none of
  /// its children, "X/*" keeps the subtree, "X/child" keeps X and recurses with the child list.</summary>
  private static HashSet<string> Vanilla(JToken elements, string[] keep) {
    var kept = new HashSet<string>();
    Select(elements, keep, "", kept);
    return kept;
  }

  private static void Select(
    JToken elements,
    string[] keep,
    string prefix,
    HashSet<string> kept
  ) {
    foreach (JToken e in elements) {
      string name = (string)e["name"]!;
      string[] hits =
      [
        .. keep.Where(k => k == name || k.StartsWith(name + "/")),
      ];
      if (hits.Length == 0)
        continue;
      string path = prefix + name;
      kept.Add(path);
      if (hits.Contains(name + "/*"))
        AddAll(e["children"] ?? new JArray(), path + "/", kept);
      else
        Select(
          e["children"] ?? new JArray(),
          [
            .. hits.Where(k => k != name)
              .Select(k => k.Substring(name.Length + 1)),
          ],
          path + "/",
          kept
        );
    }
  }

  private static void AddAll(
    JToken elements,
    string prefix,
    HashSet<string> kept
  ) {
    foreach (string p in Paths(elements, prefix))
      kept.Add(p);
  }

  private static IEnumerable<string> Paths(
    JToken elements,
    string prefix = ""
  ) =>
    elements.SelectMany(e => {
      string path = prefix + (string)e["name"]!;
      return new[] { path }.Concat(
        Paths(e["children"] ?? new JArray(), path + "/")
      );
    });
}

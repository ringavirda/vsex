using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex filler host's <see cref="IFillerHost.StructureAngle"/> in every loaded variant, as degrees
/// added to <see cref="ExOrientation.AngleFromSide"/> of its <c>side</c> variant, or its <c>orientation</c> one
/// without it.</summary>
[Collection(HarmonyCollection.Name)]
public class StructureAngleTableTests {
  // A key is a class name, then a space and a type or orientation variant where that variant turns it apart.
  private static readonly Dictionary<string, int> Turns = new() {
    ["BlockBeddingFloor"] = 0,
    ["BlockBellyHelve"] = 0,
    ["BlockBendingMachine"] = 0,
    ["BlockBoilerCornish"] = 0,
    ["BlockBreastWheel"] = 0,
    ["BlockChargeDoor"] = 0,
    ["BlockColdBlastHearth"] = 0,
    ["BlockColdBlastTop"] = 0,
    ["BlockCupolaHearth"] = 0,
    ["BlockCupolaTop"] = 0,
    ["BlockDesignTable"] = 0,
    ["BlockDisengagingCoupling"] = 0,
    ["BlockDrillingPress"] = 0,
    ["BlockEngineHorizontal"] = 180,
    ["BlockEngineJetCondenser"] = 0,
    ["BlockEngineWatt"] = 180,
    ["BlockFastenerBench"] = 180,
    ["BlockFastenerBench riveter"] = 270,
    ["BlockFlywheel"] = 0,
    ["BlockFlywheel we"] = 90,
    ["BlockFlywheelLarge"] = 0,
    ["BlockFlywheelLarge we"] = 90,
    ["BlockHeatingHearth"] = 0,
    ["BlockHollowFire"] = 0,
    ["BlockHorizontalBoringMachine"] = 0,
    ["BlockLadle"] = 0,
    ["BlockLadleSupport"] = 0,
    ["BlockLathe"] = 0,
    ["BlockLedger"] = 0,
    ["BlockManualFluidPump"] = 0,
    ["BlockMoltenCanalSlopeRunner"] = 0,
    ["BlockOfficeTable"] = 0,
    ["BlockPlaner"] = 0,
    ["BlockPuddlingPull"] = 0,
    ["BlockPuddlingTop"] = 0,
    ["BlockPuddlingFirebox"] = 0,
    ["BlockPuddlingHearth"] = 0,
    ["BlockPuddlingRoof"] = 0,
    ["BlockRollingMill"] = 0,
    ["BlockSandCastingBed"] = 180,
    ["BlockSandCastingFloorFlask"] = 180,
    ["BlockSandCastingLongFlask"] = 180,
    ["BlockShankLadle"] = 0,
    ["BlockShaper"] = 0,
    ["BlockShear"] = 0,
    ["BlockSteamHammer"] = 0,
    ["BlockStorageRack"] = 0,
    ["BlockTakeoff"] = 0,
    ["BlockTwinTubMPBlower"] = 0,
    ["BlockWorkbench"] = 0,
  };

  // Fails when a variant's angle leaves the table, a host class has no row or a row matches no variant (mutation:
  // the megastructure base reads only `orientation`, or IFillerHost.AngleOf ignores `structureTurn`).
  [Fact]
  public void Every_filler_host_variant_turns_as_the_table_says() {
    using TestWorld world = BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare
    );
    IReadOnlyList<string> findings = Findings(
      Premise.NotEmpty(
        BlockLaws.Blocktypes(world, "iiex").SelectMany(type => type),
        "iiex block variants"
      ),
      Turns
    );
    Assert.True(findings.Count == 0, string.Join("\n", findings));
  }

  // Fails when a wrong angle, a host class with no row or a row with no variant passes, or a block that hosts no
  // fillers is held to the table.
  [Fact]
  [PlantedDefect(typeof(StructureAngleTableTests), nameof(Findings))]
  public void A_turn_off_the_table_is_found() {
    var blocks = new List<Block>
    {
      Placed(new TurnedHost(), "right", "north"),
      Placed(new TurnedHost(), "wrong", "west"),
      Placed(new PlainHost(), "unlisted", "north"),
      Placed(new Block(), "hostless", "north"),
    };

    Assert.Equal(
      [
        "iiex:wrong: 0, the table says 90",
        "iiex:unlisted: no row for PlainHost, angle 0, side 0",
        "row Absent matches no variant",
      ],
      Findings(
        blocks,
        new Dictionary<string, int> { ["TurnedHost"] = 0, ["Absent"] = 0 }
      )
    );
  }

  private sealed class TurnedHost : Block, IFillerHost {
    public JsonObject? FillerOffsets => null;

    public int StructureAngle => 0;
  }

  private sealed class PlainHost : Block, IFillerHost {
    public JsonObject? FillerOffsets => null;
  }

  private static Block Placed(Block block, string path, string side) =>
    TestBlocks.Configure(block, $"iiex:{path}", 1, ("side", side));

  /// <summary>Each filler host of <paramref name="blocks"/> whose angle is not the one
  /// <paramref name="turns"/> gives or that has no row there, then each row that matches none of them.</summary>
  public static IReadOnlyList<string> Findings(
    IEnumerable<Block> blocks,
    IReadOnlyDictionary<string, int> turns
  ) {
    var findings = new List<string>();
    var used = new HashSet<string>();
    foreach (Block block in blocks) {
      if (block is not IFillerHost host)
        continue;
      string name = block.GetType().Name;
      string[] keys =
      [
        $"{name} {block.Variant["type"]}",
        $"{name} {block.Variant["orientation"]}",
        name,
      ];
      string? key = keys.FirstOrDefault(turns.ContainsKey);
      if (key == null) {
        findings.Add(
          $"{block.Code}: no row for {name}, angle {host.StructureAngle}, side {Side(block)}"
        );
        continue;
      }
      used.Add(key);
      if (
        Turned(
          block.Code.ToString(),
          host.StructureAngle,
          Side(block),
          turns[key]
        ) is { } finding
      )
        findings.Add(finding);
    }
    findings.AddRange(
      turns.Keys.Except(used).Select(key => $"row {key} matches no variant")
    );
    return findings;
  }

  // Fails when Turned passes a quarter turn off its row, or faults an angle a whole turn from it.
  [Fact]
  [PlantedDefect(typeof(StructureAngleTableTests), nameof(Turned))]
  public void An_angle_off_its_row_is_named() {
    Assert.Null(Turned("iiex:planted", 270, 90, 180));
    Assert.Null(Turned("iiex:planted", 90, 270, 180));
    Assert.Equal(
      "iiex:planted: 0, the table says 270",
      Turned("iiex:planted", 360, 90, 180)
    );
  }

  public static string? Turned(string code, int angle, int side, int turn) {
    int expected = (side + turn) % 360;
    int actual = angle % 360;
    return actual == expected
      ? null
      : $"{code}: {actual}, the table says {expected}";
  }

  private static int Side(Block block) =>
    ExOrientation.AngleFromSide(
      block.Variant["side"] ?? block.Variant["orientation"]
    );
}

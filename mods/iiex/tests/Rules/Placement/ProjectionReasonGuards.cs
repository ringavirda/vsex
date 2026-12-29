using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Blower;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A machine held over an occupied footprint cell is refused with a reason the player reads: the shape
/// preview carries the lang key that names it.</summary>
public class ProjectionReasonGuards {
  /// <summary>What is wrong with a clear aim's reason and a refused aim's refusal; empty when the clear aim carries
  /// no reason and the refused one is refused with a reason the player reads.</summary>
  /// <param name="clearReason">The reason of the aim over free cells.</param>
  /// <param name="refused">Whether the aim over an occupied cell is refused.</param>
  /// <param name="refusedReason">The reason of that aim.</param>
  public static IReadOnlyList<string> Faults(
    string? clearReason,
    bool refused,
    string? refusedReason
  ) {
    List<string> faults = [];
    if (clearReason != null)
      faults.Add($"a clear cell carries the reason '{clearReason}'");
    if (!refused)
      faults.Add("an occupied cell is not refused");
    if (string.IsNullOrEmpty(refusedReason))
      faults.Add("the refusal names no reason");
    return faults;
  }

  public static IEnumerable<object[]> Machines() =>
    [
      ["riveter", BlockFastenerBench.Definitions("iiex").ToArray()],
      ["nailcutter", BlockFastenerBench.Definitions("iiex").ToArray()],
      ["hollowfire", BlockHollowFire.Definitions("iiex").ToArray()],
      ["twintubblower", BlockTwinTubMPBlower.Definitions("iiex").ToArray()],
    ];

  // Fails when a refused machine preview carries no reason: the HUD line and the recorded entry stay empty.
  [Theory]
  [MemberData(nameof(Machines))]
  public void A_machine_over_an_occupied_cell_names_why_it_is_refused(
    string type,
    ExBlockDef[] defs
  ) {
    var w = new FacingWorld(defs);
    var held = (Block)
      w.Defined.First(b =>
        MegablockFootprint.Of(b) != null && b.Variant?["type"] == type
      );
    TestPlayer player = w.World.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      FacingWorld.Pos.X + 5.5,
      FacingWorld.Pos.Y + 0.5,
      FacingWorld.Pos.Z + 0.5
    );
    var selection = new BlockSelection {
      Position = FacingWorld.Pos,
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };

    ShapeAim clear = CollectibleBehaviorMegablockPreview
      .Aim(w.World.World, held, player.Player, selection)!
      .Value;

    var footprint = MegablockFootprint.Of(clear.Placed)!;
    BlockPos occupied = footprint
      .ReservedCellsAt(w.World.World, clear.Cell)
      .Select(c => c.Pos)
      .First(p => !p.Equals(clear.Cell));
    w.World.Place(
      occupied,
      TestBlocks.Configure(new Block(), "test:stone", 9100)
    );

    ShapeAim refused = CollectibleBehaviorMegablockPreview
      .Aim(w.World.World, held, player.Player, selection)!
      .Value;

    Assert.Empty(Faults(clear.Reason, refused.Refused, refused.Reason));
  }

  // Fails when Faults passes a clear aim with a reason, an unrefused occupied cell or a refusal with no reason.
  [Fact]
  [PlantedDefect(typeof(ProjectionReasonGuards), nameof(Faults))]
  public void A_clear_aim_with_a_reason_and_a_refusal_without_one_are_named() {
    Assert.Empty(Faults(null, true, "iiex:preview-occupied"));
    Assert.Equal(
      ["a clear cell carries the reason 'x'"],
      Faults("x", true, "y")
    );
    Assert.Equal(["an occupied cell is not refused"], Faults(null, false, "y"));
    Assert.Equal(["the refusal names no reason"], Faults(null, true, ""));
    Assert.Equal(["the refusal names no reason"], Faults(null, true, null));
  }
}

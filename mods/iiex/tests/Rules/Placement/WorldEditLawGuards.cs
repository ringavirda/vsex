using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Pipes.Fittings;
using IronIndustryExpanded.Networks.Pipes.Segments;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex block with a block entity, and the machines that name each other's cells, under
/// <see cref="WorldEditLaw"/>.</summary>
[GuardOf(typeof(WorldEditLaw), nameof(WorldEditLaw.Run))]
[Collection(ItemViewsCollection.Name)]
public class WorldEditLawGuards(ITestOutputHelper output) {
  /// <summary>The block entities the law judged at its last green run.</summary>
  private const int CaseFloor = 716;

  private const string InCopy = "changed in a copy";
  private const string ByPlace = "depends on its place";

  private static readonly string[] Both = [InCopy, ByPlace];

  /// <summary>Finding key, and why the value moves by itself; each must still occur.</summary>
  private static readonly Dictionary<string, string> Allowed = Listed(
    (
      "a schematic brings no fasteners: a joint placed by one is made up again by hand",
      [
        .. Keys(
          ["iiex.BlockEntityCastIronShaft"],
          ["asmFast", "asmFastnorth", "asmFastsouth"],
          [InCopy]
        ),
        .. Keys(
          ["exlib.BlockEntityPipePassthrough"],
          ["asmFastnorth", "asmFastsouth"],
          [InCopy]
        ),
      ]
    ),
    (
      "the shaft's keyed ends, read from the shaft keys a schematic does not bring",
      Keys(["iiex.BlockEntityCastIronShaft"], ["ends"], [InCopy])
    ),
    (
      "the flow readout is smoothed over the ticks of the run that moved the gas, which a copy's run has not had",
      Keys(
        ["iiex.BlockEntityPipeSegment", "iiex.BlockEntityValve"],
        ["flow"],
        [InCopy]
      )
    ),
    (
      "vanilla numbers its mechanical networks in the order they form, and the server never reads the number back",
      Keys(["exlib.BlockEntityStructureFiller"], ["networkid"], [InCopy])
    ),
    (
      "a reading is written anew only when the torque moves by 2 % of the rating, so the original keeps an older sample than the copy's first",
      Keys(
        ["iiex.BlockEntityCastIronShaft"],
        ["mpReading/t", "mpReading/w"],
        [InCopy]
      )
    ),
    (
      "the case's drive turns the original alone, so the copy takes up the saved speed and coasts to rest",
      Keys(["iiex.BlockEntityFlywheel"], ["mpRun/w", "turnRadS"], [InCopy])
    )
  );

  private static Dictionary<string, string> Listed(
    params (string Reason, IEnumerable<string> Keys)[] groups
  ) =>
    groups
      .SelectMany(g => g.Keys.Select(key => (key, g.Reason)))
      .ToDictionary(e => e.key, e => e.Reason);

  private static IEnumerable<string> Keys(
    string[] owners,
    string[] paths,
    string[] faults
  ) =>
    from owner in owners
    from path in paths
    from fault in faults
    select $"{owner} {path} {fault}";

  private static WorldEditLaw.Case[] Linked() =>
    [
      WorldEditLaw.Linked(
        "belt-pair",
        """{"fill": {"code": "game:rock-granite", "from": [16, 5, 8], "to": [16, 5, 8]}}""",
        """{"fill": {"code": "game:rock-granite", "from": [13, 1, 6], "to": [13, 1, 6]}}""",
        """{"place": {"id": "side", "code": "iiex:mpenergy-shaft-main-ns", "at": [16, 6, 8]}}""",
        """{"place": {"id": "input", "code": "iiex:mpenergy-shaft-main-ns", "at": [13, 2, 6]}}""",
        """{"place": {"id": "drive", "code": "iiex:mpenergy-shaft-main-ns", "at": [16, 6, 7]}}""",
        """{"place": {"id": "driven", "code": "iiex:mpenergy-shaft-main-ns", "at": [13, 2, 7]}}""",
        """{"fit": {"at": {"of": "drive"}, "stack": "iiex:pulley-2-main"}}""",
        """{"fit": {"at": {"of": "driven"}, "stack": "iiex:pulley-1-main"}}""",
        """{"use": {"at": {"of": "drive"}, "with": {"stack": "iiex:belt"}, "seconds": 0, "keep": true}}""",
        """{"use": {"at": {"of": "driven"}, "seconds": 0, "keep": false}}""",
        """{"expect": {"at": {"of": "drive"}, "member": "BEBehaviorPulley.Belted", "equals": true}}"""
      ),
      WorldEditLaw.Linked(
        "gear-mesh-pair",
        """{"fill": {"code": "game:rock-granite", "from": [13, 1, 5], "to": [13, 1, 5]}}""",
        """{"fill": {"code": "game:rock-granite", "from": [14, 1, 5], "to": [14, 1, 5]}}""",
        """{"place": {"id": "side", "code": "iiex:mpenergy-shaft-main-ns", "at": [13, 2, 5]}}""",
        """{"place": {"id": "far-side", "code": "iiex:mpenergy-shaft-main-ns", "at": [14, 2, 5]}}""",
        """{"place": {"id": "drive", "code": "iiex:mpenergy-shaft-main-ns", "at": [13, 2, 4]}}""",
        """{"place": {"id": "far", "code": "iiex:mpenergy-shaft-main-ns", "at": [14, 2, 4]}}""",
        """{"fit": {"at": {"of": "drive"}, "stack": "iiex:linegear-16-main"}}""",
        """{"fit": {"at": {"of": "far"}, "stack": "iiex:linegear-16-main"}}""",
        """{"expect": {"at": {"of": "far"}, "member": "BEBehaviorLineGear.Fitted", "equals": true}}"""
      ),
      WorldEditLaw.Linked(
        "flywheel-on-a-shaft-run",
        """{"fill": {"code": "game:rock-granite", "from": [13, 1, 5], "to": [13, 1, 7]}}""",
        """{"place": {"id": "s3", "code": "iiex:mpenergy-shaft-main-ns", "at": [13, 2, 5]}}""",
        """{"place": {"id": "s2", "code": "iiex:mpenergy-shaft-main-ns", "at": [13, 2, 6]}}""",
        """{"place": {"id": "s1", "code": "iiex:mpenergy-shaft-main-ns", "at": [13, 2, 7]}}""",
        """{"place": {"id": "wheel", "code": "iiex:mpenergy-flywheel-normal-ns", "at": [13, 1, 8]}}""",
        """{"complete": {"of": "wheel"}}""",
        """{"power": {"at": {"of": "s2"}, "network": "mpshaft", "speed": 6, "torque": 1000}}"""
      ),
      WorldEditLaw.Linked(
        "ladle-on-its-support",
        """{"place": {"id": "ladle", "code": "iiex:molten-ladle-n", "at": [17, 0, 22]}}""",
        """{"place": {"id": "support", "code": "iiex:molten-ladlesupport-s", "at": [17, 1, 20]}}"""
      ),
      WorldEditLaw.Linked(
        "cold-blast-furnace",
        """{"place": {"id": "hearth", "code": "iiex:furnace-coldblasthearth-n", "at": [20, 1, 20]}}""",
        """{"place": {"id": "north", "code": "iiex:pipe-cast-passthrough-fire-ns", "at": [20, 3, 17]}}""",
        """{"place": {"id": "south", "code": "iiex:pipe-cast-passthrough-fire-ns", "at": [20, 3, 23]}}""",
        """{"place": {"id": "top", "code": "iiex:furnace-coldblasttop-n", "at": [19, 11, 20]}}""",
        """{"set": {"at": {"of": "hearth"}, "tree": {"bands": 7}}}""",
        """{"complete": {"of": "hearth"}}""",
        """{"complete": {"of": "top"}}""",
        """{"place": {"id": "iron", "code": "iiex:molten-canal-start-fire-e", "at": [23, 1, 20]}}""",
        """{"place": {"id": "slag", "code": "iiex:molten-canal-start-fire-w", "at": [17, 1, 20]}}"""
      ),
      WorldEditLaw.Linked(
        "cupola-over-canals",
        """{"fill": {"code": "game:rock-granite", "from": [16, 0, 16], "to": [24, 0, 24]}}""",
        """{"place": {"id": "hearth", "code": "iiex:furnace-cupolahearth-n", "at": [20, 1, 20]}}""",
        """{"place": {"id": "top", "code": "iiex:furnace-cupolatop-n", "at": [21, 6, 20]}}""",
        """{"complete": {"of": "hearth"}}""",
        """{"complete": {"of": "top"}}""",
        """{"place": {"id": "iron", "code": "iiex:molten-canal-start-fire-w", "at": [18, 1, 20]}}""",
        """{"place": {"id": "slag", "code": "iiex:molten-canal-start-fire-e", "at": [22, 1, 20]}}"""
      ),
      WorldEditLaw.Linked(
        "puddling-furnace",
        """{"fill": {"code": "game:rock-granite", "from": [0, 0, 0], "to": [17, 0, 11]}}""",
        """{"place": {"id": "hearth", "code": "iiex:furnace-puddlinghearth-n", "at": [5, 1, 5]}}""",
        """{"place": {"id": "fire", "code": "iiex:furnace-puddlingfirebox-n", "at": [3, 1, 5]}}""",
        """{"place": {"id": "roof", "code": "iiex:furnace-puddlingroof-n", "at": [4, 3, 4]}}""",
        """{"fill": {"code": "game:claybricks-good-fire", "from": [7, 4, 3], "to": [9, 10, 3]}}""",
        """{"fill": {"code": "game:claybricks-good-fire", "from": [7, 4, 4], "to": [7, 10, 4]}}""",
        """{"fill": {"code": "game:claybricks-good-fire", "from": [9, 4, 4], "to": [9, 10, 4]}}""",
        """{"fill": {"code": "game:claybricks-good-fire", "from": [7, 4, 5], "to": [9, 10, 5]}}""",
        """{"fill": {"code": "iiex:flue-straight-tier1-ud", "from": [8, 4, 4], "to": [8, 10, 4]}}""",
        """{"place": {"id": "top", "code": "iiex:furnace-puddlingtop-n", "at": [8, 11, 4]}}""",
        """{"place": {"id": "pull", "code": "iiex:furnace-puddlingpull-n", "at": [8, 2, 6]}}""",
        """{"complete": {"of": "top"}}""",
        """{"complete": {"of": "pull"}}""",
        """{"interact": {"at": {"of": "pull"}, "with": {"stack": "iiex:chain-iron", "count": 5}, "offHand": {"stack": "game:hammer-iron"}, "returns": true}}""",
        """{"complete": {"of": "hearth"}}"""
      ),
    ];

  // Open at both ends, the run leaks empty in seconds: its gas comes in the law's last round.
  private static WorldEditLaw.Case Gassed(int rounds) {
    WorldEditLaw.Case run = WorldEditLaw.Linked(
      "pipe-run-with-gas",
      """{"fill": {"code": "game:rock-granite", "from": [-1, 0, 0], "to": [-1, 0, 0]}}""",
      """{"fill": {"code": "game:rock-granite", "from": [4, 0, 0], "to": [4, 0, 0]}}""",
      """{"fill": {"code": "iiex:pipe-cast-straight-we", "from": [0, 0, 0], "to": [3, 0, 0]}}"""
    );
    return run with {
      Steps =
      [
        .. run.Steps,
        .. Enumerable.Repeat<Action<TestWorld, BlockPos>>(
          (_, _) => { },
          rounds - run.Steps.Length - 1
        ),
        (world, at) =>
          Assert.True(
            ((PipeNetwork)world.NetworkAt(at)!).TryProduceGas(
              100f,
              150f,
              "Steam",
              world.Accessor
            )
          ),
      ],
    };
  }

  private static WorldEditLaw.Case GassedThroughValve(int rounds) {
    WorldEditLaw.Case run = WorldEditLaw.Linked(
      "pipe-run-with-an-open-valve",
      """{"fill": {"code": "game:rock-granite", "from": [-1, 0, 0], "to": [-1, 0, 0]}}""",
      """{"fill": {"code": "game:rock-granite", "from": [7, 0, 0], "to": [7, 0, 0]}}""",
      """{"fill": {"code": "iiex:pipe-cast-straight-we", "from": [0, 0, 0], "to": [2, 0, 0]}}""",
      """{"fill": {"code": "iiex:pipe-cast-valve-we-s", "from": [3, 0, 0], "to": [3, 0, 0]}}""",
      """{"fill": {"code": "iiex:pipe-cast-straight-we", "from": [4, 0, 0], "to": [6, 0, 0]}}"""
    );
    return run with {
      Steps =
      [
        .. run.Steps,
        (world, at) =>
          (
            (BlockEntityValve)world.GetBlockEntity(at.AddCopy(3, 0, 0))!
          ).ToggleOpen(),
        .. Enumerable.Repeat<Action<TestWorld, BlockPos>>(
          (_, _) => { },
          rounds - run.Steps.Length - 2
        ),
        (world, at) =>
          Assert.True(
            ((PipeNetwork)world.NetworkAt(at)!).TryProduceGas(
              100f,
              150f,
              "Steam",
              world.Accessor
            )
          ),
      ],
    };
  }

  [Fact]
  public void A_copied_structure_saves_what_its_original_saves() {
    using TestWorld world = ItemViewsCollection.LoadIiex();

    WorldEditLaw.Case[] linked = Linked();
    BlockLaws.Law law = WorldEditLaw.Run(
      world,
      [
        .. Premise.NotEmpty(
          WorldEditLaw.Alone(world, "iiex"),
          "iiex blocks with a block entity"
        ),
        .. linked,
        Gassed(linked.Max(c => c.Steps.Length)),
        GassedThroughValve(linked.Max(c => c.Steps.Length)),
      ]
    );

    output.WriteLine(law.ToString());
    foreach (string finding in law.Findings)
      output.WriteLine("  " + finding);
    Assert.True(
      law.Cases >= CaseFloor,
      $"the WorldEdit law judged {law.Cases} block entities, below its floor of {CaseFloor}"
    );
    FindingLists.Assert(
      law.Findings,
      Allowed,
      new Dictionary<string, string>(),
      WorldEditLaw.Key
    );
    Assert.Empty(Allowed.Keys.Except(law.Findings.Select(WorldEditLaw.Key)));
  }
}

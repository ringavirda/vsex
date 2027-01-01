using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins, for every block entity of the tree-key goldens, the keys only one side of the save
/// knows, each with why.</summary>
[Collection(ItemViewsCollection.Name)]
[GuardOf(typeof(DeadKeys), nameof(DeadKeys.OfDeclared))]
public class DeadKeyTests {
  private const string ClientOnly = "read by the client only";
  private const string Slots =
    "vanilla's inventory reads it only when it has no slots yet";
  private const string FlowNode = "written only on a pipe network's run";
  private const string Pattern =
    "a pattern code no item holds is dropped on load";
  private const string Layer = "a layer code nothing holds is dropped on load";

  private const string Numbered = "alias of a way saved by its number";

  private const string ShearStroke = "alias of the shear's first field name";

  private const string OldTuyere =
    "a tuyere of a save from before the construction held it";

  private const string Wildcard =
    "read by the construction, which walks every wildcard it holds";

  private const string BeforeCommonBrick =
    "read to tell a save from before the common brick";

  private const string PaidBrick =
    "the brick paid, saved only once a stage has taken one";

  private const string UnbrickedPart =
    "a part saved with no brick under its key, which AlphaCommon reads";

  // Places a save held in world coordinates before they became offsets, read on any block entity.
  private static readonly string[] OldPlaces =
  [
    "ff_peers",
    "ff_ports",
    .. new[] { "mpBeltFar", "mpBeltFrom", "mpBeltTo" }
      .Concat(["mpMesh0/from", "mpMesh0/to"])
      .SelectMany(place => new[] { place + "X", place + "Y", place + "Z" }),
  ];

  // Read by every construction, written only once a refit of the block is marked.
  private const string Refits = "refits";

  // Read by every construction, written only while a stage stands built free.
  private const string FreeStages = "freeStages";

  private static readonly string[] WrittenOnDemand = [Refits, FreeStages];

  private static readonly Dictionary<string, string> Pinned = new() {
    ["BlockEntityAxleWall unread g"] = ClientOnly,
    ["BlockEntityAxleWall unread turnDirFromFacing"] = ClientOnly,
    ["BlockEntityBeddingFloor unwritten bed/layers/#"] = Layer,
    ["BlockEntityBeddingFloor unwritten bed/layers/#/code"] = Layer,
    ["BlockEntityBlastFurnaceCold unread wildcards/tuyereNorth"] = Wildcard,
    ["BlockEntityBlastFurnaceCold unread wildcards/tuyereSouth"] = Wildcard,
    ["BlockEntityBlastFurnaceCold unwritten tuyereN"] = OldTuyere,
    ["BlockEntityBlastFurnaceCold unwritten tuyereS"] = OldTuyere,
    ["BlockEntityCastIronRailing unwritten corner"] =
      "alias of a save from before corner railings went",
    ["BlockEntityCupolaFurnace unread wildcards/tuyereNorth"] = Wildcard,
    ["BlockEntityCupolaFurnace unread wildcards/tuyereSouth"] = Wildcard,
    ["BlockEntityCupolaFurnace unwritten tuyereN"] = OldTuyere,
    ["BlockEntityCupolaFurnace unwritten tuyereS"] = OldTuyere,
    ["BlockEntityCupolaFurnace unwritten wildcards/brick1"] = BeforeCommonBrick,
    ["BlockEntityCupolaFurnace unwritten wildcards/brick5"] =
      "the brick of a slag hole, by which an older save is known",
    ["BlockEntityPuddlingFurnace unwritten bands"] = UnbrickedPart,
    ["BlockEntityPuddlingFurnace unwritten wildcards/brick2"] = UnbrickedPart,
    ["BlockEntityPuddlingFurnace unwritten wildcards/common"] = PaidBrick,
    ["BlockEntityDesignTable unread inventory/qslots"] = Slots,
    ["BlockEntityDrillingPress unread inventory/qslots"] = Slots,
    ["BlockEntityFastenerBench unread inventory/qslots"] = Slots,
    ["BlockEntityFastenerBench unwritten shearRemaining"] = ShearStroke,
    ["BlockEntityLathe unread inventory/qslots"] = Slots,
    ["BlockEntityLedger unread inventory/qslots"] = Slots,
    ["BlockEntityOfficeTable unread inventory/qslots"] = Slots,
    ["BlockEntityLedger unwritten lg_book/drafts/#/heads/#/route"] = Numbered,
    ["BlockEntityLedger unwritten lg_book/orders/#/heads/#/route"] = Numbered,
    ["BlockEntityPipeSegment unwritten pf0"] = FlowNode,
    ["BlockEntityPipeSegment unwritten pf0/a"] = FlowNode,
    ["BlockEntityPipeSegment unwritten pf0/dmg"] = FlowNode,
    ["BlockEntityPipeSegment unwritten pf0/g"] = FlowNode,
    ["BlockEntityPipeSegment unwritten pf0/l"] = FlowNode,
    ["BlockEntityPipeSegment unwritten pf0/q"] = FlowNode,
    ["BlockEntityPipeSegment unwritten pf0/t"] = FlowNode,
    ["BlockEntityPipeSegment unwritten pf0/v"] = FlowNode,
    ["BlockEntityPipeSegment unwritten pf0/w"] = FlowNode,
    ["BlockEntityRollingMill unread inventory/qslots"] = Slots,
    ["BlockEntitySandCastingCell unwritten cc_pattern"] = Pattern,
    ["BlockEntitySandCastingFloorFlask unwritten cc_pattern"] = Pattern,
    ["BlockEntitySandCastingLongFlask unwritten cc_pattern"] = Pattern,
    ["BlockEntityShaper unread inventory/qslots"] = Slots,
    ["BlockEntityShear unread inventory/qslots"] = Slots,
    ["BlockEntityShear unwritten shearRemaining"] = ShearStroke,
    ["BlockEntitySmokeStackIntake unwritten draught"] =
      "written only while the stack draws",
    ["BlockEntityStructureFiller unwritten cboxes"] =
      "written only with collision boxes",
    ["BlockEntityStructureFiller unwritten hostedBehaviors"] =
      "written only with hosted behaviours",
    ["BlockEntityTunnelDoor unwritten wildcards/brick1"] = BeforeCommonBrick,
    ["BlockEntityTunnelDoor unwritten wildcards/fire1"] = BeforeCommonBrick,
    ["BlockEntityWorkbench unread inventory/qslots"] = Slots,
  };

  [Fact]
  public void Every_one_sided_key_is_pinned() {
    using var world = new TestWorld();
    try {
      world.LoadAsGame([RepoPaths.Mod("iiex")]);
    } finally {
      ItemViewsCollection.Reseed();
    }
    Type[] types = TreeKeyGoldenTests.Types();

    var found = new List<string>();
    foreach (
      Type type in Premise.NotEmpty(types, "block entity types with goldens")
    ) {
      DeadKeys.Report report = DeadKeys.OfDeclared(type, world);
      found.AddRange(report.Unread.Select(k => $"{type.Name} unread {k}"));
      found.AddRange(
        report.Unwritten.Select(k => $"{type.Name} unwritten {k}")
      );
    }

    string? OldPlace(string key) =>
      OldPlaces.FirstOrDefault(old => key.EndsWith(" unwritten " + old));
    string[] unpinned =
    [
      .. found
        .Except(Pinned.Keys)
        .Where(key =>
          OldPlace(key) == null
          && !WrittenOnDemand.Any(k => key.EndsWith(" unwritten " + k))
        ),
    ];
    string[] gone =
    [
      .. Pinned.Keys.Except(found),
      .. OldPlaces.Except(found.Select(OldPlace)),
      .. WrittenOnDemand.Where(r =>
        !found.Any(key => key.EndsWith(" unwritten " + r))
      ),
    ];
    Assert.True(
      unpinned.Length == 0 && gone.Length == 0,
      $"not pinned:\n{string.Join("\n", unpinned)}\n"
        + $"pinned and not found:\n{string.Join("\n", gone)}"
    );
  }
}

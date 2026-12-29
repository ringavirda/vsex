using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Testing;

/// <summary>A block's controls are declared whole: every id a cell or door names is in its
/// <c>controls</c> table, every table row has a box, no control box lies over another control's or
/// the body's, and the placed block selects each control box with its id. On a block that is no
/// <see cref="IFillerHost"/> a <c>part</c> its entity answers Hidden for once placed is one a player sets by hand: it
/// may overlap another part, skips the selection check and is reached with the other such parts hidden.</summary>
public static class ControlLaw {
  internal const string Name = "control";

  private const float Overlap = 1e-4f;

  private static readonly Cuboidf FullCube = new(0f, 0f, 0f, 1f, 1f, 1f);

  private static readonly int[] Angles = [0, 90, 180, 270];

  /// <summary>Reads the <c>controls</c>, <c>principalCell</c> and <c>fillerOffsets</c> boxes of every block of
  /// <paramref name="domain"/> with a control, a principal cell or a selection, control or door cell row.</summary>
  /// <remarks>One finding per check and variant: a cell's control or door id the table lacks; a door on a control whose
  /// kind is not <c>door</c>; a table id no box, door or moving part carries; an alsoId that is a table id; in one cell, a control
  /// box overlapping another control's box or a body box (selection boxes of no control, or collision boxes where the cell
  /// declares no selection) by more than 1e-4 on every axis; top-level boxes beside <c>principalCell</c> other than the
  /// default cube, unless the block is no <see cref="IFillerHost"/>, its row gives no body and the placed block answers
  /// them; a placed cell whose selection lacks a control's id; a control or door leaf box no player's look from round the
  /// block meets first, in the states placed, all open and each door open alone, a box behind a shut door judged with it
  /// open and a control of kind <c>part</c> by any one of its boxes. A control of <c>stage</c> above 0 skips the selection
  /// check and the reach check's placed state; an unplaceable variant is not judged. On a block that is no
  /// <see cref="IFillerHost"/> a <c>part</c> its entity answers Hidden for once placed may overlap another part and skips
  /// the selection check; on a megablock only where it lies over a shown part, and either may be a door row's.</remarks>
  /// <param name="world">Holds every variant judged and exlib's structure filler, as <see cref="BlockLaws.Run"/> does.</param>
  /// <param name="domain">The domain whose blocks are judged.</param>
  /// <returns>The law's blocktypes, variants judged and findings, each keyed by the variant's code.</returns>
  public static BlockLaws.Law Run(TestWorld world, string domain) {
    var findings = new List<string>();
    var sites = new BlockLaws.Sites();
    int blocks = 0,
      cases = 0;
    foreach (
      IGrouping<string, Block> type in BlockLaws.Blocktypes(world, domain)
    ) {
      Block[] declaring =
      [
        .. type.Where(b => BlockLaws.Signals(world, b).Controls),
      ];
      if (declaring.Length == 0)
        continue;
      blocks++;
      foreach (Block block in declaring) {
        cases++;
        string code = block.Code.ToString();
        IReadOnlyList<(string Label, CellBoxes Boxes)> cells = CellsOf(
          world,
          block
        );
        BlockPos at = sites.Next();
        (HashSet<string> absent, HashSet<string> finishes, bool ownBody) =
          Fresh(world, block, cells, at);
        findings.AddRange(
          Declared(code, block, cells, absent, finishes, ownBody)
        );
        findings.AddRange(Placed(world, block, cells, absent, at));
        findings.AddRange(
          ControlReach.Findings(block, [.. absent, .. finishes])
        );
      }
    }
    return new BlockLaws.Law(Name, blocks, cases, findings);
  }

  private static IReadOnlyList<(string Label, CellBoxes Boxes)> CellsOf(
    TestWorld world,
    Block block
  ) {
    var cells = new List<(string, CellBoxes)>();
    if (ControlBoxes.PrincipalRow(block) is { } principal)
      cells.Add(("principal", principal));
    if (block is IFillerHost host)
      foreach (
        FillerOffset cell in StructureFillers.ReadOffsets(host.FillerOffsets)
      )
        if (cell.Boxes != null)
          cells.Add(
            ($"({cell.Offset.X}, {cell.Offset.Y}, {cell.Offset.Z})", cell.Boxes)
          );
    return cells;
  }

  // The parts a freshly placed block does not hold yet (on a megablock its finishes only), a megablock's finishes, and
  // whether a one-cell block's own boxes are the body its row leaves out.
  private static (
    HashSet<string> Absent,
    HashSet<string> Finishes,
    bool OwnBody
  ) Fresh(
    TestWorld world,
    Block block,
    IReadOnlyList<(string Label, CellBoxes Boxes)> cells,
    BlockPos at
  ) {
    CellBoxes? row = ControlBoxes.PrincipalRow(block);
    bool host = block is IFillerHost;
    if (!host && row == null)
      return ([], [], false);
    try {
      world.Accessor.SetBlock(block.BlockId, at);
      block.OnBlockPlaced(world.World, at, new ItemStack(block));
    } catch (Exception) {
      return ([], [], false);
    }
    BlockEntity? entity = world.Accessor.GetBlockEntity(at);
    HashSet<string> absent =
    [
      .. BlockControls
        .Of(block)
        .Where(c =>
          c.Kind == BlockControls.PartKind
          && ControlBoxes.StateOf(entity, c.Id) == ControlState.Hidden
        )
        .Select(c => c.Id),
    ];
    HashSet<string> finishes = host ? Finishes(block, cells, absent) : [];
    if (host)
      absent.IntersectWith(finishes);
    bool ownBody =
      !host
      && row!.Collision is { Length: 0 }
      && row.Selection is not { Length: > 0 }
      && Holds(
        block.GetSelectionBoxes(world.Accessor, at),
        block.SelectionBoxes
      )
      && Holds(
        block.GetCollisionBoxes(world.Accessor, at),
        block.CollisionBoxes
      );
    try {
      world.Accessor.SetBlock(0, at);
    } catch (Exception) {
      // A removal that throws is the megablock law's finding.
    }
    return (absent, finishes, ownBody);
  }

  // The unstaged parts of which one stands where the others are hidden, told by a box of each over the other's.
  private static HashSet<string> Finishes(
    Block block,
    IReadOnlyList<(string Label, CellBoxes Boxes)> cells,
    HashSet<string> hidden
  ) {
    string[] parts =
    [
      .. BlockControls
        .Of(block)
        .Where(c => c.Kind == BlockControls.PartKind && c.Stage == 0)
        .Select(c => c.Id),
    ];
    var finishes = new HashSet<string>();
    foreach (string away in parts.Where(hidden.Contains))
      foreach (string standing in parts.Where(id => !hidden.Contains(id)))
        if (
          cells.Any(c =>
            BoxesOf(c.Boxes, away)
              .Any(a => BoxesOf(c.Boxes, standing).Any(b => Intersect(a, b)))
          )
        ) {
          finishes.Add(away);
          finishes.Add(standing);
        }
    return finishes;
  }

  private static IEnumerable<Cuboidf> BoxesOf(CellBoxes cell, string id) =>
    (cell.Controls ?? [])
      .Where(c => c.Id == id)
      .Select(c => c.Box)
      .Concat(
        (cell.Doors ?? []).Where(d => d.Control == id).SelectMany(d => d.Shut)
      );

  private static bool Holds(Cuboidf[]? all, Cuboidf[]? some) =>
    (some ?? []).All(s => (all ?? []).Any(a => !Differs(a, s)));

  private static IEnumerable<string> Declared(
    string code,
    Block block,
    IReadOnlyList<(string Label, CellBoxes Boxes)> cells,
    HashSet<string> absent,
    HashSet<string> finishes,
    bool ownBody
  ) {
    IReadOnlyList<BlockControl> table = BlockControls.Of(block);
    var ids = table.Select(c => c.Id).ToHashSet();

    string[] named =
    [
      .. cells
        .SelectMany(c =>
          (c.Boxes.Controls ?? [])
            .Select(x => x.Id)
            .Concat((c.Boxes.Doors ?? []).Select(d => d.Control))
        )
        .Where(id => !ids.Contains(id))
        .Distinct(),
    ];
    if (named.Length > 0)
      yield return $"{code} names controls its table does not list: {string.Join(", ", named)}";

    string[] notDoors =
    [
      .. cells
        .SelectMany(c => c.Boxes.Doors ?? [])
        .Select(d => d.Control)
        .Distinct()
        .Where(id =>
          !finishes.Contains(id)
          && BlockControls.Find(block, id) is { Kind: not "door" }
        )
        .Select(id => $"{id} ({BlockControls.Find(block, id)!.Kind})"),
    ];
    if (notDoors.Length > 0)
      yield return $"{code} has a door on a control whose kind is not door: {string.Join(", ", notDoors)}";

    string[] badWithin =
    [
      .. cells
        .SelectMany(c => c.Boxes.Doors ?? [])
        .Where(d =>
          d.Within != null
          && (
            d.Within == d.Control
            || BlockControls.Find(block, d.Within) is not { Kind: "door" }
          )
        )
        .Select(d => $"{d.Control} within {d.Within}")
        .Distinct(),
    ];
    if (badWithin.Length > 0)
      yield return $"{code} has a door within a control that is not another door: {string.Join(", ", badWithin)}";

    string[] unboxed =
    [
      .. table
        .Where(c => !MovingBoxes.Carries(block, c.Id))
        .Select(c => c.Id)
        .Where(id =>
          !cells.Any(c =>
            (c.Boxes.Controls ?? []).Any(x => x.Id == id)
            || (c.Boxes.Doors ?? []).Any(d => d.Control == id)
          )
        ),
    ];
    if (unboxed.Length > 0)
      yield return $"{code} lists controls with no box: {string.Join(", ", unboxed)}";

    string[] aliased =
    [
      .. table.SelectMany(c =>
        c.AlsoIds.Where(ids.Contains).Select(also => $"{c.Id} ({also})")
      ),
    ];
    if (aliased.Length > 0)
      yield return $"{code} has alsoIds that are controls themselves: {string.Join(", ", aliased)}";

    string[] overlapping =
    [
      .. cells
        .Where(c => Overlapping(block, c.Boxes, absent))
        .Select(c => c.Label),
    ];
    if (overlapping.Length > 0)
      yield return $"{code} has a control box over another control or the body in cells: {string.Join(", ", overlapping)}";

    if (
      ControlBoxes.PrincipalRow(block) != null
      && !ownBody
      && (!IsDefault(block.CollisionBoxes) || !IsDefault(block.SelectionBoxes))
    )
      yield return $"{code} declares collisionboxes or selectionboxes beside principalCell";
  }

  private static bool IsDefault(Cuboidf[]? boxes) =>
    boxes is { Length: 1 } && !Differs(boxes[0], FullCube);

  private static bool Differs(Cuboidf a, Cuboidf b) =>
    Math.Abs(a.X1 - b.X1) > Overlap
    || Math.Abs(a.Y1 - b.Y1) > Overlap
    || Math.Abs(a.Z1 - b.Z1) > Overlap
    || Math.Abs(a.X2 - b.X2) > Overlap
    || Math.Abs(a.Y2 - b.Y2) > Overlap
    || Math.Abs(a.Z2 - b.Z2) > Overlap;

  private static bool Overlapping(
    Block block,
    CellBoxes cell,
    HashSet<string> absent
  ) {
    bool IsPart(string id) =>
      BlockControls.Find(block, id) is { Kind: BlockControls.PartKind };
    bool SetByHand(string a, string b) =>
      (absent.Contains(a) || absent.Contains(b)) && IsPart(a) && IsPart(b);

    ControlBox[] controls = [.. cell.Controls ?? []];
    Cuboidf[] body = cell.Selection is { } selection
      ? [.. selection.Where(b => !controls.Any(c => ReferenceEquals(c.Box, b)))]
      : cell.Collision ?? [FullCube];
    for (int i = 0; i < controls.Length; i++) {
      for (int j = i + 1; j < controls.Length; j++)
        if (
          controls[i].Id != controls[j].Id
          && !SetByHand(controls[i].Id, controls[j].Id)
          && Intersect(controls[i].Box, controls[j].Box)
        )
          return true;
      if (body.Any(b => Intersect(controls[i].Box, b)))
        return true;
    }
    return false;
  }

  private static bool Intersect(Cuboidf a, Cuboidf b) =>
    Math.Min(a.X2, b.X2) - Math.Max(a.X1, b.X1) > Overlap
    && Math.Min(a.Y2, b.Y2) - Math.Max(a.Y1, b.Y1) > Overlap
    && Math.Min(a.Z2, b.Z2) - Math.Max(a.Z1, b.Z1) > Overlap;

  private static IEnumerable<string> Placed(
    TestWorld world,
    Block block,
    IReadOnlyList<(string Label, CellBoxes Boxes)> cells,
    HashSet<string> absent,
    BlockPos at
  ) {
    if (!cells.Any(c => c.Boxes.Controls is { Count: > 0 }))
      yield break;
    try {
      world.Accessor.SetBlock(block.BlockId, at);
      block.OnBlockPlaced(world.World, at, new ItemStack(block));
    } catch (Exception) {
      yield break;
    }

    var positions = new Dictionary<string, BlockPos> { ["principal"] = at };
    if (block is IFillerHost host) {
      BlockPos[] standing = BlockLaws.FillersOf(world, at);
      int[] angles = block is BlockFilledMegastructure mega
        ? [mega.StructureAngle]
        : [host.StructureAngle, .. Angles];
      foreach (int angle in angles) {
        List<FillerCell> footprint = StructureFillers.FootprintCells(
          host,
          at,
          angle
        );
        if (!footprint.Select(f => f.Pos).ToHashSet().SetEquals(standing))
          continue;
        List<FillerOffset> offsets = StructureFillers.ReadOffsets(
          host.FillerOffsets
        );
        for (int i = 0; i < offsets.Count; i++) {
          Vec3i o = offsets[i].Offset;
          positions[$"({o.X}, {o.Y}, {o.Z})"] = footprint[i].Pos;
        }
        break;
      }
    }

    var lacking = new List<string>();
    foreach ((string label, CellBoxes boxes) in cells) {
      if (!positions.TryGetValue(label, out BlockPos? pos))
        continue;
      Cuboidf[] selection =
        world.GetBlock(pos).GetSelectionBoxes(world.Accessor, pos) ?? [];
      foreach (ControlBox control in boxes.Controls ?? [])
        if (
          BlockControls.Find(block, control.Id) is not { Stage: > 0 }
          && !absent.Contains(control.Id)
          && !selection.Any(b =>
            b is CuboidfWithId { Id: { } id } && id == control.Id
          )
        )
          lacking.Add($"{control.Id} in {label}");
    }

    try {
      world.Accessor.SetBlock(0, at);
    } catch (Exception) {
      // A removal that throws is the megablock law's finding.
    }
    if (lacking.Count > 0)
      yield return $"{block.Code} placed selects controls without their id: {string.Join(", ", lacking)}";
  }
}

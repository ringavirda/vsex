using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Testing;

/// <summary>A large machine whose body stands in the chunk mesh is drawn in sections: each face by the cell of the
/// footprint it stands in, so it is lit from there, and each face once.</summary>
public static class SectionLaw {
  internal const string Name = "section";

  /// <summary>The longest side, in cells, from which a footprint counts as large. At two cells a torch at one end
  /// changes no pixel of the body by more than 10 in 255, which a player does not see.</summary>
  [CheckHelper("the footprint length from which Run judges a machine")]
  public const int Span = 3;

  /// <summary>Stands the first variant of each block class, entity class and first two code parts of <paramref name="domain"/> that has fillers, with every
  /// construction stage paid, and draws each cell of it.</summary>
  /// <remarks>A finding is a placement or a draw that throws, a face drawn by a cell farther from it, by more
  /// than <see cref="DrawnCell.Tolerance"/>, than the cell of the footprint the drawing code's own measure ranks first (to
  /// the face's bounding box, on a tie to the point behind its middle), and a footprint whose cells draw another
  /// number of faces than the body has. A machine whose footprint's longest side is under <see cref="Span"/>, or whose
  /// principal adds no quads to the chunk (an animator draws it), is not judged.</remarks>
  /// <param name="world">A world holding every variant of the blocks judged and exlib's structure filler
  /// (<see cref="BlockLaws.Run"/> stands one). <see cref="TestWorld.ClientTesselates"/> is turned on.</param>
  /// <param name="domain">The domain whose blocks are placed.</param>
  /// <returns>The machines with a large footprint as <see cref="BlockLaws.Law.Blocks"/>, those judged as
  /// <see cref="BlockLaws.Law.Cases"/> and <see cref="BlockLaws.Law.Compared"/>, and the findings, each keyed by the
  /// variant's code.</returns>
  public static BlockLaws.Law Run(TestWorld world, string domain) {
    world.ClientTesselates = true;
    world.SpawnInitializesBeforeRegistering = true;
    var findings = new List<string>();
    var judged = new List<string>();
    var sites = new BlockLaws.Sites();
    int blocks = 0;
    // One per machine: a definition may hold several under one code, told apart by a variant.
    foreach (
      Block block in world
        .World.Blocks.Where(b => b?.Code?.Domain == domain)
        .DistinctBy(b =>
          (b.GetType(), b.EntityClass, b.FirstCodePart(), b.FirstCodePart(1))
        )
        .ToList()
    ) {
      if (MegablockFootprint.Of(block) == null && block is not IFillerHost)
        continue;
      BlockPos at = sites.Next();
      try {
        world.Accessor.SetBlock(block.BlockId, at, new ItemStack(block));
        block.OnBlockPlaced(world.World, at, new ItemStack(block));
        BlockPos[] fillers = BlockLaws.FillersOf(world, at);
        if (LongestSide([at, .. fillers]) < Span)
          continue;
        blocks++;
        if (
          world.GetBlockEntity(at) is { } be
          && be.GetBehavior<ExRightClickConstructable>() != null
        )
          RccFake.Complete(be);
        if (Judge(world, block, at, fillers, findings))
          judged.Add(block.Code.ToString());
      } catch (Exception e) {
        findings.Add($"{block.Code} threw {BlockLaws.Describe(e)}");
      }
    }
    return new BlockLaws.Law(Name, blocks, judged.Count, findings) {
      Compared = judged,
    };
  }

  private static int LongestSide(BlockPos[] cells) =>
    Math.Max(
      cells.Max(c => c.X) - cells.Min(c => c.X),
      Math.Max(
        cells.Max(c => c.Y) - cells.Min(c => c.Y),
        cells.Max(c => c.Z) - cells.Min(c => c.Z)
      )
    ) + 1;

  private static bool Judge(
    TestWorld world,
    Block block,
    BlockPos at,
    BlockPos[] fillers,
    List<string> findings
  ) {
    MeshData[] body =
    [
      .. DrawnCell
        .Of(world, at)
        .Meshes.Select(m => m.Mesh)
        .Where(m => m.XyzFacesCount > 0),
    ];
    int faces = body.Sum(m => m.VerticesCount / 4);
    if (faces == 0)
      return false;

    var drawn = new List<(BlockPos Cell, MeshData Mesh)>();
    var pass = BodySections.Principal.Begin(world.World, at, block);
    foreach (MeshData whole in body) {
      MeshData mesh = whole;
      float[]? transform = null;
      if (pass?.Cut(ref mesh, ref transform) ?? true)
        drawn.Add((at, mesh));
    }
    pass?.End();
    foreach (BlockPos cell in fillers)
      drawn.AddRange(
        DrawnCell
          .Of(world, cell)
          .Meshes.Where(m => !m.FromBlock)
          .Select(m => (cell, m.Mesh))
      );

    BlockPos[] footprint = [at, .. fillers];
    int handed = 0,
      astray = 0;
    double worst = 0;
    foreach ((BlockPos cell, MeshData mesh) in drawn) {
      handed += mesh.VerticesCount / 4;
      Vec3i[] cells =
      [
        .. footprint.Select(c => new Vec3i(
          c.X - cell.X,
          c.Y - cell.Y,
          c.Z - cell.Z
        )),
      ];
      for (int face = 0; face < mesh.VerticesCount / 4; face++) {
        double away = Astray(BodySections.FaceOf(mesh, face), cells);
        if (away <= DrawnCell.Tolerance)
          continue;
        astray++;
        worst = Math.Max(worst, away);
      }
    }
    if (astray > 0)
      findings.Add(
        FormattableString.Invariant(
          $"{block.Code} draws {astray} faces from a cell away from them, {worst:0.00} at most"
        )
      );
    if (handed != faces)
      findings.Add($"{block.Code} hands over {handed} faces of {faces}");
    return true;
  }

  // How many blocks farther from the face the cell drawing it is than the one BodySections.Away ranks first; the face
  // is in the drawing cell's frame, the cells are offsets from it.
  private static double Astray(BodySections.Face face, Vec3i[] cells) {
    (float box, float behind) = BodySections.Away(face, new Vec3i(0, 0, 0));
    (float nearBox, float nearBehind) = cells.Min(c =>
      BodySections.Away(face, c)
    );
    double past = Math.Sqrt(box) - Math.Sqrt(nearBox);
    return past > 0 ? past : Math.Sqrt(behind) - Math.Sqrt(nearBehind);
  }
}

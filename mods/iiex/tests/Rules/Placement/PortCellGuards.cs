using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every megablock cell that carries a mechanical-power port, in every loaded variant, held to the
/// drawing: the cell holds a point of a drawn coupling element, so a port never sits where the mesh draws
/// no shaft.</summary>
public class PortCellGuards {
  private static readonly Regex CouplingElement = new(
    "^(Coupling|PortShaft|Shaft|Axle)",
    RegexOptions.Compiled
  );

  private const float Grid = 0.5f;

  private static readonly Assembly[] Assemblies =
  [
    typeof(BlockStructureFiller).Assembly,
    typeof(IndustryModule).Assembly,
    typeof(IronIndustryExpandedModSystem).Assembly,
  ];

  // The bolt cutter's nail machine and the riveter are 0170's cells; their ports and drawings are redrawn there.
  private static readonly Dictionary<string, string> Allowed = new() {
    ["iiex:forming-nailcutter-s"] =
      "order 0170 (D1: the nail machine is 0170's cell)",
    ["iiex:forming-riveter-w"] = "order 0170 (D1: the riveter is 0170's cell)",
  };

  /// <summary>Whether each power port cell of a variant holds a point of a drawn coupling element.</summary>
  /// <param name="ports">The cells carrying a power port, in the structure frame relative to the principal.</param>
  /// <param name="drawn">Each drawn element's name (its last path segment) and the cells its surface samples
  /// fall in, in the same frame.</param>
  /// <returns>One line per port cell no element named <c>Coupling</c>, <c>PortShaft</c>, <c>Shaft</c> or
  /// <c>Axle</c> (by prefix) reaches; empty when every port cell is held.</returns>
  public static List<string> Unheld(
    IEnumerable<Vec3i> ports,
    IEnumerable<(string Name, IReadOnlyCollection<Vec3i> Cells)> drawn
  ) {
    Vec3i[] held =
    [
      .. drawn
        .Where(d => CouplingElement.IsMatch(d.Name))
        .SelectMany(d => d.Cells),
    ];
    return
    [
      .. ports
        .Where(p => !held.Contains(p))
        .Select(p =>
          $"port cell ({p.X}, {p.Y}, {p.Z}) holds no point of a drawn coupling element"
        ),
    ];
  }

  private static bool IsPower(string? network) =>
    network != null && network.StartsWith("mp", StringComparison.Ordinal);

  private static IEnumerable<Vec3i> PortCells(IFillerHost host, int angle) =>
    StructureFillers
      .ReadOffsets(host.FillerOffsets)
      .Where(o =>
        IsPower(o.PortNetworkType)
        || (o.Behaviors ?? []).Any(b =>
          IsPower(b.Properties?["networkType"].AsString())
        )
      )
      .Select(o => ExOrientation.RotateOffset(o.Offset, angle));

  private static int CellOf(float value, float middle) =>
    (int)Math.Floor((value + 8d + 1e-6 * Math.Sign(middle - value)) / 16d);

  private static float[] Spun(float[] voxel, int spin) {
    (double x, double z) = ExOrientation.RotateXZ(
      voxel[0] - 8,
      voxel[2] - 8,
      spin
    );
    return [(float)x, voxel[1] - 8, (float)z];
  }

  private static List<(string, IReadOnlyCollection<Vec3i>)> Drawn(
    string shapePath,
    int spin
  ) =>
    [
      .. ShapeExtents
        .Surfaces(shapePath, Grid)
        .Select(e =>
        {
          float[] mid = Spun(e.Middle, spin);
          IReadOnlyCollection<Vec3i> cells =
          [
            .. e
              .Points.Select(point =>
              {
                float[] p = Spun(point, spin);
                return new Vec3i(
                  CellOf(p[0], mid[0]),
                  CellOf(p[1], mid[1]),
                  CellOf(p[2], mid[2])
                );
              })
              .Distinct(),
          ];
          return (e.Path.Split('/')[^1], cells);
        }),
    ];

  // Fails when a power port cell of a megablock variant holds no point of a drawn coupling element, unless the
  // variant's block is allowed.
  [Fact]
  public void Every_power_port_cell_holds_a_drawn_coupling() {
    using TestWorld world = BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      Assemblies,
      w => {
        IndustryModule.RegisterNetworkTypes(w.Networks);
        SeamLumpItems.Register(w);
      }
    );
    var findings = new List<string>();
    var judged = new List<Vec3i>();
    foreach (
      IGrouping<string, Block> type in BlockLaws.Blocktypes(world, "iiex")
    )
      foreach (Block block in type) {
        if (block is not IFillerHost host || block.Shape?.Base == null)
          continue;
        Vec3i[] ports = [.. PortCells(host, host.StructureAngle)];
        if (ports.Length == 0)
          continue;
        judged.AddRange(ports);
        string shape = MegablockFrames.ShapeFile(block.Shape.Base.ToString());
        findings.AddRange(
          Unheld(ports, Drawn(shape, (int)Math.Round(block.Shape.rotateY)))
            .Select(f => $"{block.Code} {f}")
        );
      }
    Premise.NotEmpty(judged, "power port cells");
    Assert.True(
      judged.Count >= 20,
      $"the guard judged {judged.Count} power port cells, below its floor of 20"
    );
    FindingLists.Assert(
      findings,
      Allowed,
      new Dictionary<string, string>(),
      f => f.Split(' ')[0]
    );
  }

  private static (string, IReadOnlyCollection<Vec3i>) Element(
    string name,
    params Vec3i[] cells
  ) => (name, cells);

  // Fails when a port cell no coupling element reaches is not a finding, or an element of another name holds one.
  [Fact]
  [PlantedDefect(typeof(PortCellGuards), nameof(Unheld))]
  public void A_port_cell_with_no_drawn_coupling_is_a_finding() {
    var here = new Vec3i(-1, 0, 0);
    var there = new Vec3i(0, 1, 0);

    Assert.Empty(Unheld([here], [Element("PortShaftWest", here)]));
    Assert.Single(Unheld([here], [Element("PortShaft", there)]));
    Assert.Single(Unheld([here], [Element("Housing", here)]));
    Assert.Contains(
      "(0, 1, 0)",
      Assert.Single(Unheld([here, there], [Element("Axle", here)]))
    );
  }

  /// <summary>The port cells a structure closes itself, so that no pipe, launder or shaft can stand before them.</summary>
  /// <param name="cells">The structure's filler cells in its own frame, the principal at the origin.</param>
  /// <returns>One line per port whose face looks at another cell of the structure; empty when every port is open.</returns>
  public static List<string> Closed(IReadOnlyCollection<FillerOffset> cells) =>
    [
      .. from port in cells
      where port.PortFace != null
      let across = port.Offset.AddCopy(
        BlockFacing.FromFirstLetter(port.PortFace[0])
      )
      where
        across.Equals(new Vec3i()) || cells.Any(c => c.Offset.Equals(across))
      select $"port cell ({port.Offset.X}, {port.Offset.Y}, {port.Offset.Z}) faces the structure's own cell on its "
        + $"{port.PortFace} face",
    ];

  // Fails when a megablock lays a filler before one of its own ports, where the pipe that feeds it must stand.
  [Fact]
  public void No_megablock_closes_its_own_port() {
    using TestWorld world = BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      Assemblies,
      w => {
        IndustryModule.RegisterNetworkTypes(w.Networks);
        SeamLumpItems.Register(w);
      }
    );
    int ports = 0;
    var findings = new List<string>();
    foreach (
      IGrouping<string, Block> type in BlockLaws.Blocktypes(world, "iiex")
    ) {
      if (type.First() is not IFillerHost host)
        continue;
      List<FillerOffset> cells = StructureFillers.ReadOffsets(
        host.FillerOffsets
      );
      ports += cells.Count(c => c.PortFace != null);
      findings.AddRange(Closed(cells).Select(f => $"{type.Key} {f}"));
    }
    Assert.True(
      ports >= 8,
      $"the guard judged {ports} port cells, below its floor of 8"
    );
    Assert.Empty(findings);
  }

  // Fails when a port that looks at its principal or at another filler is not a finding, or an open one is.
  [Fact]
  [PlantedDefect(typeof(PortCellGuards), nameof(Closed))]
  public void A_port_behind_its_own_filler_is_a_finding() {
    static FillerOffset Cell(int x, int z, string? port = null) =>
      new(
        new Vec3i(x, 0, z),
        false,
        null,
        null,
        port,
        port == null ? null : "pipe"
      );

    Assert.Empty(Closed([Cell(1, 0, "e"), Cell(1, 1)]));
    Assert.Single(Closed([Cell(1, 0, "w")]));
    Assert.Contains(
      "(1, 0, 0)",
      Assert.Single(Closed([Cell(1, 0, "s"), Cell(1, 1)]))
    );
  }
}

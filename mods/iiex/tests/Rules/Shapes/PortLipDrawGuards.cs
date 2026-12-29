using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shaper;
using IronIndustryExpanded.Structures.Machines.Shear;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A shaft port of an alpha machine draws exactly one of the two lip halves its shape carries, whichever way
/// the machine faces: the other half belongs to the shaft cell joined there.</summary>
public class PortLipDrawGuards {
  private sealed record Machine(
    string Shape,
    IEnumerable<ExBlockDef> Defs,
    System.Func<Block, IWorldAccessor, string[], string[]> Drawn,
    string? Type = null,
    System.Func<Block, string>? Hidden = null,
    char Port = 'E',
    int PortX = 1,
    int PortZ = 0
  );

  /// <summary>The lip group the port of a machine whose drawing has it at (<paramref name="x"/>, <paramref name="z"/>)
  /// hides: the half the shaft cell on the port's world face draws, found from the shape rotation by the rotation
  /// matrix and the shaft's own <see cref="ShaftEnds.Lip"/> rule.</summary>
  private static string Expected(Block block, char port, int x, int z) {
    double a = block.Shape.rotateY * System.Math.PI / 180d;
    int wx = (int)
      System.Math.Round(x * System.Math.Cos(a) + z * System.Math.Sin(a));
    int wz = (int)
      System.Math.Round(-x * System.Math.Sin(a) + z * System.Math.Cos(a));
    BlockFacing face = BlockFacing.FromVector(wx, 0, wz);
    return $"Coupling{port}" + ShaftEnds.Lip(face.Opposite);
  }

  private static readonly Regex Lip = new(@"^Coupling[NSEW]Lip[NS]$");

  private static string Last(string path) =>
    path[(path.LastIndexOf('/') + 1)..];

  private static string[] WithoutHidden(string[] halves, string hidden) =>
    [.. halves.Where(h => Last(h) != hidden)];

  private static string[] WithoutStar(string[]? kept) =>
    [.. kept!.Select(k => k[..^2])];

  private static readonly Machine[] Machines =
  [
    new(
      "lathe",
      BlockLathe.Definitions("iiex"),
      (b, w, h) => WithoutHidden(h, BlockLathe.HiddenPortLip(b)),
      "lathe",
      Hidden: BlockLathe.HiddenPortLip
    ),
    new(
      "lathemirror",
      BlockLathe.Definitions("iiex"),
      (b, w, h) => WithoutHidden(h, BlockLathe.HiddenPortLip(b)),
      "lathemirror",
      BlockLathe.HiddenPortLip,
      PortX: -1
    ),
    new(
      "shaper",
      [IiexFileDefs.Block("forming/shaper")],
      (b, w, h) => WithoutHidden(h, BlockShaper.HiddenPortLip(b)),
      Hidden: BlockShaper.HiddenPortLip
    ),
    new(
      "shapermirror",
      [IiexFileDefs.Block("forming/shapermirror")],
      (b, w, h) => WithoutHidden(h, BlockShaper.HiddenPortLip(b)),
      "shapermirror",
      BlockShaper.HiddenPortLip,
      PortX: -1
    ),
    new(
      "drillingpress",
      BlockDrillingPress.Definitions("iiex"),
      (b, w, h) => WithoutHidden(h, BlockDrillingPress.HiddenPortLip(b)),
      Hidden: BlockDrillingPress.HiddenPortLip,
      Port: 'N',
      PortX: 0,
      PortZ: -1
    ),
    new(
      "shear",
      BlockShear.Definitions("iiex").Take(1),
      (b, w, h) =>
        WithoutStar(UndrawnLips.Shown(b, w, [.. h.Select(p => p + "/*")]))
    ),
    new(
      "shearmirror",
      BlockShear.Definitions("iiex").Skip(1),
      (b, w, h) =>
        WithoutStar(UndrawnLips.Shown(b, w, [.. h.Select(p => p + "/*")])),
      "shearmirror"
    ),
    new(
      "rollingmill",
      BlockRollingMill.Definitions("iiex"),
      (b, w, h) =>
        WithoutStar(UndrawnLips.Shown(b, w, [.. h.Select(p => p + "/*")]))
    ),
    new(
      "bellyhelve",
      BlockBellyHelve.Definitions("iiex"),
      (b, w, h) =>
        WithoutStar(UndrawnLips.Shown(b, w, [.. h.Select(p => p + "/*")]))
    ),
    .. new[]
    {
      BlockFastenerBench.NailCutter,
      "nailcuttermirror",
      BlockFastenerBench.BoltCutter,
      BlockFastenerBench.Riveter,
    }.Select(type => new Machine(
      type,
      BlockFastenerBench.Definitions("iiex"),
      (b, w, h) =>
        WithoutStar(UndrawnLips.Shown(b, w, [.. h.Select(p => p + "/*")])),
      type
    )),
  ];

  /// <summary>The path of every lip half group of <paramref name="shape"/>.</summary>
  private static string[] Halves(JObject shape) {
    var halves = new List<string>();

    void Walk(JToken? elements, string path) {
      foreach (var element in elements ?? new JArray()) {
        string name = (string)element["name"]!;
        string at = path == "" ? name : $"{path}/{name}";
        if (Lip.IsMatch(name))
          halves.Add(at);
        Walk(element["children"], at);
      }
    }

    Walk(shape["elements"], "");
    return [.. halves];
  }

  /// <summary>The ports of a block that draw other than one lip half.</summary>
  /// <param name="label">The machine and block the lines name.</param>
  /// <param name="halves">The path of every lip half group of the shape.</param>
  /// <param name="drawn">The halves the block draws.</param>
  /// <returns>One line per port drawing none or both halves; empty when every port draws exactly one.</returns>
  public static IReadOnlyList<string> PortFaults(
    string label,
    string[] halves,
    string[] drawn
  ) =>
    [
      .. halves
        .GroupBy(h => h[..^4])
        .Select(port => (port.Key, Count: drawn.Count(d => port.Contains(d))))
        .Where(p => p.Count != 1)
        .Select(p => $"{label}: {p.Key} draws {p.Count}"),
    ];

  // Fails when a port that draws both lip halves or neither passes (mutant: PortFaults returns an empty list).
  [Fact]
  [PlantedDefect(typeof(PortLipDrawGuards), nameof(PortFaults))]
  public void A_port_drawing_both_halves_or_neither_is_named() {
    string[] halves = ["Stub/CouplingELipN", "Stub/CouplingELipS"];

    Assert.Empty(PortFaults("m", halves, ["Stub/CouplingELipS"]));
    Assert.Equal(
      ["m: Stub/CouplingE draws 2"],
      PortFaults("m", halves, halves)
    );
    Assert.Equal(["m: Stub/CouplingE draws 0"], PortFaults("m", halves, []));
  }

  // Fails when a port draws both halves or neither in some facing, or a machine's port hides the half its own drawing
  // keeps (mutant: HiddenPortLip returning the other half), on the lathe, shaper, drilling machine, shear, mill, helve and benches.
  [Fact]
  public void A_shaft_port_draws_exactly_one_lip_half_in_every_facing() {
    var wrong = new List<string>();
    foreach (Machine machine in Machines) {
      using TestWorld world = PortLips.World(machine.Defs);
      var shape = JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "shapes",
            "forming",
            machine.Shape + ".json"
          )
        )
      );
      string[] halves = Halves(shape);
      Premise.NotEmpty(halves, $"lip halves of {machine.Shape}");
      Block[] blocks =
      [
        .. machine
          .Defs.SelectMany(d => DefinitionCodes.Expand(d))
          .Select(v => PortLips.Block(world, v.Code))
          .Where(b => b?.Shape != null)
          .Where(b =>
            machine.Type == null || b.Variant["type"] == machine.Type
          ),
      ];
      Premise.NotEmpty(blocks, $"blocks of {machine.Shape}");
      var facings = new HashSet<int>();
      for (int pass = 0; pass < 2; pass++) {
        foreach (Block block in blocks) {
          facings.Add((int)block.Shape.rotateY);
          string[] drawn = machine.Drawn(block, world.World, halves);
          if (
            machine.Hidden is { } hidden
            && hidden(block)
              != Expected(block, machine.Port, machine.PortX, machine.PortZ)
          )
            wrong.Add(
              $"{machine.Shape} {block.Code} rotateY {block.Shape.rotateY}: hides {hidden(block)}"
            );
          wrong.AddRange(
            PortFaults(
              $"{machine.Shape} {block.Code} rotateY {block.Shape.rotateY}",
              halves,
              drawn
            )
          );
        }
        foreach (Block block in blocks)
          PortLips.Turned(block);
      }
      Assert.Equal(4, facings.Count);
    }

    Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(40)));
  }
}

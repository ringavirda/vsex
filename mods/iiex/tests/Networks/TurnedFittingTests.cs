using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Definitions;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The valve's handwheel turns a quarter at a time about the pipe's axis: which turns each orientation has, the angle each takes, what the shape and the hand assembly make of them.</summary>
[Collection(SharedIiex.Name)]
public class TurnedFittingTests(SharedIiex shared) {
  private static readonly string[] Orientations =
  [
    "ns",
    "we",
    "ud",
    "sn",
    "ew",
    "du",
  ];

  private static readonly string[] Tiers = ["cast", "riveted"];

  private readonly TestWorld _world = shared.World;

  private Block[] Valves(string tier) =>
    [
      .. _world.World.Blocks.Where(b =>
        b.Code?.Domain == "iiex"
        && b.Code.Path.StartsWith($"pipe-{tier}-valve-")
      ),
    ];

  private static readonly Dictionary<string, Vec3d> FaceDirections = new() {
    ["u"] = new Vec3d(0, 1, 0),
    ["d"] = new Vec3d(0, -1, 0),
    ["n"] = new Vec3d(0, 0, -1),
    ["s"] = new Vec3d(0, 0, 1),
    ["e"] = new Vec3d(1, 0, 0),
    ["w"] = new Vec3d(-1, 0, 0),
  };

  // Where a part drawn out along +Y ends up under the given rotations, turned as the tessellator does.
  private static Vec3d Pointed(float x, float y, float z, Cuboidf? part = null) {
    Cuboidf drawn = part ?? new Cuboidf(0.4f, 0.8f, 0.4f, 0.6f, 1f, 0.6f);
    Cuboidf turned = drawn.RotatedCopy(x, y, z, new Vec3d(0.5, 0.5, 0.5));
    return new Vec3d(
      ((turned.X1 + turned.X2) / 2) - 0.5,
      ((turned.Y1 + turned.Y2) / 2) - 0.5,
      ((turned.Z1 + turned.Z2) / 2) - 0.5
    ).Normalize();
  }

  // Fails when a skip is lost or the turn group is cut short: an orientation then has other than the four faces across its axis (mutant: the "*-ns-n" skip dropped).
  [Theory]
  [InlineData("cast")]
  [InlineData("riveted")]
  public void Turn_FourVariantsPerAxis(string tier) {
    Block[] valves = Valves(tier);

    foreach (string orientation in Orientations) {
      string[] have =
      [
        .. valves
          .Where(b => b.Variant["orientation"] == orientation)
          .Select(b => b.Variant["turn"]!)
          .OrderBy(t => t),
      ];
      Assert.Equal(PipeTurns.Across(orientation).OrderBy(t => t), have);
    }
  }

  // Fails when the quarter turn is taken the wrong way round, so a turn reaches the opposite face (mutant: the sin sign of the Z rotation in PipeTurns.Apply flipped).
  [Fact]
  public void Turn_AngleMatchesFaceVectors() {
    var rotations = new (string, int, int)[]
    {
      ("ns", 0, 0),
      ("we", 0, 90),
      ("ud", 90, 0),
      ("sn", 0, 180),
      ("ew", 0, -90),
      ("du", 90, 180),
    };

    foreach ((string orientation, int rotX, int rotY) in rotations)
      foreach (string turn in PipeTurns.Across(orientation)) {
        int angle = PipeTurns.Angle(rotX, rotY, new Vec3i(0, 1, 0), turn);

        Vec3d at = Pointed(rotX, rotY, angle);
        Vec3d face = FaceDirections[turn];
        Assert.True(
          System.Math.Abs(at.X - face.X) < 1e-4
            && System.Math.Abs(at.Y - face.Y) < 1e-4
            && System.Math.Abs(at.Z - face.Z) < 1e-4,
          $"{orientation}-{turn}: angle {angle} points at {at}"
        );
      }
    Assert.Equal(-1, PipeTurns.Angle(0, 0, new Vec3i(0, 1, 0), "n"));
  }

  // Fails when a shape entry carries no rotateZ, or the one of another turn, so the drawn handwheel does not stand where the variant's name puts it (mutant: rotateZ left out of the shape loop).
  [Theory]
  [InlineData("cast")]
  [InlineData("riveted")]
  public void Turn_ShapeFollowsTurn(string tier) {
    JToken shapes = BlockValve.Definitions("iiex").Single().ToJson()[
      "shapebytype"
    ]!;
    var rotations = new Dictionary<string, (int, int)> {
      ["ns"] = (0, 0),
      ["we"] = (0, 90),
      ["ud"] = (90, 0),
      ["sn"] = (0, 180),
      ["ew"] = (0, -90),
      ["du"] = (90, 180),
    };

    foreach (string orientation in Orientations)
      foreach (string turn in PipeTurns.Across(orientation)) {
        JToken shape = shapes[$"*-{tier}-valve-{orientation}-{turn}"]!;
        (int x, int y) = rotations[orientation];
        Assert.Equal(x, (int?)shape["rotateX"] ?? 0);
        Assert.Equal(y, (int?)shape["rotateY"] ?? 0);

        Vec3d at = Pointed(x, y, (int?)shape["rotateZ"] ?? 0);
        Vec3d face = FaceDirections[turn];
        Assert.True(
          System.Math.Abs(at.X - face.X) < 1e-4
            && System.Math.Abs(at.Y - face.Y) < 1e-4
            && System.Math.Abs(at.Z - face.Z) < 1e-4,
          $"{tier}-{orientation}-{turn}: drawn toward {at}"
        );
      }
  }

  // Fails when a tier's valve is not hand assembled with its own cap (mutant: the riveted cap override of the valve's handAssemblyByType left out).
  [Theory]
  [InlineData("cast", "iiex:pipecap-cast")]
  [InlineData("riveted", "iiex:pipecap-riveted")]
  public void Valve_FixedByHand(string tier, string cap) {
    Block[] valves = Valves(tier);

    Assert.NotEmpty(valves);
    foreach (Block valve in valves) {
      HandAssemblySpec spec =
        HandAssemblySpec.Of(valve)
        ?? throw new Xunit.Sdk.XunitException(
          $"{valve.Code} opts out of hand assembly"
        );
      Assert.Equal(2, spec.PerJoint);
      Assert.Equal("iiex:bolt", spec.Fastener);
      Assert.Equal(cap, spec.Cap);
    }
  }

  // Fails when a valve at a later turn drops or picks as itself and not as the ns valve at the first turn, so the creative inventory fills with turns (mutant: the turn group declared with "d" before "u").
  [Theory]
  [InlineData("cast")]
  [InlineData("riveted")]
  public void Turn_DropsStack(string tier) {
    foreach (Block valve in Valves(tier)) {
      ItemStack picked = valve.OnPickBlock(
        _world.World,
        new BlockPos(0, 1, 0, 0)
      );

      Assert.Equal(
        $"iiex:pipe-{tier}-valve-ns-u",
        picked.Collectible.Code.ToString()
      );
    }
  }

  // Fails when a renamed code is left at its old spelling in the block table (mutant: the cast valve's turn group dropped).
  [Fact]
  public void Turn_RenamedCodesResolve() {
    foreach (
      string code in new[]
      {
        "iiex:pipe-cast-valve-sn-u",
        "iiex:pipe-riveted-valve-sn-u",
      }
    )
      Assert.NotNull(_world.World.GetBlock(new AssetLocation(code)));
  }

  private static readonly Cuboidf LeverEast = new(
    0.8f,
    0.4f,
    0.4f,
    1f,
    0.6f,
    0.6f
  );

  private Block[] Gauges(string type) =>
    [
      .. _world.World.Blocks.Where(b =>
        b.Code?.Domain == "iiex" && b.Code.Path.StartsWith($"pipe-cast-{type}-")
      ),
    ];

  private static bool Near(Vec3d at, Vec3d face) =>
    System.Math.Abs(at.X - face.X) < 1e-4
    && System.Math.Abs(at.Y - face.Y) < 1e-4
    && System.Math.Abs(at.Z - face.Z) < 1e-4;

  // Fails when a gauge takes other turns than the ruled ones, or a skip is lost (mutant: "u" left in the horizontal turns of PipeTurns.PressureValve; "n" left in PipeTurns.Indicator's horizontal turns).
  [Theory]
  [InlineData("pressurevalve", "ns", "ew")]
  [InlineData("pressurevalve", "sn", "ew")]
  [InlineData("pressurevalve", "we", "ns")]
  [InlineData("pressurevalve", "ew", "ns")]
  [InlineData("pressurevalve", "ud", "esnw")]
  [InlineData("pressurevalve", "du", "esnw")]
  [InlineData("indicator", "ns", "du")]
  [InlineData("indicator", "we", "du")]
  [InlineData("indicator", "ud", "esnw")]
  public void Turn_GaugesTakeTheRuledTurns(
    string type,
    string orientation,
    string ruled
  ) {
    string[] have =
    [
      .. Gauges(type)
        .Where(b => b.Variant["orientation"] == orientation)
        .Select(b => b.Variant["turn"]!)
        .OrderBy(t => t),
    ];

    Assert.Equal(ruled.Select(c => c.ToString()).OrderBy(t => t), have);
  }

  // Fails when the stepping offers a turn the piece does not take, or fixes a turn the skip should have dropped (mutant: the "*-we-u" skip of the pressure valve dropped from PipeTurns.Skipped).
  [Theory]
  [InlineData("pressurevalve", "we", "u")]
  [InlineData("pressurevalve", "we", "d")]
  [InlineData("pressurevalve", "we", "e")]
  [InlineData("pressurevalve", "ns", "n")]
  [InlineData("pressurevalve", "ns", "u")]
  [InlineData("indicator", "ns", "e")]
  [InlineData("indicator", "we", "s")]
  [InlineData("indicator", "ns", "n")]
  public void Turn_SkippedTurnsDoNotExist(
    string type,
    string orientation,
    string turn
  ) {
    Assert.Null(
      _world.World.GetBlock(
        new AssetLocation($"iiex:pipe-cast-{type}-{orientation}-{turn}")
      )
    );
  }

  // Fails when a gauge's shape entry carries no rotateZ or riser rotateY, or the one of another turn, so the drawn lever or gauge does not stand where the name puts it (mutant: the rotateZ left out of the shape loop of BlockPressureValve and PipeIndicatorDefinitions).
  [Theory]
  [InlineData("pressurevalve")]
  [InlineData("indicator")]
  public void Turn_GaugeShapeFollowsTurn(string type) {
    JToken shapes = (
      type == "pressurevalve"
        ? BlockPressureValve.Definitions("iiex").Single()
        : PipeIndicatorDefinitions.Definitions("iiex").Single()
    ).ToJson()["shapebytype"]!;
    Cuboidf drawn =
      type == "pressurevalve"
        ? LeverEast
        : new Cuboidf(0.4f, 0.8f, 0.4f, 0.6f, 1f, 0.6f);

    foreach (Block block in Gauges(type)) {
      string orientation = block.Variant["orientation"]!;
      string turn = block.Variant["turn"]!;
      JToken shape = shapes[$"*-cast-{type}-{orientation}-{turn}"]!;

      Vec3d at = Pointed(
        (int?)shape["rotateX"] ?? 0,
        (int?)shape["rotateY"] ?? 0,
        (int?)shape["rotateZ"] ?? 0,
        drawn
      );
      Assert.True(
        Near(at, FaceDirections[turn]),
        $"{block.Code}: drawn toward {at}"
      );
    }
  }

  // Fails when the boxes of a gauge turn about other than its shape does, so the selection and collision stand off the drawing (mutant: GetTurnedRotations of BlockPressureValve and BlockIndicator not overridden).
  [Theory]
  [InlineData("pressurevalve")]
  [InlineData("indicator")]
  public void Turn_GaugeBoxesFollowTurn(string type) {
    JToken shapes = (
      type == "pressurevalve"
        ? BlockPressureValve.Definitions("iiex").Single()
        : PipeIndicatorDefinitions.Definitions("iiex").Single()
    ).ToJson()["shapebytype"]!;
    Cuboidf drawn =
      type == "pressurevalve"
        ? LeverEast
        : new Cuboidf(0.4f, 0.8f, 0.4f, 0.6f, 1f, 0.6f);

    foreach (Block block in Gauges(type)) {
      string orientation = block.Variant["orientation"]!;
      string turn = block.Variant["turn"]!;
      object[] args = [orientation, turn, 0f, 0f, 0f];
      typeof(BlockNetworkNode)
        .GetMethod(
          "GetTurnedRotations",
          System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance
        )!
        .Invoke(block, args);

      Vec3d at = Pointed((float)args[2], (float)args[3], (float)args[4], drawn);
      Assert.True(
        Near(at, FaceDirections[turn]),
        $"{block.Code}: boxes turned toward {at}"
      );
    }
  }

  // Fails when a pressure valve is not hand assembled with the cast cap (mutant: HandAssembly left out of the pressure valve's def).
  [Fact]
  public void PressureValve_FixedByHand() => AssertFixedByHand("pressurevalve");

  // Fails when an indicator is not hand assembled with the cast cap (mutant: HandAssembly left out of the indicator's def).
  [Fact]
  public void Indicator_FixedByHand() => AssertFixedByHand("indicator");

  private void AssertFixedByHand(string type) {
    Block[] gauges = Gauges(type);

    Assert.NotEmpty(gauges);
    foreach (Block gauge in gauges) {
      HandAssemblySpec spec =
        HandAssemblySpec.Of(gauge)
        ?? throw new Xunit.Sdk.XunitException(
          $"{gauge.Code} opts out of hand assembly"
        );
      Assert.Equal(2, spec.PerJoint);
      Assert.Equal("iiex:bolt", spec.Fastener);
      Assert.Equal("iiex:pipecap-cast", spec.Cap);
    }
  }

  // Fails when a gauge at a later turn does not pick as the first turn of its creative variant (mutant: "u" in BlockIndicator.FirstTurn changed to "d"; the indicator's fallback orientation or the pressure valve's "ns" left to the exlib default).
  [Theory]
  [InlineData("pressurevalve", "iiex:pipe-cast-pressurevalve-ns-e")]
  [InlineData("indicator", "iiex:pipe-cast-indicator-ns-u")]
  public void Turn_GaugeDropsStack(string type, string expected) {
    foreach (Block gauge in Gauges(type)) {
      // As the game has it: a loaded node lists the orientations it found.
      gauge.OnLoaded(_world.Api);
      ItemStack picked = gauge.OnPickBlock(
        _world.World,
        new BlockPos(0, 1, 0, 0)
      );

      Assert.True(
        expected == picked.Collectible.Code.ToString(),
        $"{gauge.Code} picks {picked.Collectible.Code}"
      );
    }
  }
}

using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The input shaft a held-tool machine draws turns in the world with the line shaft coupled to its port, read
/// from the matrices each is drawn by and not from their lips.</summary>
[Collection(HarmonyCollection.Name)]
public class InputShaftSideTests {
  private const string Shaft = "Shaft2";
  private const double From = 0.9;
  private const double Turn = 0.3;

  private static void Show(
    TestWorld world,
    MpRunAngles angles,
    NodeKey[] anchors,
    double angle,
    params BlockEntity[] twins
  ) {
    long now = world.ClientApi.ElapsedMilliseconds;
    angles.Receive(
      new MpRunAnglePacket {
        X = [.. anchors.Select(a => a.Pos.X)],
        Y = [.. anchors.Select(a => a.Pos.Y)],
        Z = [.. anchors.Select(a => a.Pos.Z)],
        Slot = [.. anchors.Select(a => (int)a.Slot)],
        Angle = [.. anchors.Select(_ => angle)],
        Speed = [.. anchors.Select(_ => 0f)],
      },
      now
    );
    angles.Advance(10f, now);
    for (int i = 0; i < 34; i++)
      foreach (BlockEntity twin in twins)
        world.StepTwinFrame(twin, 1f / 60f);
  }

  /// <summary>The matrix the machine's input shaft is drawn by: its model times the shaft's joint.</summary>
  private static float[] Machine(TestWorld world, ClientTwin twin) {
    DriveDrawing drawing = DriveDrawing.Of(world, twin.Twin)!;
    int joint = drawing.Joint(
      Elements(drawing.Roots).First(e => e.Name == Shaft)
    );
    Assert.True(joint > 0, $"{Shaft} is on no joint");
    return Mat4f.Mul(
      Mat4f.Create(),
      drawing.Model,
      drawing.Matrices[(16 * joint)..(16 * joint + 16)]
    );
  }

  private static IEnumerable<ShapeElement> Elements(
    IEnumerable<ShapeElement>? elements
  ) => (elements ?? []).SelectMany(e => Elements(e.Children).Prepend(e));

  /// <summary>The matrix the line shaft's turning part is drawn by.</summary>
  private static float[] Line(ClientTwin twin) {
    CompositeShape shape = twin.Twin.Block.Shape;
    TurningInstance instance = twin
      .Twin.GetBehavior<BEBehaviorTurningParts>()
      .Instances.First();
    return BEBehaviorTurningParts.Compose(
      new Vec3f(),
      new Vec3f(shape.rotateX, shape.rotateY, shape.rotateZ),
      instance.Part,
      instance.Theta
    );
  }

  /// <summary>The signed turn, in rad, about <paramref name="axis"/> that takes the drawing of
  /// <paramref name="from"/> to <paramref name="to"/>.</summary>
  private static double TurnBetween(float[] from, float[] to, double[] axis) {
    float[] turn = Mat4f.Mul(
      Mat4f.Create(),
      to,
      Mat4f.Invert(Mat4f.Create(), from)
    );
    double[] across = DrivePorts.Across(axis);
    float[] v = Mat4f.MulWithVec4(
      turn,
      [(float)across[0], (float)across[1], (float)across[2], 0f]
    );
    return DrivePorts.Wrap(
      DrivePorts.Angle([v[0], v[1], v[2]], axis)
        - DrivePorts.Angle(across, axis)
    );
  }

  // Fails when a machine's cycle runs against its line at any facing (mutants: the press's SideSign port set to X; the
  // shaper's to Z).
  [Theory]
  [InlineData("drillingpress", "n")]
  [InlineData("drillingpress", "e")]
  [InlineData("drillingpress", "s")]
  [InlineData("drillingpress", "w")]
  [InlineData("shaper", "n")]
  [InlineData("shaper", "e")]
  [InlineData("shaper", "s")]
  [InlineData("shaper", "w")]
  public void The_input_shaft_turns_with_the_line_at_its_port(
    string machine,
    string side
  ) {
    using TestWorld world = BlockLaws.Stand(
      BlockLawGuards
        .Defs.Value.OfType<ExBlockDef>()
        .Where(d =>
          new[] { $"forming/{machine}", "mpenergy/shaft" }.Any(path =>
            DefinitionGoldens
              .RelativePath(d)
              .EndsWith($"blocktypes/{path}.json")
          )
        ),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare,
      BlockLawGuards.Defs.Value.OfType<ExItemDef>()
    );
    var angles = MpRunAngles.For(world.ClientApi);
    Block block = world.World.GetBlock(
      new AssetLocation($"iiex:forming-{machine}-{side}")
    );
    var findings = new List<string>();
    BlockLaws.EntityCase step = InteractionLaw.StandUp(
      world,
      block,
      new BlockLaws.Sites().Next(),
      BlockLaws.Solid(world),
      null,
      findings
    )!;
    var construction = step.Entity!.GetBehavior<ExRightClickConstructable>();
    StructureBreaks.Pay(
      world,
      step.At,
      block,
      construction,
      construction.Construction.Stages.Length - 1,
      StructureBreaks.Payment.CreativeWithCtrl,
      []
    );
    DrivePorts.Port port = Assert.Single(
      DrivePorts.Stand(
        world,
        step.At,
        axis => new AssetLocation(
          $"iiex:mpenergy-shaft-main-{(axis == EnumAxis.X ? "we" : "ns")}"
        ),
        findings,
        machine
      )
    );
    Assert.Empty(findings);
    world.Networks.ListenerTick(world.Accessor, 1f);
    NodeKey[] anchors =
    [
      .. new[] { step.Entity, port.Shaft }
        .SelectMany(e => e.GetBehavior<BEBehaviorTurningParts>().RunAnchors)
        .Distinct(),
    ];
    Assert.NotEmpty(anchors);
    ClientTwin drawn = DriveDrawing.Stand(world, step.Entity)[0];
    ClientTwin line = ClientTwin.Stand(world, port.Shaft)[0];

    Show(world, angles, anchors, From, drawn.Twin, line.Twin);
    float[] drawnFrom = Machine(world, drawn);
    float[] lineFrom = Line(line);
    Show(world, angles, anchors, From + Turn, drawn.Twin, line.Twin);
    Vec3f normal = port.Face.Normalf;
    double[] axis = [normal.X, normal.Y, normal.Z];
    double lineTurn = TurnBetween(lineFrom, Line(line), axis);
    double drawnTurn = TurnBetween(drawnFrom, Machine(world, drawn), axis);

    Assert.Equal(Turn, Math.Abs(lineTurn), 0.01);
    Assert.Equal(lineTurn, drawnTurn, 0.02);
  }
}

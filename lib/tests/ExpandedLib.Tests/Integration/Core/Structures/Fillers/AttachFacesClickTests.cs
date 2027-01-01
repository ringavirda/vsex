using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The faces of a machine's cells that take a block on a plain click: those its layout or its definition's row
/// lists, on the principal and on a filler.</summary>
[Collection("WorldState")]
public class AttachFacesClickTests {
  private static readonly BlockPos Origin = new(64, 64, 64);

  // x 0 is the principal, x 2 has its letter in the layout, x 4 in the definition's row.
  private const string Layout = """
    {
      "schema": 1,
      "cells": [
        { "at": [0, 0, 0], "attachFaces": "sn", "collision": [{ "box": [0, 0, 0, 16, 16, 4] },
                                                              { "box": [0, 12, 12, 16, 16, 16] }] },
        { "at": [2, 0, 0], "attachFaces": "s", "collision": [{ "box": [0, 0, 0, 16, 16, 16] }] },
        { "at": [4, 0, 0], "collision": [{ "box": [0, 0, 0, 16, 16, 16] }] }
      ]
    }
    """;

  private const string Rows =
    """[{ "x": 4, "y": 0, "z": 0, "attachFaces": "s" }]""";

  static AttachFacesClickTests() {
    System.Func<AssetLocation, string?>? before = LayoutTexts.Fallback;
    LayoutTexts.Fallback = at =>
      at.ToString() == "attachtest:layouts/machine.json"
        ? Layout
        : before?.Invoke(at);
  }

  public AttachFacesClickTests() => LayoutTexts.ResetForWorld();

  #region Fillers

  // Fails when a filler takes a block on every face or on none (mutants: AttachesAt always true; always false), and at
  // 90 when the letters are not turned with the block.
  [Theory]
  [InlineData(0, 2, "south", "2,0,1")]
  [InlineData(90, 2, "south", "2,0,1")]
  [InlineData(0, 2, "up", null)]
  [InlineData(0, 4, "south", "4,0,1")]
  [InlineData(0, 4, "up", null)]
  public void A_filler_takes_a_block_on_the_faces_it_lists_alone(
    int angle,
    int x,
    string face,
    string? laid
  ) {
    var scene = new Scene(angle);

    bool swallowed = scene.Click(Middle(x, face), new(x, 0, 0), face);

    Assert.Equal(laid == null, swallowed);
    Assert.Equal(laid == null ? [] : [laid], scene.Laid());
  }

  #endregion

  #region Principal

  // Fails when the principal takes an unlisted face or keeps off a listed one (mutants: KeepsOff always false, the
  // letters not compared), or leaves them unturned at 90 (mutant: OwnFaces without RotateFaceLetters).
  [Theory]
  [InlineData(0, "south", "0,0,1")]
  [InlineData(90, "south", "0,0,1")]
  [InlineData(0, "east", null)]
  public void The_principal_takes_a_block_on_the_faces_it_lists_alone(
    int angle,
    string face,
    string? laid
  ) {
    var scene = new Scene(angle);

    bool swallowed = scene.Click(Middle(0, face), new(0, 0, 0), face);

    Assert.Equal(laid == null, swallowed);
    Assert.Equal(laid == null ? [] : [laid], scene.Laid());
  }

  // Fails when the principal's letters are not read (mutant: base.CanAttachBlockAt alone) or a listed face its boxes
  // leave open holds a block (mutant: no FillerFaces.Covers).
  [Theory]
  [InlineData("north", true)]
  [InlineData("south", false)]
  [InlineData("east", false)]
  public void A_block_that_needs_support_stands_on_a_listed_and_covered_face(
    string face,
    bool stands
  ) {
    var scene = new Scene();

    Assert.Equal(
      stands,
      scene
        .World.GetBlock(Origin)
        .CanAttachBlockAt(
          scene.World.Accessor,
          scene.Brick,
          Origin,
          BlockFacing.FromCode(face)
        )
    );
  }

  #endregion

  #region Left to the game

  // Fails when a sneak click on an unlisted face is kept from the game (mutant: Swallows without the ShiftKey check).
  [Theory]
  [InlineData(0, "east")]
  [InlineData(2, "up")]
  public void A_sneak_click_on_an_unlisted_face_is_not_kept(int x, string face) {
    var scene = new Scene();
    BlockSelection aim = scene.Aim(Middle(x, face), new(x, 0, 0), face);
    scene.Player.Entity.Controls.ShiftKey = true;

    Assert.False(
      scene
        .World.GetBlock(aim.Position)
        .OnBlockInteractStart(scene.World.World, scene.Player.Player, aim)
    );
  }

  // Fails when a sneak click on the principal's unlisted face lays nothing.
  [Fact]
  public void A_sneak_click_lays_the_block_on_an_unlisted_face_of_the_principal() {
    var scene = new Scene();

    scene.Click(Middle(0, "east"), new(0, 0, 0), "east", sneak: true);

    Assert.Equal(["1,0,0"], scene.Laid());
  }

  // Fails when the click that turns a held machine is swallowed (mutant: Swallows without Chooses).
  [Theory]
  [InlineData(0, "east")]
  [InlineData(2, "up")]
  public void A_click_that_turns_the_held_machine_is_left_to_it(
    int x,
    string face
  ) {
    var scene = new Scene();
    var stands = new List<Machine>();
    foreach (string side in new[] { "n", "e", "s", "w" }) {
      var stand = new Machine { Attributes = scene.MachineAttributes };
      TestBlocks.Configure(
        stand,
        "attachtest:turned-" + side,
        905 + stands.Count,
        ("side", side)
      );
      scene.World.Register(stand);
      stands.Add(stand);
    }
    scene.Player.Hold(new ItemStack(stands[0]));

    Assert.False(scene.Click(Middle(x, face), new(x, 0, 0), face));
  }

  #endregion

  // The middle of a face of the cell x blocks along, in the north frame.
  private static Vec3d Middle(int x, string face) {
    Vec3i n = BlockFacing.FromCode(face).Normali;
    return new Vec3d(x + 0.5 + 0.5 * n.X, 0.5 + 0.5 * n.Y, 0.5 + 0.5 * n.Z);
  }

  private sealed class Scene {
    public readonly TestWorld World = new();
    public readonly TestPlayer Player;
    public readonly Block Brick = TestBlocks.Configure(
      new Block(),
      "attachtest:brick",
      903
    );
    public readonly JsonObject MachineAttributes;
    private readonly int _angle;

    public Scene(int angle = 0) {
      _angle = angle;
      var machine = new Machine { Angle = angle };
      TestBlocks.Configure(machine, "attachtest:machine", 902);
      machine.Attributes = MachineAttributes = new JsonObject(
        new JObject {
          ["layout"] = "attachtest:machine",
          ["fillerOffsets"] = JArray.Parse(Rows),
        }
      );
      World.Register(Brick);
      World.Place(Origin, machine);
      foreach (
        FillerCell cell in StructureFillers.FootprintCells(
          machine,
          Origin,
          angle
        )
      ) {
        World.PlaceFiller(cell.Pos, null, Origin);
        var be = (BlockEntityStructureFiller)World.GetBlockEntity(cell.Pos)!;
        be.AttachFaces = cell.AttachFaces;
        be.CollisionBoxes = cell.CollisionBoxes;
      }
      Player = World.Player();
      Player.GameMode = EnumGameMode.Survival;
      Player.Entity.LocalEyePos.Returns(new Vec3d());
      Player.Hold(new ItemStack(Brick, 2));
    }

    public BlockPos Cell(Vec3i north) {
      Vec3i at = ExOrientation.RotateOffset(north, _angle);
      return Origin.AddCopy(at.X, at.Y, at.Z);
    }

    // A point of the north frame counted from the principal's corner, in the world.
    private Vec3d Point(Vec3d north) {
      var (x, z) = ExOrientation.RotateXZ(north.X - 0.5, north.Z - 0.5, _angle);
      return new Vec3d(
        Origin.X + 0.5 + x,
        Origin.Y + north.Y,
        Origin.Z + 0.5 + z
      );
    }

    public BlockSelection Aim(Vec3d hit, Vec3i cell, string face) {
      BlockPos pos = Cell(cell);
      return new BlockSelection {
        Position = pos,
        Face = ExOrientation.RotateFacing(BlockFacing.FromCode(face), _angle),
        HitPosition = Point(hit).Sub(pos.X, pos.Y, pos.Z),
      };
    }

    public bool Click(Vec3d hit, Vec3i cell, string face, bool sneak = false) =>
      Player.Click(Aim(hit, cell, face), sneak, false, false, 0f, null);

    // The cells round the machine a brick stands in, in the north frame.
    public List<string> Laid() {
      var laid = new List<string>();
      for (int x = -2; x <= 6; x++)
        for (int y = -1; y <= 2; y++)
          for (int z = -2; z <= 2; z++)
            if (World.GetBlock(Cell(new(x, y, z))) == Brick)
              laid.Add($"{x},{y},{z}");
      return laid;
    }
  }

  private sealed class Machine : BlockFilledMegastructure {
    public int Angle;

    public override int StructureAngle => Angle;
  }
}

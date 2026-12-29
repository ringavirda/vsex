using System;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The breast wheel's sluice handwheel as a player meets it: the hub drawn with the sluice shut, and a ray
/// from the eye at it, through the footprint's selection boxes, picking the sluice control, showing its help and
/// info and turning the sluice on a click.</summary>
[Collection(IiexWorldCollection.Name)]
public class BreastWheelAimTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  // Set in from the corner so every facing stays at positive coordinates: the ray walk truncates its start to int.
  private readonly BlockPos _pos = shared.Cell(8).AddCopy(6, 0, 6);

  // Eye height (blocks) of a player standing on the floor.
  private const double EyeHeight = 1.62;

  private static readonly Lazy<Shape> Normal = new(() => Load("breastwheel"));

  private static readonly Lazy<Shape> Large = new(() =>
    Load("breastwheellarge")
  );

  private static Shape Load(string name) =>
    JsonUtil.FromString<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "mpenergy",
          $"{name}.json"
        )
      )
    );

  private static Shape Drawing(string size) =>
    size == "large" ? Large.Value : Normal.Value;

  private BlockEntityBreastWheel Built(string size, string side) {
    var block = (BlockBreastWheel)
      _world.World.GetBlock(
        new AssetLocation($"iiex:mpenergy-breastwheel-{size}-cream-{side}")
      );
    var wheel = new BlockEntityBreastWheel();
    _world.Place(_pos, block, wheel);
    _world.Initialize(wheel);
    int stages = DefinitionStages
      .Of(
        BlockBreastWheel.Definitions("iiex").ElementAt(size == "large" ? 1 : 0)
      )
      .Count;
    var rcc = new ExRightClickConstructable(wheel) { Api = wheel.Api };
    ReflectionHelpers.SetField(
      rcc,
      "rcc",
      new ExRightClickConstruction {
        Stages = RccFake.Stages(block, stages),
        CurrentCompletedStage = stages - 1,
      }
    );
    wheel.Behaviors.Add(rcc);
    foreach (
      FillerCell cell in StructureFillers.FootprintCells(
        block,
        _pos,
        block.StructureAngle
      )
    )
      _world.PlaceFiller(cell.Pos, principal: _pos);
    return wheel;
  }

  // The centre of the handwheel's hub in the north frame, the sluice clip held at its first keyframe (shut); block
  // units, the principal's corner at the origin.
  private static Vec3d Handwheel(string size) {
    Shape shape = Drawing(size);
    Animation animation = shape.Animations.Single(a =>
      a.Code == BreastWheelClips.SluiceClip
    );
    AnimationKeyFrame shut = animation.KeyFrames.Single(k =>
      k.Frame == BreastWheelClips.SluiceFrames[0]
    );
    float[] m = Mat4f.Create();
    ShapeElement[] level = shape.Elements;
    ShapeElement element = null!;
    foreach (string name in new[] { "Sluice", "Handwheel", "HwHub" }) {
      element = level.Single(e => e.Name == name);
      var pose = new ElementPose();
      if (shut.Elements.TryGetValue(name, out AnimationKeyFrameElement? key)) {
        pose.degX = (float)(key.RotationX ?? 0);
        pose.degY = (float)(key.RotationY ?? 0);
        pose.degZ = (float)(key.RotationZ ?? 0);
      }
      m = Mat4f.Mul(
        Mat4f.Create(),
        m,
        element.GetLocalTransformMatrix(0, null, pose)
      );
      level = element.Children ?? [];
    }
    float[] c = Mat4f.MulWithVec4(
      m,
      [
        (float)(element.To[0] - element.From[0]) / 32f,
        (float)(element.To[1] - element.From[1]) / 32f,
        (float)(element.To[2] - element.From[2]) / 32f,
        1f,
      ]
    );
    return new Vec3d(c[0], c[1], c[2]);
  }

  // A north-frame point turned as the animated renderer turns a block by rotateY (degrees), then set at the
  // principal.
  private Vec3d Placed(Vec3d north, float rotateY) {
    float[] m = Mat4f.Create();
    Mat4f.Translate(m, m, 0.5f, 0f, 0.5f);
    Mat4f.RotateY(m, m, rotateY * GameMath.DEG2RAD);
    Mat4f.Translate(m, m, -0.5f, 0f, -0.5f);
    float[] p = Mat4f.MulWithVec4(
      m,
      [(float)north.X, (float)north.Y, (float)north.Z, 1f]
    );
    return new Vec3d(_pos.X + p[0], _pos.Y + p[1], _pos.Z + p[2]);
  }

  // Answers the game's ray test from the test world: a cell's selection boxes, none for air.
  private sealed class Sight(TestWorld world) : IWorldIntersectionSupplier {
    public IBlockAccessor blockAccessor => world.Accessor;

    public Vec3i MapSize => new(1 << 20, 1 << 10, 1 << 20);

    public Block GetBlock(BlockPos pos) => world.Accessor.GetBlock(pos);

    public Cuboidf[]? GetBlockIntersectionBoxes(BlockPos pos) {
      Block block = GetBlock(pos);
      return block.Id == 0
        ? null
        : block.GetSelectionBoxes(world.Accessor, pos);
    }

    public Entity[] GetEntitiesAround(
      Vec3d position,
      float horRange,
      float vertRange,
      ActionConsumable<Entity>? matches = null
    ) => [];

    public bool IsValidPos(BlockPos pos) => pos.Y >= 0;
  }

  // Fails when the ray at the drawn hub does not pick the sluice control, show its help (open only, the sluice being shut) and info and turn it. The
  // large wheel is worked from the bank (y 5), the normal one from the ground.
  [Theory]
  [InlineData("normal", "n")]
  [InlineData("normal", "e")]
  [InlineData("normal", "s")]
  [InlineData("normal", "w")]
  [InlineData("large", "n")]
  [InlineData("large", "e")]
  [InlineData("large", "s")]
  [InlineData("large", "w")]
  public void A_look_at_the_drawn_handwheel_shows_the_sluice_and_a_click_turns_it(
    string size,
    string side
  ) {
    BlockEntityBreastWheel wheel = Built(size, side);
    float rotateY = wheel.Block.Shape.rotateY;
    double floor = size == "large" ? 5 : 0;
    Vec3d north = Handwheel(size);
    Vec3d handwheel = Placed(north, rotateY);
    Vec3d eye = Placed(
      new Vec3d(north.X, floor + EyeHeight, north.Z + 3),
      rotateY
    );
    Vec3d beyond = handwheel.Clone().Add(handwheel.SubCopy(eye).Mul(0.5));

    Assert.True(
      eye.DistanceTo(handwheel) <= GlobalConstants.DefaultPickingRange,
      $"handwheel {handwheel} is {eye.DistanceTo(handwheel)} from eye {eye}"
    );
    BlockSelection? sel = new AABBIntersectionTest(
      new Sight(_world)
    ).GetSelectedBlock(eye, beyond);

    Assert.NotNull(sel);
    Block filler = _world.Accessor.GetBlock(sel.Position);
    Assert.True(
      filler is BlockStructureFiller,
      $"hit {filler.Code} at {sel.Position}, handwheel {handwheel}, eye {eye}"
    );
    Assert.True(
      sel.SelectionBoxId == BlockBreastWheel.SluiceControl,
      $"hit box {sel.SelectionBoxIndex} id {sel.SelectionBoxId ?? "none"} at {sel.Position}"
        + $" + {sel.HitPosition}, handwheel {handwheel}, eye {eye}"
    );

    TestPlayer player = _world.Player();
    Assert.Equal(
      ["iiex:blockhelp-breastwheel-open"],
      filler
        .GetPlacedBlockInteractionHelp(_world.World, sel, player.Player)
        .Select(w => w.ActionLangCode)
    );
    player.Player.CurrentBlockSelection.Returns(sel);
    Assert.Contains(
      Lang.Get("iiex:breastwheel-sluice", 0, 4),
      filler.GetPlacedBlockInfo(_world.World, sel.Position, player.Player)
    );
    player.Hold(null);
    Assert.Equal(0, wheel.Notch);
    Assert.True(filler.OnBlockInteractStart(_world.World, player.Player, sel));
    Assert.Equal(1, wheel.Notch);
  }

  // Fails when a held block on a sneak click skips the sluice (mutant: the wheel's pipeline without TakesBlocks).
  [Fact]
  public void A_sneak_click_with_a_block_in_hand_still_closes_the_sluice() {
    BlockEntityBreastWheel wheel = Built("normal", "n");
    var block = (BlockBreastWheel)wheel.Block;
    var sel = new BlockSelection {
      Position = _pos.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
      SelectionBoxId = BlockBreastWheel.SluiceControl,
    };
    TestPlayer player = _world.Player();
    player.Hold(null);
    Assert.True(block.OnBlockInteractStart(_world.World, player.Player, sel));
    Assert.Equal(1, wheel.Notch);

    player.Hold(new ItemStack(new Block { BlockId = 1 }));
    player.Player.Entity.Controls.ShiftKey = true;
    Assert.True(block.OnBlockInteractStart(_world.World, player.Player, sel));
    Assert.Equal(0, wheel.Notch);
  }
}

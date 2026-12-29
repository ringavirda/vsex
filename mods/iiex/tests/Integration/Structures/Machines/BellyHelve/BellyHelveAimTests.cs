using System;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The belly helve's prop as a player meets it: the post drawn at the end of the clip its state plays, and
/// a ray from the eye at the drawn handle, through the footprint's selection boxes, picking the prop's control,
/// showing its help and toggling it.</summary>
[Collection(IiexWorldCollection.Name)]
public class BellyHelveAimTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  // Set in from the corner so every facing stays at positive coordinates: the ray walk truncates its start to int.
  private readonly BlockPos _pos = shared.Cell(8).AddCopy(4, 0, 4);

  // Height (blocks) of the floor over the principal, the anvil stock sunk under it.
  internal const double Floor = 1;

  // Eye height (blocks) of a player standing on the floor.
  internal const double EyeHeight = 1.62;

  internal static readonly Lazy<Shape> Drawing = new(() =>
    JsonUtil.FromString<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "bellyhelve.json"
        )
      )
    )
  );

  private BlockEntityBellyHelve Built(
    string side,
    bool propped,
    int completed = 6
  ) => Build(_world, _pos, side, propped, completed);

  // The helve at pos with its fillers, its construction at the last paid stage `completed`, knocked out unless
  // propped.
  internal static BlockEntityBellyHelve Build(
    TestWorld world,
    BlockPos pos,
    string side,
    bool propped,
    int completed
  ) {
    var block = (BlockBellyHelve)
      world.World.GetBlock(
        new AssetLocation($"iiex:forming-bellyhelve-{side}")
      );
    var helve = new BlockEntityBellyHelve();
    world.Place(pos, block, helve);
    world.Initialize(helve);
    var rcc = new ExRightClickConstructable(helve) { Api = helve.Api };
    ReflectionHelpers.SetField(
      rcc,
      "rcc",
      new ExRightClickConstruction {
        Stages = RccFake.Stages(block, 7),
        CurrentCompletedStage = completed,
      }
    );
    helve.Behaviors.Add(rcc);
    foreach (
      FillerCell cell in StructureFillers.FootprintCells(
        block,
        pos,
        block.StructureAngle
      )
    )
      world.PlaceFiller(cell.Pos, principal: pos);
    if (!propped)
      helve.TogglePropped();
    return helve;
  }

  // The post's clip in the prop's state.
  internal static string ClipFor(bool propped) => propped ? "prop" : "unprop";

  // The model matrix of the element at path in the north frame, with the clip held at its last keyframe; block
  // units, the principal's corner at the origin.
  internal static float[] Drawn(string path, string clip) {
    Animation animation = Drawing.Value.Animations.Single(a => a.Code == clip);
    Assert.Equal(EnumEntityAnimationEndHandling.Hold, animation.OnAnimationEnd);
    AnimationKeyFrame end = animation.KeyFrames.MaxBy(k => k.Frame)!;
    float[] m = Mat4f.Create();
    ShapeElement[] level = Drawing.Value.Elements;
    foreach (string name in path.Split('/')) {
      ShapeElement element = level.Single(e => e.Name == name);
      var pose = new ElementPose();
      if (end.Elements.TryGetValue(name, out AnimationKeyFrameElement? key)) {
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
    return m;
  }

  // The centre of the prop's handle in the north frame, the clip held at its end.
  private static Vec3d Handle(string clip) {
    ShapeElement handle = Drawing
      .Value.Elements.Single(e => e.Name == "Prop")
      .Children!.Single(e => e.Name == "Post")
      .Children!.Single(e => e.Name == "Handle");
    float[] c = Mat4f.MulWithVec4(
      Drawn("Prop/Post/Handle", clip),
      [
        (float)(handle.To[0] - handle.From[0]) / 32f,
        (float)(handle.To[1] - handle.From[1]) / 32f,
        (float)(handle.To[2] - handle.From[2]) / 32f,
        1f,
      ]
    );
    return new Vec3d(c[0], c[1], c[2]);
  }

  // A north-frame point turned as the animated renderer turns a block by rotateY (degrees), then set at the
  // principal.
  private Vec3d Placed(Vec3d north, float rotateY) =>
    Placed(_pos, north, rotateY);

  internal static Vec3d Placed(BlockPos pos, Vec3d north, float rotateY) {
    float[] m = Mat4f.Create();
    Mat4f.Translate(m, m, 0.5f, 0f, 0.5f);
    Mat4f.RotateY(m, m, rotateY * GameMath.DEG2RAD);
    Mat4f.Translate(m, m, -0.5f, 0f, -0.5f);
    float[] p = Mat4f.MulWithVec4(
      m,
      [(float)north.X, (float)north.Y, (float)north.Z, 1f]
    );
    return new Vec3d(pos.X + p[0], pos.Y + p[1], pos.Z + p[2]);
  }

  // Answers the game's ray test from the test world: a cell's selection boxes, none for air.
  internal sealed class Sight(TestWorld world) : IWorldIntersectionSupplier {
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

  // Fails when the clip codes are swapped in the drawing: a propped helve then draws its
  // post lying on the floor and a knocked-out one draws it standing.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_post_is_drawn_standing_while_propped_and_lying_clear_when_knocked_out(
    bool propped
  ) {
    float[] post = Drawn("Prop/Post", ClipFor(propped));
    float[] axis = Mat4f.MulWithVec4(post, [0f, 1f, 0f, 0f]);

    if (propped)
      Assert.True(axis[1] > 0.95f, $"post axis {string.Join(", ", axis)}");
    else
      Assert.True(axis[1] < 0.5f, $"post axis {string.Join(", ", axis)}");
  }

  // Fails when the prop's control boxes stand where the post is not drawn in that state, or the clip codes are
  // swapped: the ray at the drawn handle then lands on a body box with no id, no help and no toggle.
  [Theory]
  [InlineData("n", true)]
  [InlineData("n", false)]
  [InlineData("e", true)]
  [InlineData("e", false)]
  [InlineData("s", true)]
  [InlineData("s", false)]
  [InlineData("w", true)]
  [InlineData("w", false)]
  public void A_look_at_the_drawn_prop_handle_shows_its_help_and_a_click_toggles_it(
    string side,
    bool propped
  ) {
    BlockEntityBellyHelve helve = Built(side, propped);
    float rotateY = helve.Block.Shape.rotateY;
    Vec3d north = Handle(ClipFor(propped));
    // The player stands on the floor two blocks off the side the handle reaches.
    Vec3d handle = Placed(north, rotateY);
    Vec3d eye = Placed(
      new Vec3d(
        north.X + (north.X >= 0.5 ? 2 : -2),
        Floor + EyeHeight,
        north.Z
      ),
      rotateY
    );
    Vec3d beyond = handle.Clone().Add(handle.SubCopy(eye).Mul(0.5));

    BlockSelection? sel = new AABBIntersectionTest(
      new Sight(_world)
    ).GetSelectedBlock(eye, beyond);

    string expected = propped
      ? BlockBellyHelve.ProppedControl
      : BlockBellyHelve.PropOutControl;
    Assert.NotNull(sel);
    Block filler = _world.Accessor.GetBlock(sel.Position);
    Assert.True(
      filler is BlockStructureFiller,
      $"hit {filler.Code} at {sel.Position}, handle {handle}, eye {eye}"
    );
    Assert.True(
      sel.SelectionBoxId == expected,
      $"hit box {sel.SelectionBoxIndex} id {sel.SelectionBoxId ?? "none"} at {sel.Position}"
        + $" + {sel.HitPosition}, handle {handle}, eye {eye}"
    );

    TestPlayer player = _world.Player();
    Assert.Equal(
      [
        propped
          ? "iiex:bellyhelve-help-knockprop"
          : "iiex:bellyhelve-help-setprop",
      ],
      filler
        .GetPlacedBlockInteractionHelp(_world.World, sel, player.Player)
        .Select(w => w.ActionLangCode)
    );
    player.Hold(null);
    Assert.True(filler.OnBlockInteractStart(_world.World, player.Player, sel));
    Assert.Equal(!propped, helve.IsPropped);
  }

  // Fails when a pad refusal leaves the click to the held item (mutant: a lone bloom answers Pass).
  [Fact]
  public void A_refused_lay_on_the_pad_takes_the_click_and_says_why() {
    BlockEntityBellyHelve helve = Built("n", propped: true);
    var sel = new BlockSelection {
      Position = _pos.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
      SelectionBoxId = BlockBellyHelve.AnvilControl,
    };
    TestPlayer player = _world.Player();
    player.Hold(
      new ItemStack(
        new Item { Code = new AssetLocation(Shingling.BloomCode), ItemId = 1 }
      )
    );

    Assert.True(
      helve.Block.OnBlockInteractStart(_world.World, player.Player, sel)
    );
    ((IServerPlayer)player.Player)
      .Received(1)
      .SendIngameError(Shingling.LoneBloomCode, null, Arg.Any<object[]>());
  }
}
